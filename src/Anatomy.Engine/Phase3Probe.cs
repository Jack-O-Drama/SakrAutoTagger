using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Engine;

/// <summary>
/// Reproduz a medição da Phase3 ponto a ponto, inclusive os defeitos conhecidos. Serve só para provar a paridade
/// do porte e para comparar versões. Não usar em análise: ver <see cref="AnatomyAnalyzer"/>.
/// </summary>
public static class Phase3Probe
{
    /// <param name="Distance">Distância ao tecido mais próximo, mesmo em pele descoberta. É o defeito corrigido no motor novo.</param>
    public readonly record struct Point(
        bool Covered, double? Opacity, double? Distance, bool Clip, bool Uncertain, double Oblique, bool Clean);

    private const double Reach = 12;

    public static Point[] Measure(GarmentModel garment, IReadOnlyList<SurfaceSample> samples)
    {
        var parts = garment.Parts.Where(part => part.Role != PartRole.Skin).ToArray();
        var tree = new Bvh([.. parts.Select(part => part.Mesh)]);
        var fabric = new Bvh([.. parts.Where(part => part.Role != PartRole.Accessory).Select(part => part.Mesh)]);
        var points = new Point[samples.Count];
        Parallel.For(0, points.Length, i => points[i] = Measure(parts, tree, fabric, samples[i]));
        return points;
    }

    private static Point Measure(GarmentPart[] parts, Bvh tree, Bvh fabric, SurfaceSample sample)
    {
        var (p, n) = (sample.Position, sample.Normal);
        var near = tree.Nearest(p, Reach);
        var outward = tree.Raycast(p, n, Reach);
        bool inside = tree.Raycast(p, -n, 1) is not null;
        bool behind = near is { } q && Vec3.Dot(n, q.Point - p) < 0;

        var axis = Vec3.Cross(n, Math.Abs(n.Z) < .9 ? new(0, 0, 1) : new(1, 0, 0)).Normalized();
        var other = Vec3.Cross(axis, n);
        int oblique = 0;
        foreach (var tilt in (ReadOnlySpan<Vec3>)[axis * -.65, axis * .65, other * -.65, other * .65])
            if (tree.Raycast(p, (n + tilt).Normalized(), Reach) is not null) oblique++;

        double? opacity = null;
        bool clean = false;
        if (outward is { } hit)
        {
            var part = parts[tree.MeshOf(hit.Triangle)];
            clean = part.Role != PartRole.Accessory || fabric.Raycast(p, n, Reach) is not null;
            opacity = OpacitySampler.At(part, tree, hit);
            double used = hit.Distance;
            for (int layers = 1; opacity < .999 && layers < 6 && used < 11.998; layers++)
            {
                double start = used + .002;
                if (tree.Raycast(p + n * start, n, Reach - start) is not { } next) break;
                used = start + next.Distance;
                opacity = OpacitySampler.At(parts[tree.MeshOf(next.Triangle)], tree, next) is { } layer
                    ? opacity + layer * (1 - opacity) : null;
            }
        }
        return new(outward is not null, opacity, near?.Distance,
            inside && behind && near!.Value.Distance is < 1 and > .015,
            oblique is > 0 and < 4 || inside || outward is not null && opacity is null,
            oblique / 4.0, clean);
    }
}
