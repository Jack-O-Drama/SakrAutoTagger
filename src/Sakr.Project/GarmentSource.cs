using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Anatomy.Bodies;
using Anatomy.Contracts;

namespace Sakr.Project;

/// <param name="Fingerprint">O que o motor leu, resumido. Igual para a mesma roupa lida de um pacote ou direto do mod.</param>
public sealed record LoadedGarment(GarmentAsset Asset, string Fingerprint);

/// <summary>De onde vêm as roupas da tela. Só lê. As roupas podem ser lidas por várias threads ao mesmo tempo.</summary>
public interface IGarmentSource
{
    /// <summary>Na ordem da tela.</summary>
    IReadOnlyList<GarmentEntry> Garments { get; }
    /// <summary>A impressão da última leitura, quando nenhum arquivo da roupa mudou desde então. Nulo obriga a ler de novo.</summary>
    string? Recall(GarmentEntry garment);
    /// <exception cref="InvalidDataException">Falta um arquivo, ou ele não pôde ser lido. A mensagem vai para a tela.</exception>
    LoadedGarment Load(GarmentEntry garment, SkinDetector skin);
}

public enum SameGarment { No, SameShape, Yes }

/// <summary>Resume uma roupa em texto: "c2:", tudo o que o motor lê, um ponto e só a forma.</summary>
public static class GarmentFingerprint
{
    /// "c1:" tinha só a primeira parte.
    private const string Prefix = "c2:", Older = "c1:";

    public static bool IsCurrent(string fingerprint) => fingerprint.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>A parte que decide se a medição guardada ainda vale.</summary>
    public static string Exact(string fingerprint) => IsCurrent(fingerprint) ? Older + fingerprint[Prefix.Length..].Split('.')[0] : fingerprint;

    private static string? Shape(string fingerprint) => IsCurrent(fingerprint) && fingerprint.Split('.') is [_, var shape] ? shape : null;

    /// <summary>
    /// A mesma forma com outra transparência é o caso de quem troca as texturas do jogo: um couro com furinhos um pouco
    /// diferentes. Quem compara decide o que fazer com isso.
    /// </summary>
    public static SameGarment Compare(string a, string b) => a == b || Exact(a) == Exact(b) ? SameGarment.Yes
        : Shape(a) is { } shape && shape == Shape(b) ? SameGarment.SameShape : SameGarment.No;

    /// <summary>Muda quando muda qualquer coisa que o motor lê. Cor, nome e origem ficam de fora: duas cores da mesma roupa têm a mesma impressão.</summary>
    public static string Of(GarmentAsset asset)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256), shape = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        bool isShape = true;
        void Bytes(ReadOnlySpan<byte> data)
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
            hash.AppendData(length);
            hash.AppendData(data);
            if (!isShape) return;
            shape.AppendData(length);
            shape.AppendData(data);
        }
        void Text(string? text) => Bytes(Encoding.UTF8.GetBytes(text ?? "\0"));
        void Numbers(params ReadOnlySpan<double> values) => Bytes(MemoryMarshal.AsBytes(values));

        Numbers(asset.HeelHeight ?? double.NegativeInfinity, asset.Model.Parts.Count);
        foreach (var part in asset.Model.Parts)
        {
            var (mesh, material) = (part.Mesh, part.Material);
            isShape = true;
            Text(mesh.Name);
            Bytes(MemoryMarshal.AsBytes<float>(mesh.Positions as float[] ?? [.. mesh.Positions]));
            Bytes(MemoryMarshal.AsBytes<int>(mesh.Triangles as int[] ?? [.. mesh.Triangles]));
            Bytes(MemoryMarshal.AsBytes<float>(mesh.Uvs as float[] ?? [.. mesh.Uvs]));
            Numbers((int)part.Role);
            // O motor não mede a pele, e trocar o mod de pele não muda a roupa.
            if (part.Role == PartRole.Skin) continue;
            isShape = false;
            Text(material.UnknownReason);
            Numbers(material.AlphaTest ? 1 : 0, material.AlphaBlend ? 1 : 0, material.AlphaThreshold, material.Alpha, material.UvOffset.U, material.UvOffset.V,
                material.UvScale.U, material.UvScale.V, material.TwoSided switch { null => -1, true => 1, false => 0 }, material.AlphaMap?.Width ?? 0, material.AlphaMap?.Height ?? 0);
            if (material.AlphaMap is not { } alpha) continue;
            var row = new byte[alpha.Width];
            for (int y = 0; y < alpha.Height; y++)
            {
                for (int x = 0; x < row.Length; x++) row[x] = alpha[x, y];
                hash.AppendData(row);
            }
        }
        return $"{Prefix}{Convert.ToHexStringLower(hash.GetHashAndReset())}.{Convert.ToHexStringLower(shape.GetHashAndReset())[..32]}";
    }
}

