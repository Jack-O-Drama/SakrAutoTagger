using System.Buffers.Binary;
using Anatomy.Formats;
using Anatomy.GameData;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Sakr.Mods;
using Sakr.Project;

/// Um Mod Organizer de mentira, com um plugin de verdade gerado na hora.
sealed class FakeOrganizer : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "sakr-mo2-" + Guid.NewGuid().ToString("N"));

    public FakeOrganizer(string settings = "selected_profile=@ByteArray(Padr\\xc3\\xa3o)")
    {
        foreach (string folder in new[] { "mods/Roupas", "mods/Desligado", "profiles/Padrão", "profiles/Outro", "overwrite", "jogo/Data" }) Directory.CreateDirectory(Path.Combine(Root, folder));
        File.WriteAllText(Path.Combine(Root, "ModOrganizer.ini"), $"[General]\n{settings}\ngamePath=@ByteArray({Path.Combine(Root, "jogo").Replace("\\", "\\\\")})\n");
        File.WriteAllText(Path.Combine(Root, "profiles/Padrão/modlist.txt"), "# comentário\n-Desligado\n+Roupas\n");
        File.WriteAllText(Path.Combine(Root, "profiles/Padrão/plugins.txt"), "*Roupas.esp\n");
        File.WriteAllText(Path.Combine(Root, "profiles/Outro/modlist.txt"), "");
        File.WriteAllText(Path.Combine(Root, "profiles/Outro/plugins.txt"), "");

        var mod = new Fallout4Mod(ModKey.FromFileName("Roupas.esp"), Fallout4Release.Fallout4);
        Armor("Vestido", BipedObjectFlag.Body);
        Armor("Bolsa", BipedObjectFlag.Unnamed54);
        Armor("Chapéu", BipedObjectFlag.HairTop | BipedObjectFlag.HairLong);
        Armor("Luvas", BipedObjectFlag.LeftHand | BipedObjectFlag.RightHand);
        Armor(null, BipedObjectFlag.Body);
        Armor("Só masculina", BipedObjectFlag.Body, female: false);
        mod.WriteToBinary(new Noggog.FilePath(Path.Combine(Root, "mods/Roupas/Roupas.esp")));

        void Armor(string? name, BipedObjectFlag slots, bool female = true)
        {
            var addon = mod.ArmorAddons.AddNew();
            addon.BodyTemplate = new() { FirstPersonFlags = slots };
            var model = new Model { File = @"roupas\peca.nif" };
            addon.WorldModel = new Mutagen.Bethesda.Plugins.Records.GenderedItem<Model?>(model, female ? model : null);
            var armor = mod.Armors.AddNew();
            armor.Name = name;
            armor.BipedBodyTemplate = new() { FirstPersonFlags = slots };
            var link = new ArmorAddonModel { AddonIndex = 0 };
            link.ArmorAddon.SetTo(addon);
            armor.Armatures.Add(link);
        }
    }

    public void Dispose() => Directory.Delete(Root, true);
}

public sealed class ModsTests
{
    public void FindsTheInstanceFromAnyFolderInside()
    {
        using var organizer = new FakeOrganizer();
        foreach (string inside in new[] { "", "mods", "profiles/Outro", "mods/Roupas" })
        {
            var found = Mo2Instance.Open(Path.Combine(organizer.Root, inside));
            Check.Equal("Outro,Padrão|Padrão", $"{string.Join(',', found.Names)}|{found.Selected}", $"a partir de “{inside}”");
            Check.Equal(Path.Combine(organizer.Root, "jogo", "Data"), found.GameData, "pasta do jogo");
        }
        Check.Throws<InvalidDataException>(() => Mo2Instance.Open(Path.GetTempPath(), Path.Combine(organizer.Root, "nada")), "pasta qualquer");
    }

