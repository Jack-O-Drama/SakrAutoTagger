using System.Text.RegularExpressions;
using Sakr.Classification;
using Sakr.Review;
using static Sakr.Words.Language;

namespace Sakr.Export;

/// <param name="Where">Mod e arquivo, para a pessoa achar.</param>
/// <param name="Mod">Pasta do mod, para dizer qual desligar.</param>
/// <param name="For">SAKR para o qual a regra foi feita. No outro, ela marca outra coisa.</param>
public sealed record ExistingRule(string Where, string Mod, SakrVersion For, IReadOnlyList<string> Keywords);

/// <summary>
/// O que já existe na pasta de mods do Mod Organizer 2. Só lê. Mods desligados em todos os perfis não contam, porque não
/// chegam ao jogo.
/// </summary>
public sealed partial class ModsFolder
{
    public string Root { get; }
    /// <summary>As versões do SAKR entre os mods ligados. Duas quando cada perfil usa uma.</summary>
    public IReadOnlyList<SakrEdition> Installed { get; }
    /// <summary>Há um ESM do SAKR que não deu para entender, então não se sabe o que os códigos querem dizer no jogo.</summary>
    public bool HasUnknownSakr { get; }
    /// <summary>Sem o RobCo Patcher, o jogo ignora o patch.</summary>
    public bool HasRobCo { get; }
    /// <summary>Regras do SAKR já instaladas, por roupa.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ExistingRule>> Rules { get; }
    /// <summary>Plugins pedidos, por nome em minúsculas. Nulo quando o arquivo existe mas não pôde ser lido.</summary>
    public IReadOnlyDictionary<string, PluginFile?> Plugins { get; }

    /// <summary>Os códigos do arquivo instalado, quando a versão é a mesma. Senão, os que o programa conhece.</summary>
    public SakrEdition Edition(SakrVersion version) => Installed.FirstOrDefault(edition => edition.Version == version) ?? SakrEdition.Of(version);

    private ModsFolder(string root, IReadOnlyList<SakrEdition> installed, bool unknown, bool robCo, IReadOnlyDictionary<string, IReadOnlyList<ExistingRule>> rules, IReadOnlyDictionary<string, PluginFile?> plugins) =>
        (Root, Installed, HasUnknownSakr, HasRobCo, Rules, Plugins) = (root, installed, unknown, robCo, rules, plugins);

    /// <param name="plugins">Mods das roupas que serão exportadas.</param>
    /// <param name="gameData">Pasta Data do jogo. Nula para procurar no ModOrganizer.ini do lado dos mods.</param>
    /// <exception cref="InvalidDataException">Não parece uma pasta de mods.</exception>
    public static ModsFolder Scan(string root, IEnumerable<string> plugins, string? gameData = null)
    {
        if (!Directory.Exists(root)) throw new InvalidDataException(L("Essa pasta não existe mais. Escolha outra.", "That folder no longer exists. Choose another."));
        var wanted = plugins.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var installed = new List<SakrEdition>();
        bool unknown = false;
        var patches = new List<(string Mod, string File, string Text)>();
        var found = new Dictionary<string, PluginFile?>();

        // Há quem instale direto na pasta do jogo, por fora do Mod Organizer.
        string? data = gameData ?? GameData(root);
        bool looksLikeMods = false, robCo = false;
        foreach (string folder in Folders(root, data))
        {
            string mod = folder == data ? L("pasta Data do jogo", "the game's Data folder") : Path.GetFileName(folder);
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                string name = Path.GetFileName(file);
                if (Path.GetExtension(name).ToLowerInvariant() is not (".esp" or ".esm" or ".esl")) continue;
                looksLikeMods |= folder != data;
                if (name.Equals(SakrCatalog.Plugin, StringComparison.OrdinalIgnoreCase))
                {
                    var edition = SakrEdition.Read(file);
                    if (edition is null) unknown = true;
                    else if (installed.All(other => other.Version != edition.Version)) installed.Add(edition);
                }
                if (!wanted.Contains(name)) continue;
                PluginFile? plugin = null;
                try { plugin = PluginFile.Read(file, "ARMO"); } catch (InvalidDataException) { }
                string key = name.ToLowerInvariant();
                // Em mais de um mod, só um deles chega ao jogo. Vale o que está nos dois.
                found[key] = !found.TryGetValue(key, out var other) ? plugin : plugin is null || other is null ? null
                    : new(plugin.IsLight || other.IsLight, plugin.Own.Intersect(other.Own).ToHashSet());
            }
            robCo |= File.Exists(Path.Combine(folder, "F4SE", "Plugins", "RobCo_Patcher.dll"));
            string armor = Path.Combine(folder, "F4SE", "Plugins", "RobCo_Patcher", "armor");
            if (!Directory.Exists(armor)) continue;
            looksLikeMods |= folder != data;
            patches.AddRange(Directory.EnumerateFiles(armor, "*.ini", SearchOption.AllDirectories).Select(file => (mod, Path.GetFileName(file), File.ReadAllText(file))));
        }
        if (!looksLikeMods) throw new InvalidDataException(L("Não achei nenhum mod nessa pasta. Escolha a pasta “mods” do Mod Organizer 2.", "I found no mods in that folder. Choose the “mods” folder of Mod Organizer 2."));

