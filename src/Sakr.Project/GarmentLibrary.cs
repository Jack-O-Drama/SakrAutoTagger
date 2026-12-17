using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static Sakr.Words.Language;

namespace Sakr.Project;

/// <param name="Code">Identificador da peça no pacote.</param>
/// <param name="Name">Nome no jogo. Sem chaves.csv, é o próprio código.</param>
/// <param name="ReplacesBody">Slot 33: no jogo a roupa entra no lugar do corpo, então a pele visível é a da própria roupa.</param>
public sealed record GarmentEntry(string Code, string Folder, string Name, string EditorId, string Mod, string Plugin, string Author, bool ReplacesBody, string LocalId = "")
{
    /// <summary>Identifica a roupa no jogo, seja qual for o pacote ou a ordem dos mods. Sem dados do mod, resta o código.</summary>
    public string Key => Plugin.Length > 0 && LocalId.Length > 0 ? $"{Plugin}|{LocalId}".ToLowerInvariant() : "pacote|" + Code;
}

/// <summary>Pasta aberta no programa: uma subpasta por roupa e a subpasta "corpos". Só lê.</summary>
public sealed class GarmentLibrary : IGarmentSource
{
    private readonly FingerprintMemo? _memo;
    public string Root { get; }
    public IReadOnlyList<GarmentEntry> Garments { get; }

    private GarmentLibrary(string root, IReadOnlyList<GarmentEntry> garments, FingerprintMemo? memo) => (Root, Garments, _memo) = (root, garments, memo);

    /// <param name="memo">Impressões já conhecidas. Sem ele, toda roupa é lida de novo.</param>
    /// <exception cref="InvalidDataException">A pasta não é um pacote. A mensagem diz o que falta, pronta para a tela.</exception>
    public static GarmentLibrary Open(string root, FingerprintMemo? memo = null)
    {
        if (!Directory.Exists(root)) throw new InvalidDataException(L("Essa pasta não existe mais. Escolha outra.", "That folder no longer exists. Choose another."));
        if (!File.Exists(Path.Combine(root, "corpos", "CBBEBody", "meta.json")))
            throw new InvalidDataException(L("Falta o corpo de referência (corpos\\CBBEBody). Escolha a pasta que tem uma subpasta por roupa e a subpasta “corpos”.", "The reference body (corpos\\CBBEBody) is missing. Choose the folder with one subfolder per outfit and the “corpos” subfolder."));

        var skipped = Codes(Path.Combine(root, "fora.json"));
        var replacing = Codes(Path.Combine(root, "slot33.json"));
        var names = Names(root);
        var garments = new List<GarmentEntry>();
        foreach (string folder in Directory.GetDirectories(root))
        {
            string code = Path.GetFileName(folder);
            if (code == "corpos" || skipped.Contains(code) || !File.Exists(Path.Combine(folder, "meta.json"))) continue;
            string Cell(string column) => names.TryGetValue(code, out var row) && row.TryGetValue(column, out var value) ? value : "";
            string name = Cell("nome");
            garments.Add(new(code, folder, name.Length > 0 ? name : code, Cell("editor_id"), Cell("mod_pasta"), Cell("plugin"), Cell("autor"), replacing.Contains(code), Cell("id_local")));
        }
        if (garments.Count == 0) throw new InvalidDataException(L("Não achei nenhuma roupa nessa pasta.", "I found no outfits in that folder."));
        return new(root, [.. garments.OrderBy(g => g.Plugin, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Code, StringComparer.Ordinal)], memo);
    }

    public string? Recall(GarmentEntry garment) => _memo?.Find(Fingerprint(garment.Folder))?.Fingerprint;

    public LoadedGarment Load(GarmentEntry garment, Anatomy.Bodies.SkinDetector skin)
    {
        var asset = GeometryPackage.Asset(garment.Folder, skin);
        string fingerprint = GarmentFingerprint.Of(asset);
        _memo?.Store(Fingerprint(garment.Folder), fingerprint);
        return new(asset, fingerprint);
    }

