namespace Anatomy.Contracts;

/// <summary>Malha de triângulos já registrada no espaço do corpo. Não guarda origem nem conceitos de jogo.</summary>
public sealed class TriangleMesh
{
    public string Name { get; }
    /// <summary>X, Y, Z por vértice.</summary>
    public IReadOnlyList<float> Positions => _positions;
    /// <summary>U, V por vértice, ou vazio quando a malha não tem UV.</summary>
    public IReadOnlyList<float> Uvs => _uvs;
    public IReadOnlyList<int> Triangles => _triangles;
    public int VertexCount => _positions.Length / 3;
    public int TriangleCount => _triangles.Length / 3;
    public bool HasUvs => _uvs.Length != 0;

    private readonly float[] _positions, _uvs;
    private readonly int[] _triangles;

    public TriangleMesh(string name, float[] positions, int[] triangles, float[]? uvs = null)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(triangles);
        if (positions.Length % 3 != 0) throw new ArgumentException("Posições devem vir em grupos de três.", nameof(positions));
        if (triangles.Length % 3 != 0) throw new ArgumentException("Triângulos devem vir em grupos de três.", nameof(triangles));
        int vertices = positions.Length / 3;
        if (uvs is { Length: > 0 } && uvs.Length != vertices * 2)
            throw new ArgumentException("UV incompatível com a quantidade de vértices.", nameof(uvs));
        foreach (float value in positions)
            if (!float.IsFinite(value)) throw new ArgumentException($"Posição não finita em '{name}'.", nameof(positions));
        foreach (int index in triangles)
            if ((uint)index >= (uint)vertices) throw new ArgumentException($"Índice {index} fora da malha '{name}'.", nameof(triangles));
        Name = name;
        _positions = positions;
        _triangles = triangles;
        _uvs = uvs ?? [];
    }

    public Vec3 Vertex(int index) => new(_positions[3 * index], _positions[3 * index + 1], _positions[3 * index + 2]);
    public (double U, double V) Uv(int index) => (_uvs[2 * index], _uvs[2 * index + 1]);
}

public enum PartRole
{
    /// <summary>Papel não determinado. Conta como tecido, mas fica sinalizado no relatório.</summary>
    Unknown,
    Fabric,
    /// <summary>Zíper, joia, fivela e afins.</summary>
    Accessory,
    /// <summary>Corpo embutido na roupa. Não participa das medidas de cobertura.</summary>
    Skin,
}

public sealed record GarmentPart(TriangleMesh Mesh, SurfaceMaterial Material, PartRole Role = PartRole.Unknown);

public sealed record GarmentModel(string Id, IReadOnlyList<GarmentPart> Parts);

/// <summary>Faixas de altura que dão sentido às medidas de comprimento. Dependem do corpo.</summary>
public sealed record BodyLandmarks((double Bottom, double Top) Knee, (double Bottom, double Top) MidThigh,
    (double Bottom, double Top) GluteFold, (double Bottom, double Top) Midriff);

/// <summary>Corpo de referência com a região de cada vértice.</summary>
public sealed class BodyModel
{
    public string Id { get; }
    public TriangleMesh Mesh { get; }
    public IReadOnlyList<BodyRegion> VertexRegions { get; }
    /// <summary>Nulo quando o corpo não foi marcado. As medidas de comprimento ficam sem valor.</summary>
    public BodyLandmarks? Landmarks { get; }

    public BodyModel(string id, TriangleMesh mesh, IReadOnlyList<BodyRegion> vertexRegions, BodyLandmarks? landmarks = null)
    {
        if (vertexRegions.Count != mesh.VertexCount)
            throw new ArgumentException("Cada vértice do corpo precisa de uma região.", nameof(vertexRegions));
        (Id, Mesh, VertexRegions, Landmarks) = (id, mesh, vertexRegions, landmarks);
    }
}

/// <summary>Regiões da Phase3, com os mesmos limites. Os nomes da Phase3 estão em <see cref="BodyRegions"/>.</summary>
public enum BodyRegion
{
    Unknown,
    Foot, Ankle, Calf, Knee, ThighFront, ThighBack, ThighSide,
    Glute, Hip, Pelvis, Waist, LowerAbdomen, UpperAbdomen,
    LowerBack, UpperBack,
    BustUnder, BustFront, BustCenter, BustSide, Cleavage,
    Armpit, Shoulder, UpperArm, Forearm, Neck,
}

public static class BodyRegions
{
    private static readonly Dictionary<string, BodyRegion> FromPhase3 = new()
    {
        ["pe"] = BodyRegion.Foot, ["tornozelo"] = BodyRegion.Ankle, ["panturrilha"] = BodyRegion.Calf,
        ["joelho"] = BodyRegion.Knee, ["coxa_frente"] = BodyRegion.ThighFront, ["coxa_tras"] = BodyRegion.ThighBack,
        ["coxa_lateral"] = BodyRegion.ThighSide, ["gluteo"] = BodyRegion.Glute, ["quadril"] = BodyRegion.Hip,
        ["pelve"] = BodyRegion.Pelvis, ["cintura"] = BodyRegion.Waist, ["abdomen_inferior"] = BodyRegion.LowerAbdomen,
        ["abdomen_superior"] = BodyRegion.UpperAbdomen, ["costas_baixas"] = BodyRegion.LowerBack,
        ["costas_altas"] = BodyRegion.UpperBack, ["busto_inferior"] = BodyRegion.BustUnder,
        ["busto_frente"] = BodyRegion.BustFront, ["busto_centro"] = BodyRegion.BustCenter,
        ["busto_lado"] = BodyRegion.BustSide, ["colo"] = BodyRegion.Cleavage, ["axila"] = BodyRegion.Armpit,
        ["ombro"] = BodyRegion.Shoulder, ["braco"] = BodyRegion.UpperArm, ["antebraco"] = BodyRegion.Forearm,
        ["pescoco"] = BodyRegion.Neck,
    };

    public static BodyRegion ParsePhase3(string name) =>
        FromPhase3.TryGetValue(name, out var region) ? region : throw new ArgumentException($"Região desconhecida: '{name}'.");

    public static bool IsThigh(BodyRegion region) =>
        region is BodyRegion.ThighFront or BodyRegion.ThighBack or BodyRegion.ThighSide;

    public static bool IsTorso(BodyRegion region) =>
        region is >= BodyRegion.Glute and <= BodyRegion.Cleavage;
}
