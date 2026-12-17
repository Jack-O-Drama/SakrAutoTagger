using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using Anatomy.Bodies;
using Anatomy.Contracts;

namespace Sakr.Project;

/// <summary>O que só a tela usa de uma parte. O motor não recebe nada disto.</summary>
/// <param name="Normals">X, Y, Z por vértice.</param>
/// <param name="ColorFile">Textura de cor, quando o pacote tem uma.</param>
/// <param name="IsSkin">Pele do corpo, e não tecido.</param>
/// <param name="ReadColor">Textura de cor lida direto do mod, só quando a tela precisa dela.</param>
public sealed record PartDisplay(float[] Normals, string? ColorFile, bool IsSkin, Func<PartColor?>? ReadColor = null);

/// <param name="Bgra">Azul, verde, vermelho e alfa, linha a linha.</param>
public sealed record PartColor(int Width, int Height, byte[] Bgra);

/// <summary>Uma peça com o que o motor mede e o que a tela mostra, parte a parte, na mesma ordem.</summary>
/// <param name="HeelHeight">Altura de salto declarada pelo mod, se houver.</param>
public sealed record GarmentAsset(GarmentModel Model, IReadOnlyList<PartDisplay> Display, double? HeelHeight);

/// <summary>Lê o pacote de geometria definido na T3.</summary>
public static class GeometryPackage
{
    public static BodyModel Body(string folder)
    {
        using var meta = Meta(folder);
        var shape = meta.RootElement.GetProperty("shapes")[0];
        string id = meta.RootElement.GetProperty("key").GetString()!;
        var mesh = Mesh(folder, shape);
        // Pacotes da T3 trazem ossos. O conversor da Phase3 traz só os rótulos.
        if (!meta.RootElement.TryGetProperty("regions", out _)) return CbbeRegions.Label(id, mesh, Skin(folder, shape));
        var regions = meta.RootElement.GetProperty("regions").EnumerateArray()
            .Select(value => value.GetString() is "desconhecida" ? BodyRegion.Unknown : BodyRegions.ParsePhase3(value.GetString()!)).ToArray();
        return new(id, mesh, regions, CbbeRegions.Landmarks);
    }

    /// <summary>Todos os corpos do pacote, com o CBBE de referência primeiro.</summary>
    public static BodyModel[] Bodies(string package) => [.. Directory.GetDirectories(Path.Combine(package, "corpos"))
        .OrderByDescending(folder => Path.GetFileName(folder) == "CBBEBody").ThenBy(folder => folder, StringComparer.Ordinal).Select(Body)];

    public static GarmentModel Garment(string folder, SkinDetector? skin = null) => Asset(folder, skin).Model;

    public static GarmentAsset Asset(string folder, SkinDetector? skin = null)
    {
        var display = new List<PartDisplay>();
        using var meta = Meta(folder);
        var parts = meta.RootElement.GetProperty("shapes").EnumerateArray().Select(shape =>
        {
            string? error = Text(shape, "materialError");
            // Material desconhecido vem com as flags nulas.
            bool? test = Flag(shape, "alphaTest"), blend = Flag(shape, "alphaBlend");
            if (error is null && (test is null || blend is null)) error = "flags de transparência desconhecidas";
            bool alpha = test == true || blend == true;
            string file = Path.Combine(folder, $"alpha_{shape.GetProperty("index").GetInt32()}.png");
            if (error is null && alpha && !File.Exists(file)) error = "textura não encontrada";
            var material = error is not null ? SurfaceMaterial.Unknown(error) : new SurfaceMaterial
            {
                AlphaTest = test == true, AlphaBlend = blend == true,
                AlphaThreshold = shape.GetProperty("alphaThreshold") is { ValueKind: JsonValueKind.Number } t ? t.GetInt32() : 0,
                Alpha = shape.GetProperty("materialAlpha").GetDouble(),
                UvOffset = Pair(shape, "uvOffset"), UvScale = Pair(shape, "uvScale"),
                AlphaMap = alpha ? Gray(file) : null,
                TwoSided = Flag(shape, "twoSided"),
            };
            var role = Enum.TryParse<PartRole>(Text(shape, "role"), out var parsed) ? parsed : PartRole.Unknown;
            var mesh = Mesh(folder, shape);
            if (skin is not null && SkinRules.IsBody(mesh, Text(shape, "material"), skin)) role = PartRole.Skin;
            display.Add(Display(folder, shape, mesh, role));
            return new GarmentPart(mesh, material, role);
        }).ToArray();
        return new(new(meta.RootElement.GetProperty("key").GetString()!, parts), display,
            meta.RootElement.TryGetProperty("heelHeight", out var heel) && heel.ValueKind == JsonValueKind.Number ? heel.GetDouble() : null);
    }