    /// <summary>Muda quando muda qualquer arquivo que o motor lê. As texturas de cor ficam de fora: só a tela usa.</summary>
    public static string Fingerprint(string folder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string file in Directory.GetFiles(folder).Where(file => !file.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(file) + "\0"));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(file)));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static HashSet<string> Codes(string file) =>
        File.Exists(file) ? [.. JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(file)) ?? []] : [];

    /// chaves.csv fica no pacote ou na pasta acima dele.
    private static Dictionary<string, Dictionary<string, string>> Names(string root)
    {
        string? file = new[] { root, Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)) }
            .Where(folder => folder is not null).Select(folder => Path.Combine(folder!, "chaves.csv")).FirstOrDefault(File.Exists);
        if (file is null) return [];
        var rows = Csv(File.ReadAllText(file)).ToArray();
        var found = new Dictionary<string, Dictionary<string, string>>();
        foreach (var row in rows.Skip(1).Where(row => row.Count >= rows[0].Count))
            found.TryAdd(row[0], Enumerable.Range(0, rows[0].Count).ToDictionary(i => rows[0][i], i => row[i]));
        return found;
    }

    /// CSV com ponto e vírgula. Nomes de mods têm aspas e ponto e vírgula de verdade.
    internal static IEnumerable<List<string>> Csv(string text)
    {
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        text = text.TrimStart('﻿');
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ';') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n')
            {
                row.Add(cell.ToString().TrimEnd('\r')); cell.Clear();
                yield return row;
                row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); yield return row; }
    }
}

/// <summary>O que o programa aprende com um pacote para continuar valendo quando as roupas vierem direto dos mods.</summary>
public static class PackageLegacy
{
    /// <summary>Lê de novo as roupas decididas com a impressão antiga, para a decisão continuar valendo na roupa lida do mod.</summary>
    /// <param name="decisions">Chave da roupa e impressão gravada na decisão.</param>
    /// <returns>Quantas decisões passaram a ser reconhecidas.</returns>
    public static int Translate(string package, IEnumerable<(string Garment, string Fingerprint)> decisions, FingerprintMemo memo, Anatomy.Bodies.SkinDetector skin)
    {
        // As impressões de arquivos não têm prefixo.
        var old = decisions.Where(d => d.Fingerprint.Length > 0 && !d.Fingerprint.Contains(':') && memo.Find(d.Fingerprint) is null).ToDictionary(d => d.Garment, d => d.Fingerprint);
        if (old.Count == 0 || !Directory.Exists(package)) return 0;
        GarmentLibrary library;
        try { library = GarmentLibrary.Open(package, memo); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { return 0; }
        Parallel.ForEach(library.Garments.Where(g => old.ContainsKey(g.Key)), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, garment =>
        {
            // Uma roupa que não abre só continua pedindo conferência.
            try { library.Load(garment, skin); } catch (Exception e) when (e is not OutOfMemoryException) { }
        });
        return old.Values.Count(fingerprint => memo.Find(fingerprint) is not null);
    }

    /// <summary>Guarda os corpos de referência do pacote, que o motor precisa para medir qualquer roupa.</summary>
    /// <param name="destination">Pasta que o <see cref="Analyzer"/> aceita depois.</param>
    public static void KeepBodies(string package, string destination)
    {
        if (HasBodies(destination) || !HasBodies(package)) return;
        string temporary = destination + ".tmp";
        if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
        foreach (string folder in Directory.GetDirectories(Path.Combine(package, "corpos")))
        {
            string target = Path.Combine(temporary, "corpos", Path.GetFileName(folder));
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(folder)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }
        // Só vale inteira: uma cópia pela metade mudaria as medidas.
        if (Directory.Exists(destination)) Directory.Delete(destination, true);
        Directory.Move(temporary, destination);
    }

    public static bool HasBodies(string folder) => File.Exists(Path.Combine(folder, "corpos", "CBBEBody", "meta.json"));
}
