using System.Text;
using Sakr.Classification;
using Sakr.Export;
using Sakr.Review;

/// Uma instalação de mentira do Mod Organizer 2, com plugins montados byte a byte.
sealed class FakeMods : IDisposable
{
    public string Home { get; } = Path.Combine(Path.GetTempPath(), "sakr-teste-" + Guid.NewGuid().ToString("N"));
    public string Mods => Path.Combine(Home, "MO2", "mods");
    public string Out => Path.Combine(Home, "saida");

    public FakeMods()
    {
        Directory.CreateDirectory(Mods);
        Directory.CreateDirectory(Out);
    }

    public string File(string relative, string? text = null)
    {
        string path = Path.Combine(Mods, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (text is not null) System.IO.File.WriteAllText(path, text);
        return path;
    }

    public void Enable(params string[] mods)
    {
        string profile = Path.Combine(Home, "MO2", "profiles", "Jogo");
        Directory.CreateDirectory(profile);
        System.IO.File.WriteAllLines(Path.Combine(profile, "modlist.txt"), ["# comentário", .. mods.Select(mod => "+" + mod), "-Desligado"]);
    }

    /// <param name="ids">FormIDs completos, com o índice do mestre nos dois primeiros dígitos.</param>
    public void Plugin(string relative, uint flags, int masters, params uint[] ids)
    {
        static byte[] Record(string type, uint flags, uint id, byte[] data) =>
            [.. Encoding.ASCII.GetBytes(type), .. BitConverter.GetBytes(data.Length), .. BitConverter.GetBytes(flags), .. BitConverter.GetBytes(id), .. new byte[8], .. data];
        static byte[] Group(string type, byte[] data) =>
            [.. "GRUP"u8, .. BitConverter.GetBytes(data.Length + 24), .. Encoding.ASCII.GetBytes(type), .. new byte[12], .. data];
        static byte[] Field(string name, string text) => [.. Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes((ushort)(text.Length + 1)), .. Encoding.ASCII.GetBytes(text), 0];
        byte[] info = [.. Field("CNAM", "autora"), .. Enumerable.Range(0, masters).SelectMany(i => (byte[])[.. Field("MAST", $"Mestre{i}.esm"), .. "DATA"u8, 8, 0, .. new byte[8]])];
        System.IO.File.WriteAllBytes(File(relative), [.. Record("TES4", flags, 0, info), .. Group("KYWD", Record("KYWD", 0, 0x01000999, [1, 2, 3])),
            .. Group("ARMO", [.. ids.SelectMany(id => Record("ARMO", 0, id, [9, 9, 9, 9, 9]))])]);
    }

    /// Um ESM do SAKR com os nomes de verdade e os códigos pedidos. Nulo tira a keyword.
    public void Sakr(string relative, Func<string, string?> id)
    {
        static byte[] Record(string type, uint id, byte[] data) => [.. Encoding.ASCII.GetBytes(type), .. BitConverter.GetBytes(data.Length), .. new byte[4], .. BitConverter.GetBytes(id), .. new byte[8], .. data];
        static byte[] Text(string name, string text) => [.. Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes((ushort)(text.Length + 1)), .. Encoding.ASCII.GetBytes(text), 0];
        byte[] keywords = [.. SakrCatalog.All.Where(k => id(k.Name) is not null).SelectMany(k => Record("KYWD", 0x01000000 | Convert.ToUInt32(id(k.Name), 16), Text("EDID", k.EditorId)))];
        System.IO.File.WriteAllBytes(File(relative), [.. Record("TES4", 0, [.. Text("MAST", "Fallout4.esm"), .. "DATA"u8, 8, 0, .. new byte[8]]),
            .. "GRUP"u8, .. BitConverter.GetBytes(keywords.Length + 24), .. "KYWD"u8, .. new byte[12], .. keywords]);
    }

    public void Dispose() => Directory.Delete(Home, true);
}

public sealed class PluginFileTests
{
    public void FindsOnlyTheRecordsThePluginCreates()
    {
        using var fake = new FakeMods();
        fake.Plugin("Mod/Roupa.esp", 0, 1, 0x01000F9B, 0x00012345, 0x01ABCDEF);
        var plugin = PluginFile.Read(fake.File("Mod/Roupa.esp"), "ARMO");
        Check.Equal("F9B,ABCDEF", string.Join(',', plugin.Own.Order().Select(id => id.ToString("X"))), "o registro alterado de um mestre não conta");
        Check.True(!plugin.IsLight, "plugin comum");
        // VtawHarris.esp é assim: um mestre só e registros com índice 2.
        fake.Plugin("Mod/Harris.esp", 0, 1, 0x02000FAD, 0x00000FAE);
        Check.Equal("FAD", string.Join(',', PluginFile.Read(fake.File("Mod/Harris.esp"), "ARMO").Own.Select(id => id.ToString("X"))), "índice acima dos mestres é do próprio plugin");
        fake.Plugin("Mod/Leve.esp", 0x200, 1);
        Check.True(PluginFile.Read(fake.File("Mod/Leve.esp"), "ARMO").IsLight, "marcado como leve");
    }

