using System.Text;
using System.Text.RegularExpressions;
using Sakr.Review;

namespace Sakr.Export;

/// <summary>Uma roupa aprovada, candidata ao patch.</summary>
public sealed record PatchGarment(string Plugin, string LocalId, string Name, KeywordChoice Choice);

public sealed record PatchFile(string Plugin, string FileName, IReadOnlyList<PatchRule> Rules, string Text);

/// <param name="Reason">Frase pronta para a tela.</param>
public sealed record LeftOut(PatchGarment Garment, string Reason);

/// <summary>
/// O patch inteiro, antes de gravar: o que entra, o que fica de fora e por quê. Montar não escreve nada.
/// </summary>
/// <param name="Sakr">A versão do SAKR para a qual o patch serve, com os códigos dela.</param>
/// <param name="IsDraft">O ESM do SAKR instalado não deu para entender, então os IDs das keywords não têm garantia.</param>
public sealed partial record PatchPlan(SakrEdition Sakr, IReadOnlyList<PatchFile> Files, IReadOnlyList<LeftOut> LeftOut, IReadOnlyList<string> Warnings, bool IsDraft)
{
    public const string PatchFolder = "F4SE/Plugins/RobCo_Patcher/armor/SAKR_Auto_Tagger";

    public int RuleCount => Files.Sum(file => file.Rules.Count);

    /// <param name="version">Para qual SAKR. A marcação é a mesma, só mudam os códigos.</param>
    /// <param name="includePatched">Também gera regra para roupa que já tem patch do SAKR instalado.</param>
    public static PatchPlan Build(IEnumerable<PatchGarment> garments, ModsFolder mods, SakrVersion version, bool includePatched)
    {
        var sakr = mods.Edition(version);
        var rules = new List<PatchRule>();
        var leftOut = new List<LeftOut>();
        foreach (var garment in garments)
        {
            string? reason = Obstacle(garment, mods, version, includePatched);
            if (reason is null) rules.Add(new(garment.Plugin, garment.LocalId.ToUpperInvariant(), garment.Name, garment.Choice));
            else leftOut.Add(new(garment, reason));
        }
        // A mesma roupa duas vezes daria duas regras no jogo.
        foreach (var repeated in rules.GroupBy(rule => rule.Key).Where(group => group.Count() > 1).ToArray())
            foreach (var rule in repeated)
            {
                rules.Remove(rule);
                leftOut.Add(new(new(rule.Plugin, rule.LocalId, rule.Name, rule.Choice), "A mesma roupa aparece mais de uma vez na lista."));
            }

        bool installed = mods.Installed.Any(edition => edition.Version == version), draft = !installed && mods.HasUnknownSakr;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = rules.GroupBy(rule => rule.Plugin, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase).Select(group =>
        {
            PatchRule[] ordered = [.. group.OrderBy(rule => rule.LocalId, StringComparer.Ordinal)];
            string stem = Unsafe().Replace(Path.GetFileNameWithoutExtension(group.Key), "_"), name = stem + "_SAKR.ini";
            // Roupa.esp e Roupa.esm dariam o mesmo nome.
            for (int i = 2; !names.Add(name); i++) name = $"{stem}_SAKR_{i}.ini";
            return new PatchFile(group.Key, name, ordered, PatchText.Write(group.Key, ordered, sakr, draft));
        }).ToArray();

        var warnings = new List<string>();
        string mine = SakrEdition.Label(version), other = SakrEdition.Label(version == SakrVersion.Redux ? SakrVersion.Original : SakrVersion.Redux);
        if (draft) warnings.Add("Não consegui achar as keywords no SkimpyArmorKeywordResource.esm instalado. O patch sai como rascunho, porque os códigos podem ser outros.");
        else if (mods.Installed.Count > 1) warnings.Add($"Há perfis com o {mine} e outros com o {other}. Este patch é só para o {mine}: ligue apenas nos perfis dele, porque no outro as keywords sairiam trocadas.");
        else if (!installed && mods.Installed.Count == 1) warnings.Add($"Este patch é para o {mine}, mas o SAKR ligado no seu Mod Organizer é o outro, o {other}. Não ligue o patch junto com ele: os códigos mudam de um para o outro, e as keywords sairiam trocadas.");
        else if (!installed) warnings.Add("Nenhum SAKR está entre os mods ligados. Sem ele, o jogo ignora o patch.");
        if (installed && !sakr.IsKnown) warnings.Add($"Esta versão do {mine} é mais nova do que a que o programa conhece. Usei os códigos lidos do arquivo instalado. Confira uma roupa no jogo.");
        string[] wrong = [.. mods.Rules.Values.SelectMany(list => list).Where(rule => rule.For != version).Select(rule => rule.Mod).Distinct().Order()];
        if (wrong.Length > 0 && mods.Installed.Count < 2) warnings.Add($"{(installed ? "Desligue" : $"Quando trocar para o {mine}, desligue")} no Mod Organizer: {string.Join(", ", wrong)}. {(wrong.Length == 1 ? "É um patch" : "São patches")} para o {other}, e com o {mine} {(wrong.Length == 1 ? "ele marcaria" : "eles marcariam")} as keywords erradas.");
        if (!mods.HasRobCo) warnings.Add("O RobCo Patcher não está entre os mods ligados. Sem ele, o jogo ignora o patch.");
        string[] light = [.. files.Select(file => file.Plugin).Where(plugin => mods.Plugins.GetValueOrDefault(plugin.ToLowerInvariant())?.IsLight == true)];
        if (light.Length > 0) warnings.Add($"Plugin leve (ESL): {string.Join(", ", light)}. Confira uma roupa {(light.Length == 1 ? "dele" : "de cada um")} no jogo, porque o RobCo trata esse tipo de um jeito próprio.");
        return new(sakr, files, leftOut, warnings, draft);
    }