        // Sem pista no arquivo, vale a versão instalada. Na dúvida, o original, que é bem mais velho.
        var usual = installed.Count == 1 ? installed[0].Version : SakrVersion.Original;
        var rules = new Dictionary<string, List<ExistingRule>>();
        foreach (var (mod, file, text) in patches)
        {
            var version = PatchText.MadeFor(text) ?? usual;
            foreach (var rule in PatchText.Read(text, installed.FirstOrDefault(edition => edition.Version == version) ?? SakrEdition.Of(version)))
            {
                if (!rules.TryGetValue(rule.Key, out var list)) rules[rule.Key] = list = [];
                list.Add(new($"{mod}: {file}", mod, version, rule.Keywords));
            }
        }
        return new(root, installed, unknown, robCo, rules.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<ExistingRule>)pair.Value), found);
    }

    /// <summary>As versões do SAKR ligadas no Mod Organizer, sem ler o resto. Vazia quando não dá para saber.</summary>
    public static IReadOnlyList<SakrVersion> FindSakr(string? root)
    {
        try
        {
            return root is null || !Directory.Exists(root) ? [] : [.. Folders(root, GameData(root)).Select(folder => Path.Combine(folder, SakrCatalog.Plugin)).Where(File.Exists)
                .Select(SakrEdition.Read).OfType<SakrEdition>().Select(edition => edition.Version).Distinct()];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// Mods ligados em algum perfil, a pasta overwrite e a pasta do jogo.
    private static string[] Folders(string root, string? data)
    {
        var enabled = EnabledMods(root);
        string overwrite = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)) ?? root, "overwrite");
        return [.. Directory.GetDirectories(root).Where(folder => enabled is null || enabled.Contains(Path.GetFileName(folder))).Append(overwrite).Append(data ?? "").Where(Directory.Exists)];
    }

    /// Lida do ModOrganizer.ini, do lado da pasta de mods. Nulo quando não dá para saber.
    private static string? GameData(string root)
    {
        string settings = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)) ?? root, "ModOrganizer.ini");
        if (!File.Exists(settings)) return null;
        var match = GamePath().Match(File.ReadAllText(settings));
        string data = match.Success ? Path.Combine(match.Groups[1].Value.Replace(@"\\", @"\"), "Data") : "";
        return Directory.Exists(data) ? data : null;
    }

    [GeneratedRegex(@"^gamePath=(?:@ByteArray\()?(.+?)\)?\s*$", RegexOptions.Multiline)]
    private static partial Regex GamePath();

    /// Nulo quando não há perfis do lado da pasta. Nesse caso todos os mods contam.
    private static HashSet<string>? EnabledMods(string root)
    {
        string profiles = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)) ?? root, "profiles");
        if (!Directory.Exists(profiles)) return null;
        var lists = Directory.GetDirectories(profiles).Select(profile => Path.Combine(profile, "modlist.txt")).Where(File.Exists).ToArray();
        if (lists.Length == 0) return null;
        return lists.SelectMany(File.ReadAllLines).Where(line => line.StartsWith('+')).Select(line => line[1..].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
