using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Engine;

internal static class OpacitySampler
{
    /// <summary>Opacidade de 0 a 1 no ponto atingido, ou nulo quando o material não permite saber.</summary>
    public static double? At(GarmentPart part, Bvh tree, RayHit hit)
    {
        var material = part.Material;
        if (material.UnknownReason is not null) return null;
        if (!material.AlphaTest && !material.AlphaBlend) return 1;
        if (material.AlphaMap is not { } map || Coordinates(part, tree, hit) is not var (u, v)) return null;
        return Value(material, map[Texel(u, map.Width), Texel(v, map.Height)]);
    }

    public static double Value(SurfaceMaterial material, byte texel)
    {
        double alpha = texel * material.Alpha;
        if (material.AlphaTest && alpha < material.AlphaThreshold) return 0;
        return material.AlphaBlend ? Math.Clamp(alpha / 255, 0, 1) : 1;
    }

    public static (double U, double V)? Coordinates(GarmentPart part, Bvh tree, RayHit hit)
    {
        if (!part.Mesh.HasUvs) return null;
        var material = part.Material;
        int face = tree.FaceOf(hit.Triangle);
        var (u0, v0) = part.Mesh.Uv(part.Mesh.Triangles[3 * face]);
        var (u1, v1) = part.Mesh.Uv(part.Mesh.Triangles[3 * face + 1]);
        var (u2, v2) = part.Mesh.Uv(part.Mesh.Triangles[3 * face + 2]);
        double w = 1 - hit.U - hit.V;
        double u = (u0 * w + u1 * hit.U + u2 * hit.V) * material.UvScale.U + material.UvOffset.U;
        double v = (v0 * w + v1 * hit.U + v2 * hit.V) * material.UvScale.V + material.UvOffset.V;
        return double.IsFinite(u) && double.IsFinite(v) ? (u, v) : null;
    }

    public static int Texel(double coordinate, int size) =>
        Math.Min(size - 1, (int)((coordinate - Math.Floor(coordinate)) * size));
}