    private static string? Obstacle(PatchGarment garment, ModsFolder mods, SakrVersion version, bool includePatched)
    {
        if (garment.Choice.Keywords.Count == 0) return "Foi aprovada sem nenhuma keyword, então não há o que acrescentar.";
        if (garment.Plugin.Length == 0 || !Id().IsMatch(garment.LocalId)) return "Falta o mod ou o ID da roupa. O chaves.csv não veio com a pasta?";
        // Esses sinais separam os campos no arquivo do RobCo.
        if (garment.Plugin.AsSpan().IndexOfAny(",:|=") >= 0) return $"O nome do mod tem um sinal que o RobCo usa como separador: {garment.Plugin}.";
        if (!mods.Plugins.TryGetValue(garment.Plugin.ToLowerInvariant(), out var plugin)) return $"Não achei {garment.Plugin} nos mods ligados.";
        if (plugin is null) return $"Não consegui ler {garment.Plugin} para conferir a roupa.";
        uint id = Convert.ToUInt32(garment.LocalId, 16);
        if (!plugin.Own.Contains(id) || plugin.IsLight && id > 0xFFF) return $"O ID {garment.LocalId} não é de uma roupa criada por {garment.Plugin}. O mod pode ter sido atualizado.";
        if (!includePatched && mods.Rules.TryGetValue($"{garment.Plugin}|{garment.LocalId}".ToLowerInvariant(), out var all) && all.Where(rule => rule.For == version).ToArray() is { Length: > 0 } existing)
        {
            bool same = existing.SelectMany(rule => rule.Keywords).ToHashSet().SetEquals(garment.Choice.Names);
            string where = string.Join(", ", existing.Select(rule => rule.Where).Distinct());
            return same ? $"Já tem um patch igual em {where}." : $"Já tem outro patch em {where}, com {string.Join(", ", existing.SelectMany(rule => rule.Keywords).Distinct())}. Os dois se somariam no jogo.";
        }
        return null;
    }

