using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Anatomy.Bodies;
using Anatomy.Contracts;

namespace Sakr.Project;

/// <summary>
/// Roupas resumidas ao que o motor lê, para estudar as regras longe do jogo: forma, material e transparência, sem texturas de
/// cor. A forma e a transparência que se repetem entre roupas entram uma vez só. A impressão digital confere a volta.
/// </summary>
public sealed class GarmentBundle : IGarmentSource, IDisposable
{
    private sealed record Saved(string Plugin, string Id, string Name, string EditorId, bool ReplacesBody, double? Heel, string Fingerprint, Part[] Parts);
    private sealed record Part(string Name, string Mesh, PartRole Role, string? Unknown, bool Test, bool Blend, int Threshold, double Alpha, double[] Uv, bool? TwoSided, string? Map);

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = false };
    private readonly ZipArchive[] _archives;
    private readonly Dictionary<string, ZipArchiveEntry> _blobs = [];
    private readonly Dictionary<string, Saved> _saved = [];
    private readonly Lock _reading = new();

    public IReadOnlyList<GarmentEntry> Garments { get; }

    public GarmentBundle(string folder)
    {
        _archives = [.. Directory.GetFiles(folder, "*.zip").Order(StringComparer.Ordinal).Select(ZipFile.OpenRead)];
        foreach (var archive in _archives)
            foreach (var entry in archive.Entries)
                if (entry.Name != "roupas.json") _blobs.TryAdd(entry.Name, entry);
                else
                {
                    using var stream = entry.Open();
                    foreach (var saved in JsonSerializer.Deserialize<Saved[]>(stream, Json)!) _saved[$"{saved.Plugin}|{saved.Id}"] = saved;
                }
        Garments = [.. _saved.Select(pair => new GarmentEntry(pair.Key, "", pair.Value.Name, pair.Value.EditorId, "", pair.Value.Plugin, "", pair.Value.ReplacesBody, pair.Value.Id))];
    }

    public string? Recall(GarmentEntry garment) => _saved[garment.Code].Fingerprint;

    public LoadedGarment Load(GarmentEntry garment, SkinDetector skin)
    {
        var saved = _saved[garment.Code];
        var parts = saved.Parts.Select(part =>
        {
            var material = part.Unknown is { } reason ? SurfaceMaterial.Unknown(reason) : new SurfaceMaterial
            {
                AlphaTest = part.Test, AlphaBlend = part.Blend, AlphaThreshold = part.Threshold, Alpha = part.Alpha, TwoSided = part.TwoSided,
                UvOffset = (part.Uv[0], part.Uv[1]), UvScale = (part.Uv[2], part.Uv[3]), AlphaMap = part.Map is { } map ? Map(Blob(map)) : null,
            };
            return new GarmentPart(Mesh(part.Name, Blob(part.Mesh)), material, part.Role);
        }).ToArray();
        var asset = new GarmentAsset(new(garment.Code, parts), [.. parts.Select(part => new PartDisplay([], null, part.Role == PartRole.Skin))], saved.Heel);
        return new(asset, GarmentFingerprint.Of(asset));
    }

    /// <param name="limit">Tamanho em que um arquivo termina e outro começa.</param>
    /// <returns>As roupas que não abriram, com o motivo.</returns>
    public static IReadOnlyList<(GarmentEntry Garment, string Reason)> Write(string folder, IGarmentSource source, IEnumerable<GarmentEntry> garments, SkinDetector skin, long limit = 300L << 20)
    {
        Directory.CreateDirectory(folder);
        var failures = new List<(GarmentEntry, string)>();
        var known = new HashSet<string>();
        var queue = new Queue<GarmentEntry>(garments);
        for (int volume = 1; queue.Count > 0; volume++)
        {
            using var file = new FileStream(Path.Combine(folder, $"roupas-{volume}.zip"), FileMode.CreateNew);
            using var archive = new ZipArchive(file, ZipArchiveMode.Create);
            var written = new List<Saved>();
            string Store(byte[] data)
            {
                string name = Convert.ToHexStringLower(SHA256.HashData(data))[..32];
                if (!known.Add(name)) return name;
                using var stream = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
                stream.Write(data);
                return name;
            }
            while (queue.Count > 0 && file.Length < limit)
            {
                var garment = queue.Dequeue();
                LoadedGarment loaded;
                try { loaded = source.Load(garment, skin); }
                catch (Exception e) when (e is not OutOfMemoryException) { failures.Add((garment, e.Message)); continue; }
                written.Add(new(garment.Plugin, garment.LocalId, garment.Name, garment.EditorId, garment.ReplacesBody, loaded.Asset.HeelHeight, loaded.Fingerprint, [.. loaded.Asset.Model.Parts.Select(part =>
                {
                    var m = part.Material;
                    return new Part(part.Mesh.Name, Store(Bytes(part.Mesh)), part.Role, m.UnknownReason, m.AlphaTest, m.AlphaBlend, m.AlphaThreshold, m.Alpha,
                        [m.UvOffset.U, m.UvOffset.V, m.UvScale.U, m.UvScale.V], m.TwoSided, m.AlphaMap is { } map ? Store(Bytes(map)) : null);
                })]));
            }
            using var index = archive.CreateEntry("roupas.json", CompressionLevel.Optimal).Open();
            JsonSerializer.Serialize(index, written, Json);
        }
        return failures;
    }

    private byte[] Blob(string name)
    {
        // Um zip aberto não pode ser lido por duas threads ao mesmo tempo.
        lock (_reading)
        {
            using var stream = _blobs[name].Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }
    }

    private static byte[] Bytes(TriangleMesh mesh) =>
        [.. MemoryMarshal.AsBytes<int>([mesh.VertexCount, mesh.TriangleCount]), .. MemoryMarshal.AsBytes<float>(mesh.Positions.ToArray()), .. MemoryMarshal.AsBytes<int>(mesh.Triangles.ToArray()), .. MemoryMarshal.AsBytes<float>(mesh.Uvs.ToArray())];

    private static TriangleMesh Mesh(string name, byte[] data)
    {
        var head = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, 8));
        int positions = head[0] * 12, triangles = head[1] * 12;
        return new(name, MemoryMarshal.Cast<byte, float>(data.AsSpan(8, positions)).ToArray(), MemoryMarshal.Cast<byte, int>(data.AsSpan(8 + positions, triangles)).ToArray(),
            MemoryMarshal.Cast<byte, float>(data.AsSpan(8 + positions + triangles)).ToArray());
    }

    private static byte[] Bytes(AlphaMap map)
    {
        var data = new byte[8 + map.Width * map.Height];
        MemoryMarshal.AsBytes<int>([map.Width, map.Height]).CopyTo(data);
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++) data[8 + y * map.Width + x] = map[x, y];
        return data;
    }

    private static AlphaMap Map(byte[] data)
    {
        var head = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, 8));
        return new(head[0], head[1], data[8..]);
    }

    public void Dispose() { foreach (var archive in _archives) archive.Dispose(); }
}
