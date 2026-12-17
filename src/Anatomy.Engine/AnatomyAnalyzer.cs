using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Engine;

public sealed record AnalysisOptions
{
    /// <summary>Até onde procurar roupa para fora da pele, em unidades do jogo.</summary>
    public double Reach { get; init; } = 12;
    /// <summary>Quanto a roupa pode estar dentro da pele e ainda contar como roupa naquele ponto.</summary>
    public double EmbedDepth { get; init; } = 1;
    public int Samples { get; init; } = 20000;
    public int MinimumPerRegion { get; init; } = 400;
    public uint Seed { get; init; } = 42;
    /// <summary>Altura das faixas do perfil de forma.</summary>
    public double BandHeight { get; init; } = 2;
    /// <summary>Faixa ou lado com menos amostras que isso fica sem valor.</summary>
    public int MinimumBandSamples { get; init; } = 12;

    public static AnalysisOptions Batch { get; } = new() { Samples = 5000, MinimumPerRegion = 200 };
}

/// <param name="Uv">O mesmo lugar na textura da pele, igual em todo corpo da mesma família, seja qual for a forma dele.</param>
internal sealed record BodyPoint(Vec3 Position, (double U, double V)? Uv);

/// <summary>Corpo preparado uma vez e reutilizado por todas as roupas. Seguro para uso em paralelo.</summary>
public sealed class PreparedBody
{
    public BodyModel Body { get; }
    public AnalysisOptions Options { get; }
    public IReadOnlyList<SurfaceSample> Samples { get; }
    internal Bvh Tree { get; }
    internal bool[] VisibleFromFront { get; }
    internal bool[] VisibleFromBack { get; }

    public PreparedBody(BodyModel body, AnalysisOptions? options = null)
    {
        Body = body;
        Options = options ?? new();
        var samples = SurfaceSampler.ByRegion(body, Options.Samples, Options.MinimumPerRegion, Options.Seed);
        Samples = samples;
        Tree = new([body.Mesh]);
        double[] detail = Detail(body.Mesh);
        (_left, _right) = (FindPeak(body, detail, -1), FindPeak(body, detail, 1));
        VisibleFromFront = Visible(samples, AnatomyAnalyzer.Front);
        VisibleFromBack = Visible(samples, -AnatomyAnalyzer.Front);
    }

    /// A ponta do seio de um lado, ou nulo num corpo sem busto marcado.
    internal BodyPoint? Peak(int side) => side < 0 ? _left : _right;
    private readonly BodyPoint? _left, _right;

    /// Todo corpo modelado tem ali os menores triângulos do busto. O ponto mais à frente não serve: fica mais para o meio.
    private static BodyPoint? FindPeak(BodyModel body, double[] detail, int side)
    {
        var dense = Enumerable.Range(0, body.Mesh.VertexCount)
            .Where(v => body.VertexRegions[v] is BodyRegion.BustFront or BodyRegion.BustCenter && Math.Sign(body.Mesh.Vertex(v).X) == side)
            .OrderBy(v => detail[v]).Take(12).ToArray();
        if (dense.Length < 12) return null;
        double Mean(Func<int, double> value) => dense.Average(value);
        return new(new(Mean(v => body.Mesh.Vertex(v).X), Mean(v => body.Mesh.Vertex(v).Y), Mean(v => body.Mesh.Vertex(v).Z)),
            body.Mesh.HasUvs ? (Mean(v => body.Mesh.Uv(v).U), Mean(v => body.Mesh.Uv(v).V)) : null);
    }

    /// Área média dos triângulos em volta de cada vértice.
    private static double[] Detail(TriangleMesh mesh)
    {
        var (area, count) = (new double[mesh.VertexCount], new int[mesh.VertexCount]);
        for (int t = 0; t < mesh.TriangleCount; t++)
        {
            int[] corners = [mesh.Triangles[3 * t], mesh.Triangles[3 * t + 1], mesh.Triangles[3 * t + 2]];
            var origin = mesh.Vertex(corners[0]);
            double size = Vec3.Cross(mesh.Vertex(corners[1]) - origin, mesh.Vertex(corners[2]) - origin).Length / 2;
            foreach (int corner in corners) { area[corner] += size; count[corner]++; }
        }
        for (int v = 0; v < area.Length; v++) area[v] = count[v] == 0 ? double.MaxValue : area[v] / count[v];
        return area;
    }

    // De frente o suficiente para ser vista e sem outra parte do corpo no caminho.
    private bool[] Visible(SurfaceSample[] samples, Vec3 toViewer)
    {
        var visible = new bool[samples.Length];
        Parallel.For(0, samples.Length, i => visible[i] = Vec3.Dot(samples[i].Normal, toViewer) > .2
            && Tree.Raycast(samples[i].Position + samples[i].Normal * .02, toViewer, 60) is null);
        return visible;
    }
}