    /// <summary>
    /// Grava numa pasta nova, com a estrutura que o Mod Organizer 2 instala, e lê tudo de volta para conferir. Nunca grava
    /// por cima de nada nem dentro do jogo ou dos mods.
    /// </summary>
    /// <returns>A pasta criada.</returns>
    /// <exception cref="InvalidDataException">O destino não serve ou a conferência falhou. A mensagem está pronta para a tela.</exception>
    public string Save(string destination, DateTime now)
    {
        if (RuleCount == 0) throw new InvalidDataException("Nenhuma roupa entrou no patch.");
        if (GameFolder(destination) is { } game) throw new InvalidDataException($"Essa pasta faz parte do jogo ou dos seus mods ({game}). Escolha uma fora dali: o programa não instala nada.");
        string stem = Path.Combine(destination, (IsDraft ? "RASCUNHO " : "") + $"{(Sakr.Version == SakrVersion.Redux ? "SAKR Redux" : "SAKR")} patch {now:yyyy-MM-dd HH'h'mm}"), root = stem;
        for (int i = 2; Directory.Exists(root) || File.Exists(root); i++) root = $"{stem} ({i})";

        string folder = Path.Combine([root, .. PatchFolder.Split('/')]);
        Directory.CreateDirectory(folder);
        foreach (var file in Files) File.WriteAllText(Path.Combine(folder, file.FileName), file.Text, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(root, "LEIA-ME.txt"), Guide(now), new UTF8Encoding(true));

        foreach (var file in Files)
        {
            var read = PatchText.Read(File.ReadAllText(Path.Combine(folder, file.FileName)), Sakr).Select(rule => $"{rule.Key}={string.Join(',', rule.Keywords)}");
            if (!read.SequenceEqual(file.Rules.Select(rule => $"{rule.Key}={string.Join(',', rule.Choice.Names)}")))
                throw new InvalidDataException($"O arquivo {file.FileName} não ficou como deveria. Não instale a pasta {root}.");
        }
        return root;
    }

    private string Guide(DateTime now)
    {
        var text = new StringBuilder();
        text.AppendLine($"Patch do {SakrEdition.Label(Sakr.Version)} para RobCo Patcher, gerado em {now:dd/MM/yyyy 'às' HH:mm}.")
            .AppendLine($"Só serve para o {SakrEdition.Label(Sakr.Version)}. No outro SAKR os códigos mudam, e as keywords sairiam trocadas.").AppendLine();
        if (IsDraft) text.AppendLine("ISTO É UM RASCUNHO. Não instale: o SkimpyArmorKeywordResource.esm instalado não deu para entender.").AppendLine();
        else text.AppendLine("Para testar, instale esta pasta como um mod novo no Mod Organizer 2, de preferência num perfil separado.").AppendLine("Para desfazer, desligue esse mod. Nenhum arquivo dos seus mods foi alterado.").AppendLine();
        text.AppendLine($"{RuleCount} roupas em {Files.Count} arquivos:");
        foreach (var file in Files) text.AppendLine($"  {file.FileName}: {file.Rules.Count} de {file.Plugin}");
        foreach (string warning in Warnings) text.AppendLine().AppendLine("Atenção: " + warning);
        if (LeftOut.Count > 0)
        {
            text.AppendLine().AppendLine($"{LeftOut.Count} roupas aprovadas ficaram de fora:");
            foreach (var item in LeftOut) text.AppendLine($"  {item.Garment.Name} ({item.Garment.Plugin}): {item.Reason}");
        }
        return text.ToString();
    }

    /// Sobe a partir do destino procurando sinais do jogo ou do Mod Organizer.
    private static string? GameFolder(string destination)
    {
        var folder = new DirectoryInfo(Path.GetFullPath(destination));
        string below = "";
        for (; folder is not null; below = folder.Name, folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Fallout4.esm")) || File.Exists(Path.Combine(folder.FullName, "Fallout4.exe"))) return folder.FullName;
            bool organizer = File.Exists(Path.Combine(folder.FullName, "ModOrganizer.ini")) || File.Exists(Path.Combine(folder.FullName, "ModOrganizer.exe")) || Directory.Exists(Path.Combine(folder.FullName, "profiles"));
            if (organizer && below.ToLowerInvariant() is ("mods" or "overwrite" or "profiles")) return Path.Combine(folder.FullName, below);
        }
        return null;
    }

    [GeneratedRegex("^[0-9A-Fa-f]{6}$")]
    private static partial Regex Id();
    [GeneratedRegex(@"[^A-Za-z0-9 ._()\-]")]
    private static partial Regex Unsafe();
}
