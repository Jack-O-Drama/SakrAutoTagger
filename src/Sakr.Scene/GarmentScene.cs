using System.Numerics;
using System.Runtime.InteropServices;
using Anatomy.Contracts;
using Sakr.Project;

namespace Sakr.Scene;

[StructLayout(LayoutKind.Sequential)]
public readonly record struct SceneVertex(Vector3 Position, Vector3 Normal, Vector2 Uv);

public enum Surface
{
    Opaque,
    /// <summary>Recorte: cada ponto aparece inteiro ou não aparece.</summary>
    Cutout,
    /// <summary>Transparência de verdade, desenhada depois do resto.</summary>
    Blended,
}

public sealed record ScenePart
{
    public required string Name { get; init; }
    public required SceneVertex[] Vertices { get; init; }
    public required uint[] Indices { get; init; }
    public required Surface Surface { get; init; }
    public required bool IsSkin { get; init; }
    /// <summary>Cor usada sem textura.</summary>
    public required Vector3 Color { get; init; }
    public float Opacity { get; init; } = 1;
    public float CutoutLimit { get; init; }
    /// <summary>Deslocamento em XY e escala em ZW.</summary>
    public Vector4 UvTransform { get; init; } = new(0, 0, 1, 1);
    public AlphaMap? Alpha { get; init; }
    public string? ColorFile { get; init; }
    /// <summary>A textura já lida, quando a roupa vem direto do mod.</summary>
    public PixelImage? ColorImage { get; init; }
}

/// <summary>Uma roupa com o corpo certo, pronta para qualquer desenhista. Não conhece Direct3D.</summary>
public sealed record GarmentScene
{
    public required IReadOnlyList<ScenePart> Body { get; init; }
    public required IReadOnlyList<ScenePart> Garment { get; init; }
    /// <summary>Quanto afastar a pele do observador, para ela não furar o tecido.</summary>
    public required float SkinRecess { get; init; }
    /// <summary>A roupa já traz o corpo, ou o substitui no jogo. O de referência só atrapalharia.</summary>
    public required bool HasOwnBody { get; init; }
    public required (Vector3 Minimum, Vector3 Maximum) GarmentBounds { get; init; }
    public required (Vector3 Minimum, Vector3 Maximum) FullBounds { get; init; }

    public int TriangleCount => Body.Concat(Garment).Sum(part => part.Indices.Length / 3);

    /// <summary>Partes na ordem de desenho: as transparentes por último.</summary>
    public IEnumerable<ScenePart> Visible(bool showBody) =>
        (showBody && !HasOwnBody ? Body : []).Concat(Garment.Where(part => showBody || !part.IsSkin)).OrderBy(part => part.Surface == Surface.Blended);

    private static readonly Vector3 Skin = new(.86f, .80f, .75f);
    private static readonly Vector3[] Fabric =
        [new(.33f, .47f, .60f), new(.66f, .42f, .36f), new(.42f, .56f, .42f), new(.70f, .60f, .36f), new(.52f, .42f, .60f), new(.34f, .55f, .56f), new(.62f, .46f, .54f), new(.50f, .50f, .46f)];

    public static GarmentScene Build(GarmentEntry entry, GarmentAsset asset, GarmentAnalysis analysis, Analyzer bodies)
    {
        int index = Enumerable.Range(0, bodies.Bodies.Count).First(i => bodies.Bodies[i].Id == analysis.Body);
        var body = Part(new(bodies.Bodies[index].Mesh, SurfaceMaterial.Opaque, PartRole.Skin), bodies.BodyDisplay[index] with { IsSkin = true }, 0);
        int colors = 0;
        var garment = asset.Model.Parts.Zip(asset.Display, (part, display) => Part(part, display, display.IsSkin ? 0 : colors++)).ToArray();
        bool ownBody = entry.ReplacesBody || garment.Any(part => part.IsSkin && Bounds([part]) is var (low, high) && high.Z - low.Z > 90);
        var fabric = garment.Where(part => !part.IsSkin).ToArray();
        var bounds = Bounds(fabric.Length > 0 ? fabric : garment.Length > 0 ? garment : [body]);
        var whole = Bounds([body]);
        return new()
        {
            Body = [body], Garment = garment, HasOwnBody = ownBody, SkinRecess = ownBody ? .6f : (float)analysis.Recess, GarmentBounds = bounds,
            FullBounds = (Vector3.Min(bounds.Minimum, whole.Minimum), Vector3.Max(bounds.Maximum, whole.Maximum)),
        };
    }

    private static ScenePart Part(GarmentPart part, PartDisplay display, int color)
    {
        var (mesh, material) = (part.Mesh, part.Material);
        var vertices = new SceneVertex[mesh.VertexCount];
        for (int i = 0; i < vertices.Length; i++)
            vertices[i] = new(new(mesh.Positions[3 * i], mesh.Positions[3 * i + 1], mesh.Positions[3 * i + 2]),
                new(display.Normals[3 * i], display.Normals[3 * i + 1], display.Normals[3 * i + 2]), mesh.HasUvs ? new(mesh.Uvs[2 * i], mesh.Uvs[2 * i + 1]) : default);
        return new()
        {
            Name = mesh.Name, Vertices = vertices, Indices = [.. mesh.Triangles.Select(i => (uint)i)], IsSkin = display.IsSkin,
            Surface = display.IsSkin ? Surface.Opaque : material.AlphaBlend ? Surface.Blended : material.AlphaTest ? Surface.Cutout : Surface.Opaque,
            Color = display.IsSkin ? Skin : Fabric[color % Fabric.Length], Opacity = (float)material.Alpha, CutoutLimit = material.AlphaThreshold / 255f,
            UvTransform = new((float)material.UvOffset.U, (float)material.UvOffset.V, (float)material.UvScale.U, (float)material.UvScale.V),
            Alpha = display.IsSkin ? null : material.AlphaMap, ColorFile = display.IsSkin ? null : display.ColorFile,
            ColorImage = !display.IsSkin && display.ReadColor?.Invoke() is { } image ? new(image.Width, image.Height, 4, image.Bgra) : null,
        };
    }

    private static (Vector3 Minimum, Vector3 Maximum) Bounds(IEnumerable<ScenePart> parts)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (var part in parts) foreach (var vertex in part.Vertices) (low, high) = (Vector3.Min(low, vertex.Position), Vector3.Max(high, vertex.Position));
        return low.X > high.X ? (Vector3.Zero, Vector3.Zero) : (low, high);
    }
}