/// <summary>Mede uma roupa sobre um corpo. Só descreve: não conhece categorias, keywords nem o jogo.</summary>
public static class AnatomyAnalyzer
{
    public const string Version = "anatomy-0.5";
    internal static readonly Vec3 Front = new(0, 1, 0);

    public sealed record Result(AnatomyReport Report, IReadOnlyList<PointMeasurement> Points);

    public static Result Analyze(PreparedBody body, GarmentModel garment, CancellationToken cancellation = default)
    {
        var parts = garment.Parts.Where(part => part.Role != PartRole.Skin).ToArray();
        var warnings = new List<string>();
        var cloth = new Cloth(parts);
        var tree = cloth.Tree;
        if (tree.IsEmpty) warnings.Add("A roupa não tem superfície mensurável.");
        foreach (var part in parts)
        {
            if (part.Material.UnknownReason is { } reason) warnings.Add($"Opacidade desconhecida em '{part.Mesh.Name}': {reason}");
            if (part.Role == PartRole.Unknown) warnings.Add($"Papel não determinado em '{part.Mesh.Name}'.");
        }

        var samples = body.Samples;
        var points = new PointMeasurement[samples.Count];
        var front = new bool[samples.Count];
        var back = new bool[samples.Count];
        // No agendador de quem chamou: o programa usa um de prioridade baixa.
        Parallel.For(0, points.Length, new ParallelOptions { CancellationToken = cancellation, TaskScheduler = TaskScheduler.Current }, () => new List<RayHit>(), (i, _, hits) =>
        {
            points[i] = Measure(cloth, samples[i], body.Options, hits);
            bool embedded = points[i].State == CoverState.Embedded;
            if (body.VisibleFromFront[i]) front[i] = embedded || cloth.First(samples[i].Position, Front, 60) is not null;
            if (body.VisibleFromBack[i]) back[i] = embedded || cloth.First(samples[i].Position, -Front, 60) is not null;
            return hits;
        }, _ => { });

        var byRegion = Enumerable.Range(0, points.Length).GroupBy(i => samples[i].Region).OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var total = Summarize(samples, points, [.. Enumerable.Range(0, points.Length)]);
        if (total.Covered > 0 && total.Embedded / total.Covered > .05)
            warnings.Add($"{total.Embedded / total.Covered:P0} da pele vestida tem a roupa por dentro. Corpo e roupa podem ser de formas diferentes.");

        double dressed = 0;
        var shares = new double[parts.Length];
        for (int i = 0; i < points.Length; i++)
            if (points[i].Part >= 0) { shares[points[i].Part] += samples[i].AreaWeight; dressed += samples[i].AreaWeight; }

        var report = new AnatomyReport
        {
            EngineVersion = Version,
            GarmentId = garment.Id,
            BodyId = body.Body.Id,
            Total = total,
            Regions = byRegion.ToDictionary(pair => pair.Key, pair => Summarize(samples, points, pair.Value)),
            FrontView = View(byRegion, body.VisibleFromFront, front),
            BackView = View(byRegion, body.VisibleFromBack, back),
            Extent = tree.IsEmpty ? null : (tree.Min.Z, tree.Max.Z),
            Shape = ShapeAnalyzer.Describe(body, cloth, points, [.. garment.Parts.Where(part => part.Role == PartRole.Skin).Select(part => part.Mesh)]),
            Parts = [.. parts.Select((part, i) => new PartShare(part.Mesh.Name, part.Role, dressed > 0 ? shares[i] / dressed : 0))],
            Warnings = warnings,
        };
        return new(report, points);
    }

