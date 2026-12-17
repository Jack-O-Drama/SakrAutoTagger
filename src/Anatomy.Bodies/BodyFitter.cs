using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Bodies;

/// <summary>
/// Cada roupa foi modelada sobre uma forma de corpo. Medida no corpo errado, a pele atravessa o tecido.
/// Escolhe, entre os corpos disponíveis, o que menos atravessa.
/// </summary>
public sealed class BodyFitter(IReadOnlyList<BodyModel> bodies)
{
    private readonly Bvh[] _trees = [.. bodies.Select(body => new Bvh([body.Mesh]))];

    public sealed record Fit(int Index, double Inside);

    /// <summary>O primeiro corpo é o preferido: só perde para outro que atravesse pelo menos um ponto percentual a menos.</summary>
    public Fit Best(GarmentModel garment)
    {
        var meshes = garment.Parts.Where(part => part.Role != PartRole.Skin).Select(part => part.Mesh).ToArray();
        int total = meshes.Sum(mesh => mesh.VertexCount), step = Math.Max(1, total / 4000);
        var inside = new double[_trees.Length];
        // No agendador de quem chamou: o programa usa um de prioridade baixa.
        Parallel.For(0, _trees.Length, new ParallelOptions { TaskScheduler = TaskScheduler.Current }, b =>
        {
            int near = 0, buried = 0;
            foreach (var mesh in meshes)
                for (int i = 0; i < mesh.VertexCount; i += step)
                {
                    var point = mesh.Vertex(i);
                    if (_trees[b].Nearest(point, 3) is not { } hit) continue;
                    near++;
                    if (Vec3.Dot(point - hit.Point, _trees[b].NormalOf(hit.Triangle)) < -.05) buried++;
                }
            inside[b] = near == 0 ? 0 : (double)buried / near;
        });
        int best = 0;
        for (int b = 1; b < inside.Length; b++) if (inside[b] < inside[best] - .01) best = b;
        return new(best, inside[best]);
    }

    /// Com menos pele que isto, é um pedaço que não mostra a forma do corpo.
    private const int EnoughSkin = 200;

    /// <summary>
    /// O corpo que veste melhor, para mostrar. <see cref="Best"/> só evita que a pele atravesse, então tende ao mais magro, e uma
    /// meia parece solta na perna. Aqui a folga também conta. Quando a roupa traz o próprio corpo, vale o mais parecido com ele.
    /// As medidas continuam em <see cref="Best"/>, porque os limites do classificador foram ajustados nele.
    /// </summary>
    public int Closest(GarmentModel garment)
    {
        bool hasBody = garment.Parts.Where(part => part.Role == PartRole.Skin).Sum(part => part.Mesh.VertexCount) >= EnoughSkin;
        var meshes = garment.Parts.Where(part => part.Role == PartRole.Skin == hasBody).Select(part => part.Mesh).ToArray();
        int step = Math.Max(1, meshes.Sum(mesh => mesh.VertexCount) / (hasBody ? 1500 : 4000));
        var points = meshes.SelectMany(mesh => Enumerable.Range(0, mesh.VertexCount).Where(i => i % step == 0).Select(mesh.Vertex)).ToArray();
        var misfit = new double[_trees.Length];
        Parallel.For(0, _trees.Length, new ParallelOptions { TaskScheduler = TaskScheduler.Current }, b =>
        {
            if (hasBody) { misfit[b] = Median([.. points.Select(point => _trees[b].Nearest(point, 6)?.Distance ?? 6)]); return; }
            int near = 0, buried = 0;
            var gaps = new List<double>();
            foreach (var point in points)
            {
                if (_trees[b].Nearest(point, 3) is not { } hit) continue;
                near++;
                if (Vec3.Dot(point - hit.Point, _trees[b].NormalOf(hit.Triangle)) < -.05) buried++;
                else if (hit.Distance < 2) gaps.Add(hit.Distance);
            }
            misfit[b] = near == 0 ? 0 : (double)buried / near + Median(gaps) / 2;
        });
        int best = 0;
        for (int b = 1; b < misfit.Length; b++) if (misfit[b] < misfit[best] - .01) best = b;
        return best;
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }
}