    public void BrokenFilesAreRefused()
    {
        using var fake = new FakeMods();
        fake.Plugin("Mod/Roupa.esp", 0, 1, 0x01000F9B);
        var bytes = File.ReadAllBytes(fake.File("Mod/Roupa.esp"));
        File.WriteAllBytes(fake.File("Mod/Cortado.esp"), bytes[..^10]);
        Check.Throws<InvalidDataException>(() => PluginFile.Read(fake.File("Mod/Cortado.esp"), "ARMO"), "cortado");
        Check.Throws<InvalidDataException>(() => PluginFile.Read(fake.File("Mod/texto.esp", "isto não é um plugin, só um texto comprido"), "ARMO"), "outro arquivo");
    }
}

public sealed class PatchTextTests
{
    public void WritesTheSameFormAsTheKnownPatches()
    {
        string text = PatchText.Write("VtawVelma.esp", [new("VtawVelma.esp", "002F05", "Saia \"Vélma\"\r\ncurta", KeywordChoice.Of(["skirtMini", "skirtTagTight"]))], SakrEdition.Original, false);
        Check.True(text.Contains("filterByArmors=VtawVelma.esp|002F05:keywordsToAdd=SkimpyArmorKeywordResource.esm|000816,SkimpyArmorKeywordResource.esm|000818\r\n"), text);
        Check.True(text.All(c => c < 128), "só caracteres simples");
        Check.Equal(1, text.Split("\r\n").Count(line => line.Length > 0 && !line.StartsWith("//")), "o nome não abre linha nova");
    }

    public void ReadsWhatOthersWrite()
    {
        var rules = PatchText.Read("""
            // filterByArmors=Comentado.esp|000001:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081A
            filterByArmors=A.esp|FE000F9B, B.esp|f9c:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081a,Outro.esm|000001
            filterByArmors=C.esp|000001:damageResist=99:keywordsToAdd=Fallout4.esm|000002
            filterByKeywords=X.esp|000001:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081A
            """, SakrEdition.Original).ToArray();
        Check.Equal("a.esp|000f9b=topFull;b.esp|000f9c=topFull", string.Join(';', rules.Select(r => $"{r.Key}={string.Join(',', r.Keywords)}")), "regras");
    }

    public void EveryChoiceSurvivesTheRoundTrip()
    {
        var random = new Random(3);
        var rules = Enumerable.Range(0, 300).Select(i =>
        {
            var choice = KeywordChoice.None;
            while (choice.Keywords.Count == 0) for (int k = 0; k < 8; k++) choice = choice.Toggle(SakrCatalog.All[random.Next(40)]);
            return new PatchRule("Mod.esp", i.ToString("X6"), "Roupa", choice);
        }).ToArray();
        foreach (var sakr in new[] { SakrEdition.Original, SakrEdition.Redux })
        {
            string text = PatchText.Write("Mod.esp", rules, sakr, false);
            Check.True(PatchText.Read(text, sakr).Select(r => (r.Key, string.Join(',', r.Keywords))).SequenceEqual(rules.Select(r => (r.Key, string.Join(',', r.Choice.Names)))), "ida e volta");
            Check.Equal(sakr.Version, PatchText.MadeFor(text)!.Value, "o arquivo diz para qual SAKR é");
        }
    }