    private static PointMeasurement Measure(
        Cloth cloth, SurfaceSample sample, AnalysisOptions options, List<RayHit> hits)
    {
        var (parts, tree) = (cloth.Parts, cloth.Tree);
        var (p, n) = (sample.Position, sample.Normal);
        cloth.All(p, n, options.Reach, hits);
        if (hits.Count == 0)
        {
            if (cloth.First(p, -n, options.EmbedDepth) is not { } under)
                return new(CoverState.Bare, double.NaN, double.NaN, double.NaN, 0, 0, 0, -1, false);
            var buried = parts[tree.MeshOf(under.Triangle)];
            double? value = OpacitySampler.At(buried, tree, under);
            return new(CoverState.Embedded, double.NaN, under.Distance, Math.Abs(Vec3.Dot(tree.NormalOf(under.Triangle), n)),
                value ?? 0, value ?? 1, 1, tree.MeshOf(under.Triangle), buried.Role == PartRole.Accessory) { Outer = 0 };
        }

        // Transparência restante de fora para dentro é um produto, então a ordem das camadas não importa.
        double lowClear = 1, highClear = 1;
        int layers = 0;
        bool accessoryOnly = true;
        for (int h = 0; h < hits.Count; h++)
        {
            int mesh = tree.MeshOf(hits[h].Triangle);
            // Aresta compartilhada: o mesmo tecido aparece duas vezes na mesma distância.
            if (h > 0 && mesh == tree.MeshOf(hits[h - 1].Triangle) && hits[h].Distance - hits[h - 1].Distance < 1e-6) continue;
            var part = parts[mesh];
            accessoryOnly &= part.Role == PartRole.Accessory;
            layers++;
            double? opacity = OpacitySampler.At(part, tree, hits[h]);
            // Face de costas para quem olha de fora só é desenhada em material de dois lados.
            bool facesViewer = Vec3.Dot(tree.NormalOf(hits[h].Triangle), n) > 0;
            bool surelyDrawn = facesViewer || part.Material.TwoSided == true;
            bool maybeDrawn = surelyDrawn || part.Material.TwoSided is null;
            if (surelyDrawn) lowClear *= 1 - (opacity ?? 0);
            if (maybeDrawn) highClear *= 1 - (opacity ?? 1);
        }
        var first = hits[0];
        return new(CoverState.Covered, tree.Nearest(p, first.Distance + 1e-9)?.Distance ?? first.Distance, double.NaN,
            Math.Abs(Vec3.Dot(tree.NormalOf(first.Triangle), n)), 1 - lowClear, 1 - highClear, layers, tree.MeshOf(first.Triangle), accessoryOnly) { Outer = Outermost(hits) };
    }

    // A camada que aparece. Tecido a mais de 4 unidades do anterior é outra coisa: bolsa, barra solta, o outro lado da roupa.
    private static double Outermost(List<RayHit> hits)
    {
        double outer = hits[0].Distance;
        foreach (var hit in hits) if (hit.Distance - outer <= 4) outer = hit.Distance; else break;
        return outer;
    }

    private static RegionReport Summarize(IReadOnlyList<SurfaceSample> samples, PointMeasurement[] points, int[] indices)
    {
        double area = 0, covered = 0, embedded = 0, accessory = 0, low = 0, high = 0, alignment = 0;
        var clearance = new List<(double Value, double Weight)>();
        var outer = new List<(double Value, double Weight)>();
        foreach (int i in indices)
        {
            double weight = samples[i].AreaWeight;
            ref readonly var point = ref points[i];
            area += weight;
            low += weight * point.OpacityLow;
            high += weight * point.OpacityHigh;
            if (point.State == CoverState.Bare) continue;
            covered += weight;
            alignment += weight * point.Alignment;
            outer.Add((point.Outer, weight));
            if (point.AccessoryOnly) accessory += weight;
            if (point.State == CoverState.Embedded) embedded += weight;
            else clearance.Add((point.Clearance, weight));
        }
        double fraction = covered / area;
        return new()
        {
            Samples = indices.Length,
            Area = area,
            Covered = fraction,
            Embedded = embedded / area,
            AccessoryOnly = accessory / area,
            OpacityLow = low / area,
            OpacityHigh = high / area,
            CoveredError = Math.Sqrt(fraction * (1 - fraction) / indices.Length),
            Clearance = Quantiles(clearance),
            Alignment = covered > 0 ? alignment / covered : null,
            Outer = Quantiles(outer),
        };
    }

    private static Quantiles? Quantiles(List<(double Value, double Weight)> values)
    {
        if (values.Count == 0) return null;
        values.Sort((a, b) => a.Value.CompareTo(b.Value));
        double total = values.Sum(item => item.Weight);
        double At(double q)
        {
            double sum = 0;
            foreach (var (value, weight) in values)
                if ((sum += weight) >= q * total) return value;
            return values[^1].Value;
        }
        return new(At(.1), At(.5), At(.75), At(.9));
    }

    private static Dictionary<BodyRegion, ViewReport> View(Dictionary<BodyRegion, int[]> regions, bool[] visible, bool[] covered)
    {
        var result = new Dictionary<BodyRegion, ViewReport>();
        foreach (var (region, indices) in regions)
        {
            // Dentro de uma região todas as amostras têm o mesmo peso.
            int seen = indices.Count(i => visible[i]);
            if (seen > 0) result[region] = new(seen, (double)indices.Count(i => visible[i] && covered[i]) / seen);
        }
        return result;
    }
}