    /// É o caso de Jack: o ModOrganizer.ini fica nos dados do usuário e aponta para a pasta dos mods.
    public void FindsAGlobalInstanceFromItsModsFolder()
    {
        using var organizer = new FakeOrganizer();
        string globals = Path.Combine(organizer.Root, "globais"), ini = Path.Combine(globals, "Fallout 4", "ModOrganizer.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
        File.Move(Path.Combine(organizer.Root, "ModOrganizer.ini"), ini);
        File.AppendAllText(ini, $"[Settings]\nbase_directory={organizer.Root.Replace('\\', '/')}\nmod_directory=%BASE_DIR%/mods\n");
        foreach (var (name, text) in new[] { ("Estragada", "nada"), ("Skyrim", "[General]\ngameName=Skyrim Special Edition\n") })
        {
            Directory.CreateDirectory(Path.Combine(globals, name));
            File.WriteAllText(Path.Combine(globals, name, "ModOrganizer.ini"), text);
        }
        Check.Equal(1, Mo2Instance.Installed(globals).Count, "só a de Fallout 4");
        foreach (string inside in new[] { "", "mods", "mods/Roupas" })
        {
            var found = Mo2Instance.Open(Path.Combine(organizer.Root, inside), globals);
            Check.Equal($"{organizer.Root}|{Path.Combine(organizer.Root, "mods")}|Padrão", $"{found.Base}|{found.Mods}|{found.Selected}", $"a partir de “{inside}”");
        }
    }

    /// Uma portátil não fica na pasta das globais. O Mod Organizer deixa o endereço dela no registro de links do Nexus.
    public void FindsAPortableInstanceThroughTheNexusHandler()
    {
        using var portable = new FakeOrganizer();
        string globals = Path.Combine(portable.Root, "globais");
        Directory.CreateDirectory(globals);
        string At(string folder) => Path.Combine(folder, "ModOrganizer.exe").Replace("\\", "\\\\");
        File.WriteAllText(Path.Combine(globals, "nxmhandler.ini"), $"[handlers]\nsize=3\n1\\games=fallout4\n1\\executable={At(portable.Root)}\n2\\executable={At(Path.Combine(portable.Root, "sumiu"))}\n3\\executable={At(portable.Root)}\n");
        var found = Mo2Instance.Installed(globals);
        Check.Equal($"1|{portable.Root}|{Path.GetFileName(portable.Root)}", $"{found.Count}|{found[0].Root}|{found[0].Title}", "uma vez só, com o nome da pasta");
        File.WriteAllText(Path.Combine(globals, "nxmhandler.ini"), "estragado");
        Check.Equal(0, Mo2Instance.Installed(globals).Count, "registro estragado não atrapalha");
    }

    public void TellsTheGameFromTheMods()
    {
        foreach (string plugin in new[] { "Fallout4.esm", "DLCCoast.esm", "ccBGSFO4001-PipBoy(Black).esl", "ccOTMFO4001-Remnants.esl" }) Check.True(ModCatalog.IsGame(plugin), plugin);
        foreach (string plugin in new[] { "ASA.esp", "CCO.esp", "DLC Roupas.esp" }) Check.True(!ModCatalog.IsGame(plugin), plugin);
    }

    public void ReadsSettingsTheWayTheOrganizerWritesThem()
    {
        Check.Equal(@"C:\Jogos (x86)\Fallout 4", Mo2Instance.Unescape(@"@ByteArray(C:\\Jogos (x86)\\Fallout 4)"), "caminho");
        Check.Equal("Padrão", Mo2Instance.Unescape(@"@ByteArray(Padr\xc3\xa3o)"), "acento em bytes");
        Check.Equal("a b", Mo2Instance.Unescape("\"a b\""), "aspas");
        Check.Equal("C:/Jogos/Fallout 4", Mo2Instance.Unescape("C:/Jogos/Fallout 4"), "sem escape");
    }

    public void ListsOnlyWhatDressesAWoman()
    {
        using var organizer = new FakeOrganizer();
        var instance = Mo2Instance.Open(organizer.Root);
        var catalog = ModCatalog.Read(instance, "Padrão");
        Check.Equal("Roupas.esp|Roupas|2|False|1|2", string.Join('|', catalog.Mods.Single().Plugin, catalog.Mods[0].Folder, catalog.Mods[0].Garments, catalog.Mods[0].IsGame, catalog.Unnamed, catalog.Accessories), "catálogo");
        var garments = catalog.Choose(["roupas.esp"]).Garments;
        Check.Equal("Bolsa:False,Vestido:True", string.Join(',', garments.Select(g => $"{g.Name}:{g.ReplacesBody}")), "ordem e slot 33");
        Check.Equal($"roupas.esp|{garments[1].LocalId}".ToLowerInvariant(), garments[1].Key, "mesma chave das decisões");
        Check.Equal(6, garments[1].LocalId.Length, "id com seis algarismos, como no patch");
        Check.Equal(0, catalog.Choose([]).Garments.Count, "nenhum mod escolhido");
        Check.Equal(0, ModCatalog.Read(instance, "Outro").Mods.Count, "perfil vazio");
    }

    public void MissingMeshSaysWhichOne()
    {
        using var organizer = new FakeOrganizer();
        using var package = new FakePackage();
        var memo = new FingerprintMemo(Path.Combine(package.Root, "impressoes.json"));
        var source = ModCatalog.Read(Mo2Instance.Open(organizer.Root), "Padrão").Choose(["Roupas.esp"], memo);
        try { source.Load(source.Garments[0], new Analyzer(package.Root).Skin); throw new Exception("deveria falhar"); }
        catch (InvalidDataException e) { Check.True(e.Message.Contains(@"meshes/roupas/peca.nif") && e.Message.Contains("BodySlide"), e.Message); }
        Check.True(source.Recall(source.Garments[0]) is null, "o que falhou não é lembrado");
    }
}

public sealed class ColorTests
{
    private static byte[] Dds(int width, int height, int levels, uint bits, params byte[] pixels)
    {
        var data = new byte[128 + pixels.Length];
        "DDS "u8.CopyTo(data);
        void Put(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        Put(4, 124); Put(12, (uint)height); Put(16, (uint)width); Put(28, (uint)levels); Put(76, 32);
        if (bits == 0) { Put(80, 4); "DXT1"u8.CopyTo(data.AsSpan(84)); }
        else { Put(80, 0x41); Put(88, bits); Put(92, 0xff0000); Put(96, 0xff00); Put(100, 0xff); Put(104, 0xff000000); }
        pixels.CopyTo(data, 128);
        return data;
    }

    public void PicksTheStoredReductionThatFits()
    {
        // 2 × 2 vermelho e, depois, a redução 1 × 1 azul.
        byte[] red = [0, 0, 255, 255], blue = [255, 0, 0, 128];
        var file = Dds(2, 2, 2, 32, [.. red, .. red, .. red, .. red, .. blue]);
        Check.Equal("2x2 0,0,255,255", Show(DdsColorReader.Read(file)), "cabe inteira");
        Check.Equal("1x1 255,0,0,128", Show(DdsColorReader.Read(file, 1)), "usa a redução");
        Check.Equal("1x1 0,0,255,255", Show(DdsColorReader.Read(file[..^4], 1)), "redução prometida que não veio");
        Check.Throws<InvalidDataException>(() => DdsColorReader.Read(file[..130]), "truncada");
        static string Show(ColorImage image) => $"{image.Width}x{image.Height} {string.Join(',', image.Bgra[..4])}";
    }

    public void ReadsCompressedColor()
    {
        // Vermelho puro e azul puro em 565; índices 0, 1, 2 e 3 na primeira linha.
        var image = DdsColorReader.Read(Dds(4, 4, 1, 0, 0x00, 0xf8, 0x1f, 0x00, 0b11100100, 0, 0, 0));
        Check.Equal("0,0,255,255 255,0,0,255 85,0,170,255 170,0,85,255", string.Join(' ', Enumerable.Range(0, 4).Select(i => string.Join(',', image.Bgra[(4 * i)..(4 * i + 4)]))), "quatro tons");
    }

    public void PaletteUsesGreenAsColumnAndIndexAsRow()
    {
        var palette = new ColorImage(2, 2, [10, 10, 10, 255, 20, 20, 20, 255, 30, 30, 30, 255, 40, 40, 40, 255]);
        var painted = DdsColorReader.Palette(new(2, 1, [1, 0, 2, 9, 3, 255, 4, 8]), palette, 1);
        Check.Equal("30,30,30,9,40,40,40,8", string.Join(',', painted.Bgra), "linha de baixo, pontas, alfa mantido");
    }
}

public sealed class ReferenceBodiesTests
{
    private static string Cbbe(string mod, string text = "não é uma malha")
    {
        string folder = Path.Combine(mod, "Tools", "BodySlide", "ShapeData", "CBBE");
        Directory.CreateDirectory(folder);
        foreach (string file in new[] { "CBBEBody.nif", "CBBEBody.osd", "CBBEBodyReduced.nif", "CBBEBodyReduced.osd" }) File.WriteAllText(Path.Combine(folder, file), text);
        return folder;
    }