    public void OldAndForeignPatchesAreRecognized()
    {
        static string Rule(params string[] ids) => "filterByArmors=A.esp|000001:keywordsToAdd=" + string.Join(',', ids.Select(id => "SkimpyArmorKeywordResource.esm|" + id));
        Check.Equal(SakrVersion.Original, PatchText.MadeFor("// Gerado pelo SAKR Auto Tagger para A.esp. Toda roupa foi aprovada por uma pessoa.\r\n" + Rule("00081A"))!.Value, "os nossos antigos são do original");
        Check.Equal(SakrVersion.Original, PatchText.MadeFor(Rule("00081A", "0026B1"))!.Value, "26B1 só existe no original");
        Check.Equal(SakrVersion.Redux, PatchText.MadeFor(Rule("00081B", "000824"))!.Value, "824 só existe no Redux");
        Check.True(PatchText.MadeFor(Rule("00081A")) is null && PatchText.MadeFor("") is null, "sem pista, não adivinha");
    }
}

public sealed class SakrEditionTests
{
    /// Se alguém trocar uma linha da tabela, um patch inteiro sai errado sem nenhum aviso.
    public void TheTwoTablesNameTheSameKeywords()
    {
        foreach (var edition in new[] { SakrEdition.Original, SakrEdition.Redux })
            foreach (var keyword in SakrCatalog.All) Check.Equal(keyword.Name, edition.Name(edition.Id(keyword.Name)), edition.Version + " " + keyword.Name);
        Check.Equal(5, SakrCatalog.All.Count(k => SakrEdition.Redux.Id(k.Name) == k.LocalId), "códigos iguais nas duas");
        Check.Equal("topCleavage", SakrEdition.Original.Name("00081B"), "81B no original");
        Check.Equal("topFull", SakrEdition.Redux.Name("00081B"), "81B no Redux");
    }

    public void ReadsTheCodesFromTheInstalledFile()
    {
        using var fake = new FakeMods();
        fake.Sakr("A/S.esm", SakrEdition.Original.Id);
        fake.Sakr("B/S.esm", SakrEdition.Redux.Id);
        fake.Sakr("C/S.esm", name => name == "topTagTight" ? "000900" : SakrEdition.Redux.Id(name));
        fake.Sakr("D/S.esm", name => name == "topTagTight" ? null : SakrEdition.Redux.Id(name));
        Check.True(SakrEdition.Read(fake.File("A/S.esm")) == SakrEdition.Original && SakrEdition.Read(fake.File("B/S.esm")) == SakrEdition.Redux, "as conhecidas");
        var newer = SakrEdition.Read(fake.File("C/S.esm"));
        Check.True(newer is { IsKnown: false, Version: SakrVersion.Redux } && newer.Id("topTagTight") == "000900", "Redux mais novo usa os códigos dele");
        Check.True(SakrEdition.Read(fake.File("D/S.esm")) is null && SakrEdition.Read(fake.File("E/S.esm", "outro arquivo, que não é um plugin")) is null, "sem uma keyword, não serve");
    }

    public void ReduxScoresFollowItsOwnRules()
    {
        (string[] Names, int Upper, int Lower)[] cases =
        [
            (["topFull", "pantsLong"], 0, 0), (["topCleavage", "topTagCropTop", "topTagTight", "pantsHotPants", "pantsTagTight"], 55, 55),
            (["topFull", "topTagSheer", "braBikini", "skirtMicro", "pantyThong"], 80, 90), (["topFull", "topTagSheer"], 100, 100),
            (["armorTopLewd", "topLowCutCleavage", "armorBottomButt"], 60, 70), (["pantsLong", "pantsTagSheer", "skirtMini"], 100, 65),
            (["braNormal", "braTagSheer", "pantyNormal", "stockingsLong"], 100, 80), ([], 100, 100),
        ];
        foreach (var (names, upper, lower) in cases) Check.Equal(new SakrScore(upper, lower), KeywordChoice.Of(names).ScoreIn(SakrVersion.Redux), string.Join(", ", names));
    }
}

public sealed class PatchPlanTests
{
    private static PatchGarment Garment(string id, string plugin = "Roupa.esp", params string[] names) => new(plugin, id, "Peça " + id, KeywordChoice.Of(names.Length == 0 ? ["topFull"] : names));
    private static string Reasons(PatchPlan plan) => string.Join(" / ", plan.LeftOut.Select(item => item.Garment.LocalId + " " + item.Reason));

