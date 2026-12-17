using System.Globalization;
using System.Text;

namespace Anatomy.GameData;

/// <summary>Uma instalação do Mod Organizer 2: onde ficam os mods, os perfis e o jogo. Só lê o ModOrganizer.ini.</summary>
/// <param name="Root">Onde está o ModOrganizer.ini. Numa instância global, fica nos dados do usuário, longe dos mods.</param>
/// <param name="Base">Pasta que a pessoa conhece, onde ficam os mods e os perfis.</param>
/// <param name="GameData">Pasta Data do jogo.</param>
/// <param name="Selected">O perfil aberto no Mod Organizer, se ele ainda existir.</param>
public sealed record Mo2Instance(string Root, string Base, string Mods, string Overwrite, string Profiles, string GameData, IReadOnlyList<string> Names, string? Selected)
{
    /// Onde o Mod Organizer guarda as instâncias globais, uma pasta para cada.
    private static string Globals => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer");

    /// <summary>Nome da instância, para escolher entre várias. Numa portátil, é o da pasta dela.</summary>
    public string Title => Path.GetFileName(Path.TrimEndingDirectorySeparator(Root));

    public string ProfilePath(string name) => Path.Combine(Profiles, name);

    /// <param name="folder">A pasta da instância, a dos mods ou qualquer uma dentro delas.</param>
    /// <param name="globals">Onde procurar instâncias globais. Nulo usa o lugar padrão.</param>
    /// <exception cref="InvalidDataException">Não é uma instância utilizável. A mensagem está pronta para a tela.</exception>
    public static Mo2Instance Open(string folder, string? globals = null)
    {
        folder = Path.GetFullPath(folder);
        DirectoryInfo? place = new(folder);
        for (int i = 0; i < 4 && place is not null; i++, place = place.Parent)
            if (File.Exists(Path.Combine(place.FullName, "ModOrganizer.ini"))) return Read(place.FullName);
        return Installed(globals).FirstOrDefault(instance => IsUnder(instance.Base, folder) || IsUnder(instance.Mods, folder) || IsUnder(instance.Profiles, folder))
            ?? throw new InvalidDataException("Nenhum Mod Organizer 2 usa essa pasta. Escolha a que tem “mods” e “profiles” dentro.");
    }

    /// <summary>As instâncias de Fallout 4 deste usuário: as globais e as portáteis que o Mod Organizer registrou para abrir links do Nexus.</summary>
    public static IReadOnlyList<Mo2Instance> Installed(string? globals = null)
    {
        var found = new List<Mo2Instance>();
        globals ??= Globals;
        if (!Directory.Exists(globals)) return found;
        foreach (string root in Directory.GetDirectories(globals).Order(StringComparer.OrdinalIgnoreCase).Concat(Portable(Path.Combine(globals, "nxmhandler.ini"))).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string file = Path.Combine(root, "ModOrganizer.ini");
            // Uma instância de outro jogo ou estragada não impede de achar a certa.
            try { if (File.Exists(file) && Settings(file).GetValueOrDefault("General/gameName", "Fallout 4") == "Fallout 4") found.Add(Read(root)); }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return found;
    }

    /// Pastas de onde um ModOrganizer.exe já foi usado. As que sumiram ou não têm instância dentro ficam de fora depois.
    private static string[] Portable(string handlers)
    {
        try
        {
            return !File.Exists(handlers) ? [] : [.. Settings(handlers).Values.Where(value => Path.GetFileName(value.Replace('\\', '/')).Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase))
                .Select(value => Path.GetDirectoryName(Path.GetFullPath(value))).OfType<string>()];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    private static Mo2Instance Read(string root)
    {
        var values = Settings(Path.Combine(root, "ModOrganizer.ini"));
        string based = values.TryGetValue("Settings/base_directory", out var value) && value.Length > 0 ? Path.GetFullPath(value, root) : root;
        string At(string key, string usual) => values.TryGetValue("Settings/" + key, out var set) && set.Length > 0
            ? Path.GetFullPath(set.Replace("%BASE_DIR%", based, StringComparison.OrdinalIgnoreCase), based) : Path.Combine(based, usual);

        string mods = At("mod_directory", "mods"), profiles = At("profiles_directory", "profiles");
        if (!Directory.Exists(mods) || !Directory.Exists(profiles)) throw new InvalidDataException($"O Mod Organizer aponta para pastas que não existem: {mods} e {profiles}.");
        string data = values.TryGetValue("General/gamePath", out var game) && game.Length > 0 ? Path.Combine(game, "Data") : "";
        if (!Directory.Exists(data)) throw new InvalidDataException("Não achei a pasta do Fallout 4 que o Mod Organizer usa. Abra o Mod Organizer uma vez e tente de novo.");
        string[] names = [.. Directory.GetDirectories(profiles).Where(path => File.Exists(Path.Combine(path, "modlist.txt"))).Select(path => Path.GetFileName(path)).Order(StringComparer.OrdinalIgnoreCase)];
        if (names.Length == 0) throw new InvalidDataException("Esse Mod Organizer não tem nenhum perfil com lista de mods.");
        return new(root, based, mods, At("overwrite_directory", "overwrite"), profiles, data, names,
            values.TryGetValue("General/selected_profile", out var chosen) ? names.FirstOrDefault(name => name.Equals(chosen, StringComparison.OrdinalIgnoreCase)) : null);
    }

    private static bool IsUnder(string root, string path)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> Settings(string file)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string section = "";
        // O Mod Organizer mantém o arquivo aberto enquanto funciona.
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1]; continue; }
            int equals = line.IndexOf('=');
            if (equals > 0 && !line.StartsWith(';')) values[$"{section}/{line[..equals].Trim()}"] = Unescape(line[(equals + 1)..].Trim());
        }
        return values;
    }

    /// O formato do Qt: aspas, @ByteArray(...) e barras invertidas de escape. Num ByteArray, acentos vêm em bytes UTF-8.
    public static string Unescape(string text)
    {
        bool bytes = text.StartsWith("@ByteArray(", StringComparison.Ordinal) && text.EndsWith(')');
        if (bytes) text = text["@ByteArray(".Length..^1];
        else if (text is ['"', .., '"']) text = text[1..^1];
        if (!text.Contains('\\')) return text;
        var output = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\\' || i + 1 == text.Length) { output.Append(text[i]); continue; }
            char next = text[++i];
            if (next == 'x')
            {
                int end = i + 1;
                while (end < text.Length && end < i + 5 && char.IsAsciiHexDigit(text[end])) end++;
                if (end > i + 1) { output.Append((char)int.Parse(text.AsSpan(i + 1, end - i - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i = end - 1; continue; }
            }
            output.Append(next switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => next });
        }
        string result = output.ToString();
        return bytes && result.All(c => c < 256) ? Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(result)) : result;
    }
}
