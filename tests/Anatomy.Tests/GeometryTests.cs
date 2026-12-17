using Anatomy.Contracts;
using Anatomy.Geometry;

public sealed class GeometryTests
{
    private static TriangleMesh Soup(int triangles, uint seed)
    {
        var random = new DeterministicRandom(seed);
        var positions = Enumerable.Range(0, triangles * 9).Select(_ => (float)(random.Next() * 10 - 5)).ToArray();
        return new("nuvem", positions, [.. Enumerable.Range(0, triangles * 3)]);
    }

    public void BvhMatchesBruteForce()
    {
        foreach (uint seed in new uint[] { 1, 2, 3 })
        {
            var tree = new Bvh([Soup(400, seed)]);
            var random = new DeterministicRandom(seed + 100);
            Vec3 Point() => new(random.Next() * 12 - 6, random.Next() * 12 - 6, random.Next() * 12 - 6);
            var all = new List<RayHit>();
            for (int i = 0; i < 2000; i++)
            {
                var p = Point();
                // Direções alinhadas aos eixos exercitam a divisão por zero nas caixas.
                var d = (i % 10) switch { 0 => new Vec3(1, 0, 0), 1 => new(0, -1, 0), 2 => new(0, 0, 1), _ => Point().Normalized() };
                var hits = Enumerable.Range(0, tree.TriangleCount).Select(t => tree.Intersect(t, p, d, 20)).Where(h => h is not null).Select(h => h!.Value)
                    .OrderBy(h => h.Distance).ThenBy(h => h.Triangle).ToArray();
                Check.Equal(hits.Length > 0 ? hits[0] : null, tree.Raycast(p, d, 20), "primeiro impacto");
                tree.RaycastAll(p, d, 20, all);
                Check.True(hits.SequenceEqual(all), "todos os impactos");
                double nearest = Enumerable.Range(0, tree.TriangleCount).Min(t => (tree.ClosestPoint(t, p) - p).Length);
                Check.Near(nearest, tree.Nearest(p)!.Value.Distance, 1e-12, "mais próximo");
            }
        }
    }

    public void ClosestPointBeatsDenseSampling()
    {
        var tree = new Bvh([Soup(60, 9)]);
        var mesh = Soup(60, 9);
        var random = new DeterministicRandom(5);
        for (int i = 0; i < 60; i++)
        {
            var p = new Vec3(random.Next() * 12 - 6, random.Next() * 12 - 6, random.Next() * 12 - 6);
            for (int t = 0; t < tree.TriangleCount; t++)
            {
                double found = (tree.ClosestPoint(t, p) - p).Length, best = double.MaxValue;
                int f = tree.FaceOf(t);
                Vec3 a = mesh.Vertex(3 * f), b = mesh.Vertex(3 * f + 1), c = mesh.Vertex(3 * f + 2);
                for (int u = 0; u <= 30; u++)
                    for (int v = 0; v <= 30 - u; v++)
                        best = Math.Min(best, (a + (b - a) * (u / 30.0) + (c - a) * (v / 30.0) - p).Length);
                Check.True(found <= best + 1e-9 && best - found < .6, $"ponto mais próximo: {found} contra {best}");
            }
        }
    }

    public void RayRespectsReachAndDirection()
    {
        var tree = new Bvh([Shapes.Plane(2)]);
        Check.Near(2, tree.Raycast(new(0.1, 0.2, 0), new(0, 0, 1), 2)?.Distance, 0, "no limite");
        Check.True(tree.Raycast(new(0.1, 0.2, 0), new(0, 0, 1), 1.99) is null, "além do alcance");
        Check.True(tree.Raycast(new(0.1, 0.2, 0), new(0, 0, -1), 99) is null, "direção contrária");
        Check.True(tree.Raycast(new(0.1, 0.2, 0), new(1, 0, 0), 99) is null, "paralelo");
        Check.True(tree.Nearest(new(0, 0, 0), 1.9) is null, "distância além do alcance");
    }

    public void DegenerateAndEmptyMeshesAreHarmless()
    {
        var tree = new Bvh([new("linha", [0, 0, 0, 1, 0, 0, 2, 0, 0], [0, 1, 2])]);
        Check.True(tree.IsEmpty && tree.Raycast(new(0, 0, -1), new(0, 0, 1), 9) is null && tree.Nearest(new(0, 0, 0)) is null, "malha degenerada");
        // Todos os centros iguais não podem travar a construção.
        var same = new Bvh([.. Enumerable.Repeat(Shapes.Plane(1), 500)]);
        Check.Near(1, same.Raycast(new(0, .1, 0), new(0, 0, 1), 9)?.Distance, 0, "camadas coincidentes");
    }

    public void InvalidMeshesAreRejected()
    {
        Check.Throws<ArgumentException>(() => _ = new TriangleMesh("x", [0, 0, float.NaN], []), "posição não finita");
        Check.Throws<ArgumentException>(() => _ = new TriangleMesh("x", [0, 0, 0], [0, 0, 1]), "índice fora da malha");
        Check.Throws<ArgumentException>(() => _ = new TriangleMesh("x", [0, 0, 0], [], [0]), "UV incompleta");
        Check.Throws<ArgumentException>(() => _ = new BodyModel("x", Shapes.Plane(0), []), "corpo sem regiões");
    }

    public void SamplingIsUniformAndRepeatable()
    {
        var body = Shapes.Body(Shapes.Plane(0), p => p.X < 0 ? BodyRegion.Hip : BodyRegion.Waist);
        foreach (var samples in new[] { SurfaceSampler.ByTotalArea(body, 8000), SurfaceSampler.ByRegion(body, 8000, 10) })
        {
            Check.Near(100, samples.Sum(s => s.AreaWeight), 1e-6, "área total");
            foreach (var (sx, sy) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) })
                Check.Near(25, samples.Where(s => s.Position.X * sx > 0 && s.Position.Y * sy > 0).Sum(s => s.AreaWeight), .8, "área por quadrante");
        }
        Check.True(SurfaceSampler.ByRegion(body, 500, 10).SequenceEqual(SurfaceSampler.ByRegion(body, 500, 10)), "mesma semente, mesmas amostras");
        Check.True(!SurfaceSampler.ByRegion(body, 500, 10).SequenceEqual(SurfaceSampler.ByRegion(body, 500, 10, 43)), "outra semente");
    }

    public void SmallRegionsGetTheirMinimumWithoutBiasingTotals()
    {
        // A região pequena tem 1% da superfície.
        var body = Shapes.Body(Shapes.Merge("corpo", Shapes.Plane(0, 5), Shapes.Plane(0, .5, 20)), p => p.X > 15 ? BodyRegion.BustSide : BodyRegion.BustFront);
        var samples = SurfaceSampler.ByRegion(body, 1000, 300);
        var small = samples.Where(s => s.Region == BodyRegion.BustSide).ToArray();
        Check.Equal(300, small.Length, "mínimo da região");
        Check.True(small.All(s => s.Position.X > 15), "amostra na região certa");
        Check.Near(1, small.Sum(s => s.AreaWeight), 1e-9, "área da região pequena");
        Check.Near(101, samples.Sum(s => s.AreaWeight), 1e-6, "área total");
    }
}