    public void OnlyWhatCanBeProvedGoesIn()
    {
        using var fake = new FakeMods();
        fake.Plugin("Roupas/Roupa.esp", 0, 1, 0x01000001, 0x01000002, 0x01000003, 0x01000004);
        fake.Plugin("Desligado/Outro.esp", 0, 1, 0x01000001);
        fake.Enable("Roupas", "Patches");
        fake.File("Patches/F4SE/Plugins/RobCo_Patcher/armor/ud/x.ini", "filterByArmors=Roupa.esp|000002:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081A\nfilterByArmors=Roupa.esp|000003:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081B");
        fake.File("Desligado/F4SE/Plugins/RobCo_Patcher/armor/y.ini", "filterByArmors=Roupa.esp|000001:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081B");
        PatchGarment[] garments = [Garment("000001"), Garment("000002"), Garment("000003"), Garment("00F000"), Garment("000001", "Outro.esp"), Garment("12"), new("Roupa.esp", "000004", "Vazia", KeywordChoice.None)];
        var mods = ModsFolder.Scan(fake.Mods, garments.Select(g => g.Plugin));
        var plan = PatchPlan.Build(garments, mods, SakrVersion.Original, false);
        Check.Equal("000001", string.Join(',', plan.Files.SelectMany(f => f.Rules).Select(r => r.LocalId)), "entra só a conferida. " + Reasons(plan));
        Check.True(Reasons(plan).Contains("000002 Já tem um patch igual em Patches: x.ini") && Reasons(plan).Contains("000003 Já tem outro patch em Patches: x.ini, com topCleavage"), "patch existente");
        Check.True(Reasons(plan).Contains("00F000 O ID") && Reasons(plan).Contains("000001 Não achei Outro.esp") && Reasons(plan).Contains("12 Falta") && Reasons(plan).Contains("000004 Foi aprovada sem"), "outros motivos");
        Check.Equal(3, PatchPlan.Build(garments, mods, SakrVersion.Original, true).RuleCount, "a pessoa pode incluir as que já têm patch");
        Check.True(!plan.IsDraft && plan.Warnings.Count == 2, "avisa da falta do SAKR e do RobCo");
    }

    public void SavesANewFolderThatTheOrganizerCanInstall()
    {
        using var fake = new FakeMods();
        fake.Plugin("Roupas/Roupa.esp", 0, 1, 0x01000001);
        fake.Plugin("Roupas/Roupa.esm", 0, 1, 0x01000001);
        fake.Sakr("SAKR/SkimpyArmorKeywordResource.esm", name => name == "topFull" ? null : SakrEdition.Original.Id(name));
        PatchGarment[] garments = [Garment("000001"), Garment("000001", "Roupa.esm")];
        var plan = PatchPlan.Build(garments, ModsFolder.Scan(fake.Mods, garments.Select(g => g.Plugin)), SakrVersion.Original, false);
        var now = new DateTime(2026, 12, 15, 22, 45, 0);
        string first = plan.Save(fake.Out, now), second = plan.Save(fake.Out, now);
        Check.Equal("RASCUNHO SAKR patch 2026-12-15 22h45|RASCUNHO SAKR patch 2026-12-15 22h45 (2)", Path.GetFileName(first) + "|" + Path.GetFileName(second), "nunca por cima");
        Check.Equal("Roupa_SAKR.ini,Roupa_SAKR_2.ini", string.Join(',', Directory.GetFiles(Path.Combine(first, "F4SE", "Plugins", "RobCo_Patcher", "armor", "SAKR_Auto_Tagger")).Select(Path.GetFileName).Order()), "um arquivo por mod");
        Check.True(File.ReadAllText(Path.Combine(first, "LEIA-ME.txt")).Contains("RASCUNHO"), "o aviso vai junto");
    }

