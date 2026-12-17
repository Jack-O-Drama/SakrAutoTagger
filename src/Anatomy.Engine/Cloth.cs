using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Engine;

/// <summary>
/// A roupa como aparece: muitos mods usam uma malha inteira e recortam a peça com transparência na textura.
/// Um recorte não é tecido. Renda, tela e tecido fino continuam sendo, porque há fio por perto.
/// </summary>
internal sealed class Cloth
{
    private const int Cells = 64;
    /// Vizinhança com menos fio que isto é recorte.
    private const double Net = .2;

    private readonly double[]?[] _neighborhood;
    private readonly ThreadLocal<List<RayHit>> _hits = new(() => []);

    public GarmentPart[] Parts { get; }
    public Bvh Tree { get; }

    public Cloth(GarmentPart[] parts)
    {
        Parts = parts;
        Tree = new([.. parts.Select(part => part.Mesh)]);
        _neighborhood = [.. parts.Select(part => Average(part.Material))];
    }

    public GarmentPart PartOf(RayHit hit) => Parts[Tree.MeshOf(hit.Triangle)];

    public RayHit? First(Vec3 origin, Vec3 direction, double reach)
    {
        if (Tree.Raycast(origin, direction, reach) is not { } hit) return null;
        if (Present(hit)) return hit;
        var hits = _hits.Value!;
        All(origin, direction, reach, hits);
        return hits.Count == 0 ? null : hits[0];
    }

    public void All(Vec3 origin, Vec3 direction, double reach, List<RayHit> hits)
    {
        Tree.RaycastAll(origin, direction, reach, hits);
        hits.RemoveAll(hit => !Present(hit));
    }

    private bool Present(RayHit hit)
    {
        int index = Tree.MeshOf(hit.Triangle);
        if (_neighborhood[index] is not { } cells) return true;
        if (OpacitySampler.At(Parts[index], Tree, hit) is not { } opacity || opacity > .04) return true;
        return OpacitySampler.Coordinates(Parts[index], Tree, hit) is not var (u, v)
            || cells[OpacitySampler.Texel(v, Cells) * Cells + OpacitySampler.Texel(u, Cells)] >= Net;
    }

    private static double[]? Average(SurfaceMaterial material)
    {
        if (material.UnknownReason is not null || !material.AlphaTest && !material.AlphaBlend || material.AlphaMap is not { } map) return null;
        var sum = new double[Cells * Cells];
        var count = new int[Cells * Cells];
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                int cell = y * Cells / map.Height * Cells + x * Cells / map.Width;
                sum[cell] += OpacitySampler.Value(material, map[x, y]);
                count[cell]++;
            }
        for (int i = 0; i < sum.Length; i++) if (count[i] > 0) sum[i] /= count[i];
        return sum;
    }
}