    public void FindsTheBodyEvenInAModThatIsOff()
    {
        using var organizer = new FakeOrganizer();
        var instance = Mo2Instance.Open(organizer.Root);
        Check.Equal(0, ReferenceBodies.Find(instance, "Padrão").Count, "sem CBBE");
        string off = Cbbe(Path.Combine(organizer.Root, "mods", "Desligado")), on = Cbbe(Path.Combine(organizer.Root, "mods", "Roupas")), game = Cbbe(instance.GameData);
        Check.Equal(string.Join('|', on, off, game), string.Join('|', ReferenceBodies.Find(instance, "Padrão").Select(source => source.Folder)), "o ligado primeiro");
        File.Delete(Path.Combine(on, "CBBEBodyReduced.osd"));
        Check.Equal(2, ReferenceBodies.Find(instance, "Padrão").Count, "faltando um arquivo, não serve");

        string download = Path.Combine(organizer.Root, "baixado", "CBBE", "00 Principal"), inside = Cbbe(download);
        foreach (string folder in new[] { download, Path.Combine(organizer.Root, "baixado"), inside })
            Check.Equal(inside, ReferenceBodies.Find(folder).Single().Folder, "pasta escolhida: " + folder);
    }

    public void ABadBodyIsRefusedAndNothingIsLeftBehind()
    {
        using var organizer = new FakeOrganizer();
        string home = Path.Combine(organizer.Root, "programa", "referencia"), bad = Cbbe(Path.Combine(organizer.Root, "mods", "Roupas"));
        Check.Throws<InvalidDataException>(() => ReferenceBodies.Build([new(bad)], home), "arquivo estragado");
        Check.Throws<InvalidDataException>(() => ReferenceBodies.Build([], home), "nenhum");
        Check.True(!Directory.Exists(home) && !Directory.Exists(home + ".tmp"), "sem restos");
    }

    public void ReadsTheSlidersOfBodySlide()
    {
        byte[] Number(float value) => BitConverter.GetBytes(value);
        byte[] file = [.. "\0DSO"u8, 1, 0, 0, 0, 2, 0, 0, 0, 4, .. "Coxa"u8, 2, 0, 5, 0, .. Number(1), .. Number(2), .. Number(3), 9, 0, .. Number(0), .. Number(-1), .. Number(.5f), 5, .. "Vazio"u8, 0, 0];
        var sliders = Anatomy.Formats.OsdReader.Read(file);
        Check.Equal("5,9|3|-1|0", $"{string.Join(',', sliders["coxa"].Vertices)}|{sliders["Coxa"].Moves[0].Z}|{sliders["Coxa"].Moves[1].Y}|{sliders["Vazio"].Vertices.Length}", "sliders");
        for (int size = 0; size < file.Length; size += 7) Check.Throws<InvalidDataException>(() => Anatomy.Formats.OsdReader.Read(file[..size]), $"cortado em {size}");
    }
}
