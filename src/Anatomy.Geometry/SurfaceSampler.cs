using Anatomy.Contracts;

namespace Anatomy.Geometry;

/// <summary>Gerador da Phase3. Mantido igual para que as amostras sejam reproduzíveis entre as duas versões.</summary>
public sealed class DeterministicRandom(uint seed)
{
    private uint _state = seed;
    public double Next() => (_state = unchecked(_state * 1664525u + 1013904223u)) / 4294967296.0;
}

public static class SurfaceSampler
{
    private const double MinimumArea = 1e-9;

    /// <summary>Amostragem da Phase3: estratificada pela área total, sem garantia por região.</summary>
    public static SurfaceSample[] ByTotalArea(BodyModel body, int count, uint seed = 42)
    {
        var faces = Faces(body.Mesh);
        var random = new DeterministicRandom(seed);
        double area = faces.Count == 0 ? throw new ArgumentException("Corpo sem superfície.") : faces[^1].End;
        var samples = new SurfaceSample[count];
        int f = 0;
        for (int i = 0; i < count; i++)
        {
            double target = (i + random.Next()) * area / count;
            while (f < faces.Count - 1 && faces[f].End < target) f++;
            var (w0, w1, w2) = Barycentric(random);
            int corner = w0 >= w1 && w0 >= w2 ? 0 : w1 >= w2 ? 1 : 2;
            samples[i] = Sample(body, faces[f], w0, w1, w2, corner, area / count);
        }
        return samples;
    }

    /// <summary>
    /// Divide as amostras pela área de cada região, com um mínimo por região. Regiões pequenas deixam de depender da sorte.
    /// O peso de área mantém os totais corretos.
    /// </summary>
    public static SurfaceSample[] ByRegion(BodyModel body, int count, int minimumPerRegion, uint seed = 42)
    {
        // O canto de maior peso baricêntrico define a região, e cada canto ocupa um terço do triângulo.
        var cells = new SortedDictionary<BodyRegion, List<(Face Face, int Corner, double End)>>();
        var totals = new Dictionary<BodyRegion, double>();
        foreach (var face in Faces(body.Mesh))
            for (int corner = 0; corner < 3; corner++)
            {
                var region = body.VertexRegions[body.Mesh.Triangles[3 * face.Index + corner]];
                double end = totals[region] = totals.GetValueOrDefault(region) + face.Area / 3;
                if (!cells.TryGetValue(region, out var list)) cells[region] = list = [];
                list.Add((face, corner, end));
            }
        double area = totals.Values.Sum();
        if (area <= 0) throw new ArgumentException("Corpo sem superfície.");
        var random = new DeterministicRandom(seed);
        var samples = new List<SurfaceSample>(count + minimumPerRegion * cells.Count);
        foreach (var (region, list) in cells)
        {
            double regionArea = totals[region];
            int quota = Math.Max(minimumPerRegion, (int)Math.Round(count * regionArea / area));
            int c = 0;
            for (int i = 0; i < quota; i++)
            {
                double target = (i + random.Next()) * regionArea / quota;
                while (c < list.Count - 1 && list[c].End < target) c++;
                var (w0, w1, w2) = Barycentric(random);
                int largest = w0 >= w1 && w0 >= w2 ? 0 : w1 >= w2 ? 1 : 2;
                // Girar os pesos leva o ponto ao terço desejado sem mudar a distribuição.
                int shift = (list[c].Corner - largest + 3) % 3;
                (w0, w1, w2) = shift == 0 ? (w0, w1, w2) : shift == 1 ? (w2, w0, w1) : (w1, w2, w0);
                samples.Add(Sample(body, list[c].Face, w0, w1, w2, list[c].Corner, regionArea / quota));
            }
        }
        return [.. samples];
    }

    private readonly record struct Face(int Index, double Area, double End, Vec3 Normal);

    private static List<Face> Faces(TriangleMesh mesh)
    {
        var faces = new List<Face>(mesh.TriangleCount);
        double end = 0;
        for (int f = 0; f < mesh.TriangleCount; f++)
        {
            var a = mesh.Vertex(mesh.Triangles[3 * f]);
            var n = Vec3.Cross(mesh.Vertex(mesh.Triangles[3 * f + 1]) - a, mesh.Vertex(mesh.Triangles[3 * f + 2]) - a);
            double area = n.Length / 2;
            if (area <= MinimumArea) continue;
            faces.Add(new(f, area, end += area, n.Normalized()));
        }
        return faces;
    }

    private static (double, double, double) Barycentric(DeterministicRandom random)
    {
        double u = Math.Sqrt(random.Next()), v = random.Next();
        return (1 - u, u * (1 - v), u * v);
    }

    private static SurfaceSample Sample(BodyModel body, Face face, double w0, double w1, double w2, int corner, double weight)
    {
        var mesh = body.Mesh;
        int i = mesh.Triangles[3 * face.Index], j = mesh.Triangles[3 * face.Index + 1], k = mesh.Triangles[3 * face.Index + 2];
        var position = mesh.Vertex(i) * w0 + mesh.Vertex(j) * w1 + mesh.Vertex(k) * w2;
        return new(position, face.Normal, body.VertexRegions[corner == 0 ? i : corner == 1 ? j : k], weight);
    }
}