    private static PartDisplay Display(string folder, JsonElement shape, TriangleMesh mesh, PartRole role)
    {
        int v = mesh.VertexCount, index = shape.GetProperty("index").GetInt32();
        var bytes = File.ReadAllBytes(Path.Combine(folder, $"shape_{index}.bin"));
        string color = Path.Combine(folder, $"color_{index}.jpg");
        return new(SkinRules.Normals(MemoryMarshal.Cast<byte, float>(bytes.AsSpan(v * 12, v * 12)).ToArray(), mesh), File.Exists(color) ? color : null,
            SkinRules.LooksLikeSkin(role, Text(shape, "material"), Text(shape, "texturePath")));
    }

    private static SkinBinding Skin(string folder, JsonElement shape)
    {
        int v = shape.GetProperty("vertexCount").GetInt32();
        var bytes = File.ReadAllBytes(Path.Combine(folder, $"shape_{shape.GetProperty("index").GetInt32()}.bin"));
        return new([.. shape.GetProperty("bones").EnumerateArray().Select(bone => bone.GetString()!)],
            MemoryMarshal.Cast<byte, ushort>(bytes.AsSpan(v * 32, v * 8)).ToArray(), MemoryMarshal.Cast<byte, float>(bytes.AsSpan(v * 40, v * 16)).ToArray());
    }

    private static JsonDocument Meta(string folder) => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "meta.json")));
    private static bool? Flag(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
    private static string? Text(JsonElement e, string key) => e.TryGetProperty(key, out var v) ? v.GetString() : null;
    private static (double, double) Pair(JsonElement e, string key) => (e.GetProperty(key)[0].GetDouble(), e.GetProperty(key)[1].GetDouble());

    private static TriangleMesh Mesh(string folder, JsonElement shape)
    {
        int v = shape.GetProperty("vertexCount").GetInt32(), t = shape.GetProperty("triangleCount").GetInt32();
        var bytes = File.ReadAllBytes(Path.Combine(folder, $"shape_{shape.GetProperty("index").GetInt32()}.bin"));
        if (bytes.Length != v * 56 + t * 12) throw new InvalidDataException($"Tamanho inesperado em {folder}.");
        var positions = MemoryMarshal.Cast<byte, float>(bytes.AsSpan(0, v * 12)).ToArray();
        var offset = shape.GetProperty("bindOffset");
        for (int i = 0; i < positions.Length; i++) positions[i] = (float)(positions[i] + offset[i % 3].GetDouble());
        return new(shape.GetProperty("name").GetString() ?? "", positions,
            MemoryMarshal.Cast<byte, int>(bytes.AsSpan(v * 56)).ToArray(), MemoryMarshal.Cast<byte, float>(bytes.AsSpan(v * 24, v * 8)).ToArray());
    }

    /// PNG em tons de cinza de 8 bits sem entrelaçamento, o único formato usado pelo pacote.
    private static AlphaMap Gray(string file)
    {
        var data = File.ReadAllBytes(file);
        int width = 0, height = 0;
        using var packed = new MemoryStream();
        for (int i = 8; i < data.Length;)
        {
            int size = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(i));
            var type = data.AsSpan(i + 4, 4);
            var body = data.AsSpan(i + 8, size);
            if (type.SequenceEqual("IHDR"u8))
            {
                (width, height) = (BinaryPrimitives.ReadInt32BigEndian(body), BinaryPrimitives.ReadInt32BigEndian(body[4..]));
                if (body[8] != 8 || body[9] != 0 || body[12] != 0) throw new InvalidDataException($"PNG não suportado: {file}");
            }
            else if (type.SequenceEqual("IDAT"u8)) packed.Write(body);
            i += size + 12;
        }
        packed.Position = 0;
        using var stream = new ZLibStream(packed, CompressionMode.Decompress);
        var pixels = new byte[width * height];
        var above = new byte[width];
        var row = new byte[width + 1];
        for (int y = 0; y < height; y++)
        {
            stream.ReadExactly(row);
            for (int x = 0; x < width; x++)
            {
                int a = x > 0 ? pixels[y * width + x - 1] : 0, b = above[x], c = x > 0 && y > 0 ? pixels[(y - 1) * width + x - 1] : 0;
                int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                int add = row[0] switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, 4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c, _ => throw new InvalidDataException() };
                pixels[y * width + x] = (byte)(row[x + 1] + add);
            }
            pixels.AsSpan(y * width, width).CopyTo(above);
        }
        return new(width, height, pixels);
    }
}