    /// O mesmo nome de arquivo com outros códigos: o patch da versão errada marcaria calça como sutiã, sem aviso nenhum.
    public void EachSakrGetsItsOwnPatch()
    {
        using var fake = new FakeMods();
        fake.Plugin("Roupas/Roupa.esp", 0, 1, 0x01000001);
        fake.Plugin("Roupas/RobCo.esp", 0, 1);
        fake.File("Roupas/F4SE/Plugins/RobCo_Patcher.dll", "");
        fake.Sakr("SAKR/SkimpyArmorKeywordResource.esm", SakrEdition.Original.Id);
        PatchGarment[] garments = [Garment("000001", "Roupa.esp", "topFull", "pantsLong")];
        PatchPlan Plan(SakrVersion version) => PatchPlan.Build(garments, ModsFolder.Scan(fake.Mods, ["Roupa.esp"]), version, false);
        string Codes(PatchPlan plan) => string.Join(',', plan.Files[0].Text.Split("keywordsToAdd=")[1].Trim().Split(',').Select(k => k.Split('|')[1]));

        Check.Equal("00080E,00081A", Codes(Plan(SakrVersion.Original)), "original");
        Check.Equal(0, Plan(SakrVersion.Original).Warnings.Count, "nada a avisar");
        var early = Plan(SakrVersion.Redux);
        Check.Equal("00080F,00081B", Codes(early), "Redux");
        Check.True(!early.IsDraft && early.Warnings.Single().Contains("é o outro, o SAKR original"), "o Redux não está ligado aqui");
        string saved = early.Save(fake.Out, new(2026, 12, 17, 13, 0, 0));
        Check.True(Path.GetFileName(saved).StartsWith("SAKR Redux patch") && File.ReadAllText(Path.Combine(saved, "LEIA-ME.txt")).Contains("Só serve para o SAKR Redux"), saved);

        // Instala o patch do original e depois troca para o Redux, esquecendo o patch ligado.
        fake.File("Patch velho/F4SE/Plugins/RobCo_Patcher/armor/a.ini", Plan(SakrVersion.Original).Files[0].Text);
        Check.Equal(0, Plan(SakrVersion.Original).RuleCount, "já tem patch");
        fake.Sakr("SAKR/SkimpyArmorKeywordResource.esm", SakrEdition.Redux.Id);
        var swapped = Plan(SakrVersion.Redux);
        Check.Equal(1, swapped.RuleCount, "o patch do outro SAKR não conta como patch desta roupa");
        Check.True(swapped.Warnings.Single().StartsWith("Desligue no Mod Organizer: Patch velho."), string.Join(" / ", swapped.Warnings));
        Check.Equal("Redux", string.Join(',', ModsFolder.FindSakr(fake.Mods)), "o programa vê qual está ligado");
    }

    public void NeverWritesInsideTheGameOrTheMods()
    {
        using var fake = new FakeMods();
        fake.Plugin("Roupas/Roupa.esp", 0, 1, 0x01000001);
        fake.Enable("Roupas");
        var plan = PatchPlan.Build([Garment("000001")], ModsFolder.Scan(fake.Mods, ["Roupa.esp"]), SakrVersion.Original, false);
        foreach (string place in new[] { fake.Mods, Path.Combine(fake.Mods, "Roupas"), Path.Combine(fake.Home, "MO2", "overwrite") })
            Check.Throws<InvalidDataException>(() => plan.Save(place, DateTime.Now), place);
        string game = Path.Combine(fake.Home, "Jogo", "Data");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(game, "Fallout4.esm"), "");
        Check.Throws<InvalidDataException>(() => plan.Save(Path.Combine(game, "Textures"), DateTime.Now), "pasta do jogo");
        Check.Equal(1, Directory.GetDirectories(fake.Mods).Length, "nada foi criado nos mods");
    }

    /// Tem gente que instala direto no jogo. O caminho vem do ModOrganizer.ini, com barras duplas.
    public void AlsoLooksInTheGameFolder()
    {
        using var fake = new FakeMods();
        fake.Plugin("Roupas/Roupa.esp", 0, 1, 0x01000001);
        string game = Path.Combine(fake.Home, "Jogo"), patches = Path.Combine(game, "Data", "F4SE", "Plugins", "RobCo_Patcher", "armor");
        Directory.CreateDirectory(patches);
        File.WriteAllText(Path.Combine(game, "Data", "F4SE", "Plugins", "RobCo_Patcher.dll"), "");
        File.WriteAllText(Path.Combine(patches, "z.ini"), "filterByArmors=Roupa.esp|000001:keywordsToAdd=SkimpyArmorKeywordResource.esm|00081A");
        File.WriteAllText(Path.Combine(fake.Home, "MO2", "ModOrganizer.ini"), $"[General]\r\ngameName=Fallout 4\r\ngamePath=@ByteArray({game.Replace("\\", "\\\\")})\r\n");
        var mods = ModsFolder.Scan(fake.Mods, ["Roupa.esp"]);
        Check.True(mods.HasRobCo, "RobCo na pasta do jogo");
        Check.Equal("pasta Data do jogo: z.ini", mods.Rules["roupa.esp|000001"][0].Where, "patch na pasta do jogo");
    }

    public void FolderWithoutModsIsExplained()
    {
        using var fake = new FakeMods();
        Check.Throws<InvalidDataException>(() => ModsFolder.Scan(fake.Out, []), "pasta vazia");
        Check.Throws<InvalidDataException>(() => ModsFolder.Scan(Path.Combine(fake.Out, "nada"), []), "não existe");
    }
}