/// <summary>
/// Liga o estado dos arquivos à impressão da roupa, para não ler tudo de novo a cada abertura. Também traduz as impressões
/// gravadas nas decisões antigas, que resumiam os arquivos do pacote: sem isso, toda roupa já aprovada pediria nova conferência.
/// </summary>
public sealed class FingerprintMemo(string file)
{
    /// <param name="Files">O que mais foi lido além do que está na chave. Vazio quando a chave já resume tudo.</param>
    public sealed record Entry(string Fingerprint, string[] Files, string FilesState);

    private readonly ConcurrentDictionary<string, Entry> _entries = Read(file);
    private readonly Lock _writing = new();
    private volatile bool _changed;

    /// <summary>Uma impressão de versão anterior não serve: falta parte dela.</summary>
    public Entry? Find(string key) => _entries.TryGetValue(key, out var entry) && GarmentFingerprint.IsCurrent(entry.Fingerprint) ? entry : null;

    public void Store(string key, string fingerprint, string[]? files = null, string filesState = "")
    {
        var entry = new Entry(fingerprint, files ?? [], filesState);
        if (_entries.TryGetValue(key, out var old) && old.Fingerprint == fingerprint && old.FilesState == filesState) return;
        _entries[key] = entry;
        _changed = true;
    }

    /// <param name="decided">Impressão gravada na decisão, de qualquer versão do programa.</param>
    public SameGarment Compare(string decided, string current) =>
        GarmentFingerprint.Compare(decided, current) is not SameGarment.No and var same ? same : Find(decided) is { } known ? GarmentFingerprint.Compare(known.Fingerprint, current) : SameGarment.No;

    public void Save()
    {
        lock (_writing)
        {
            if (!_changed) return;
            _changed = false;
            try { SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(_entries.ToDictionary())); }
            // Sem este arquivo o programa só demora mais na próxima abertura.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _changed = true; }
        }
    }

    private static ConcurrentDictionary<string, Entry> Read(string file)
    {
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllBytes(file)) is { } saved)
                return new(saved.Where(pair => pair.Value is { Fingerprint: not null, Files: not null, FilesState: not null }));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return new();
    }
}

internal static class SafeFile
{
    /// <summary>Grava ao lado e troca no fim, para uma queda no meio não estragar o que já existia.</summary>
    public static void Write(string file, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temporary = file + ".tmp";
        File.WriteAllBytes(temporary, data);
        File.Move(temporary, file, true);
    }
}

/// <summary>Reconhece o corpo que vem dentro da roupa. A mesma regra vale para qualquer origem.</summary>
public static partial class SkinRules
{
    /// <summary>O que o motor deixa de medir como tecido.</summary>
    /// <param name="material">Caminho do material. É a outra evidência: o pé na posição do salto não coincide com o corpo plano.</param>
    public static bool IsBody(TriangleMesh mesh, string? material, SkinDetector skin) =>
        skin.Agreement(mesh) > .5 || material is not null && BodyMaterial().IsMatch(material);

    /// <summary>O que a tela pinta como pele.</summary>
    public static bool LooksLikeSkin(PartRole role, string? material, string? texture) => role == PartRole.Skin || SkinPath().IsMatch($"{material} {texture}");

    /// <summary>As normais do arquivo ou, quando ele não traz nenhuma que preste, as das faces.</summary>
    public static float[] Normals(float[] normals, TriangleMesh mesh)
    {
        // NIF sem normais traz lixo ou NaN no lugar delas.
        if (mesh.VertexCount == 0 || Math.Abs(normals[0]) <= 2) return normals;
        var sum = new Vec3[mesh.VertexCount];
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            int a = mesh.Triangles[3 * t], b = mesh.Triangles[3 * t + 1], c = mesh.Triangles[3 * t + 2];
            var normal = Vec3.Cross(mesh.Vertex(b) - mesh.Vertex(a), mesh.Vertex(c) - mesh.Vertex(a));
            sum[a] += normal; sum[b] += normal; sum[c] += normal;
        }
        return [.. sum.SelectMany(n => { var u = n.Length > 0 ? n.Normalized() : new(0, 0, 1); return new[] { (float)u.X, (float)u.Y, (float)u.Z }; })];
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"actors.*(female|skin)|basehuman|femalebody", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex BodyMaterial();

    /// "SkinTight" é tecido, não pele.
    [System.Text.RegularExpressions.GeneratedRegex("basehuman|skin(?!tight)|femalebody|femalehands", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex SkinPath();
}
