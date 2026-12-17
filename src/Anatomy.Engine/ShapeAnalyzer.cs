using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Engine;

internal static class ShapeAnalyzer
{
    private const int MinimumThighPairs = 40;
    private static readonly double[] Cheeks = [-7, -5.5, -4, 4, 5.5, 7], Breasts = [-7.5, -6, -4.5, 4.5, 6, 7.5], Middle = [-.5, 0, .5];

    public static ShapeDescriptors Describe(PreparedBody body, Cloth garment, PointMeasurement[] points, TriangleMesh[] ownSkin)
    {
        var (between, pairs) = FabricBetweenThighs(body, garment, points);
        var marks = body.Body.Landmarks;
        return new()
        {
            KneeWrap = marks is null ? null : Wrap(body, points, IsLeg, marks.Knee),
            MidThighWrap = marks is null ? null : Wrap(body, points, IsLeg, marks.MidThigh),
            GluteFold = marks is null ? null : Coverage(body, points, BodyRegions.IsTorso, marks.GluteFold, normal => normal.Y < -.5),
            MidriffGap = marks is null ? null : MidriffGap(body, points, marks.Midriff),
            FabricBetweenThighs = between,
            ThighPairsMeasured = pairs,
            CrotchClosed = CrotchClosed(body, points),
            Torso = Bands(body, points, BodyRegions.IsTorso),
            Legs = Bands(body, points, IsLeg),
            LegSides = LegSides(body, points),
            BackHem = BackHem(body, points),
            GluteBulge = marks is null ? null : Relief(garment, -1, Cheeks, 71, 75) - Relief(garment, -1, Cheeks, 61, 63),
            GluteCleft = marks is null ? null : Relief(garment, -1, Cheeks, 70, 75) - Relief(garment, -1, Middle, 70, 75),
            BustUndercut = marks is null ? null : Relief(garment, 1, Breasts, 96, 99) - Relief(garment, 1, Breasts, 87, 89),
            BustValley = marks is null ? null : Relief(garment, 1, Breasts, 95, 99) - Relief(garment, 1, Middle, 95, 99),
            CurtainFront = marks is null ? null : Curtain(garment, marks, 1),
            CurtainBack = marks is null ? null : Curtain(garment, marks, -1),
            BustPeak = BustPeak(body, garment, ownSkin),
            CheekCover = marks is null ? null : CheekCover(body, garment, marks),
            OpenBelowFront = marks is null ? 0 : OpenBelow(body, garment, marks, 1),
            OpenBelowBack = marks is null ? 0 : OpenBelow(body, garment, marks, -1),
        };
    }

    /// <summary>
    /// Da face interna de uma coxa vestida em direção à outra: num tubo por perna há tecido no caminho,
    /// num tubo único em volta das duas pernas não há.
    /// </summary>
    private static (double?, int) FabricBetweenThighs(PreparedBody body, Cloth garment, PointMeasurement[] points)
    {
        int pairs = 0, separated = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var sample = body.Samples[i];
            if (points[i].State == CoverState.Bare || !BodyRegions.IsThigh(sample.Region)) continue;
            double toMiddle = -Math.Sign(sample.Position.X);
            if (sample.Normal.X * toMiddle < .6) continue;
            var direction = new Vec3(toMiddle, 0, 0);
            if (body.Tree.Raycast(sample.Position + direction * .05, direction, 30) is not { } otherLeg) continue;
            // Coxas encostadas não deixam espaço para decidir.
            if (otherLeg.Distance < .3) continue;
            pairs++;
            if (points[i].State == CoverState.Embedded
                || garment.First(sample.Position, direction, otherLeg.Distance + .05) is not null) separated++;
        }
        return (pairs < MinimumThighPairs ? null : (double)separated / pairs, pairs);
    }

    private static bool IsLeg(BodyRegion region) =>
        BodyRegions.IsThigh(region) || region is BodyRegion.Knee or BodyRegion.Calf or BodyRegion.Ankle;

    private static double? Wrap(PreparedBody body, PointMeasurement[] points, Func<BodyRegion, bool> include, (double, double) range) =>
        Coverage(body, points, include, range, normal => normal.Y > .5) is { } front
        && Coverage(body, points, include, range, normal => normal.Y < -.5) is { } back ? Math.Min(front, back) : null;

    private static double? Coverage(PreparedBody body, PointMeasurement[] points, Func<BodyRegion, bool> include,
        (double Bottom, double Top) range, Func<Vec3, bool> facing)
    {
        double area = 0, covered = 0;
        int count = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var sample = body.Samples[i];
            if (sample.Position.Z < range.Bottom || sample.Position.Z >= range.Top || !include(sample.Region) || !facing(sample.Normal)) continue;
            count++;
            area += sample.AreaWeight;
            if (points[i].State != CoverState.Bare) covered += sample.AreaWeight;
        }
        return count < body.Options.MinimumBandSamples ? null : covered / area;
    }

    /// Uma faixa conta como à mostra quando menos de um terço dela tem tecido. Alças e cintos não escondem a barriga.
    private static double? MidriffGap(PreparedBody body, PointMeasurement[] points, (double Bottom, double Top) range)
    {
        double longest = 0, current = 0, height = body.Options.BandHeight;
        for (double z = range.Bottom; z < range.Top; z += height)
        {
            if (Coverage(body, points, BodyRegions.IsTorso, (z, Math.Min(z + height, range.Top)), normal => normal.Y > .5) is not { } covered) return null;
            current = covered < 1.0 / 3 ? current + height : 0;
            longest = Math.Max(longest, current);
        }
        return longest;
    }

    private static double? CrotchClosed(PreparedBody body, PointMeasurement[] points)
    {
        double area = 0, closed = 0;
        int count = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var sample = body.Samples[i];
            if (sample.Region is not (BodyRegion.Pelvis or BodyRegion.Glute) || sample.Normal.Z > -.7) continue;
            count++;
            area += sample.AreaWeight;
            // Tecido solto mais abaixo é barra de saia, não fechamento.
            if (points[i].State == CoverState.Embedded || points[i].State == CoverState.Covered && points[i].Clearance < 2)
                closed += sample.AreaWeight;
        }
        return count < body.Options.MinimumBandSamples ? null : closed / area;
    }

    private static List<LegBand> LegSides(PreparedBody body, PointMeasurement[] points)
    {
        var bands = new List<LegBand>();
        foreach (var group in Enumerable.Range(0, points.Length).Where(i => IsLeg(body.Samples[i].Region))
            .GroupBy(i => (Side: body.Samples[i].Position.X < 0 ? -1 : 1, Level: (int)Math.Floor(body.Samples[i].Position.Z / 2))).OrderBy(g => g.Key))
        {
            if (group.Count() < body.Options.MinimumBandSamples) continue;
            double area = 0, covered = 0;
            var outer = new List<double>();
            foreach (int i in group)
            {
                area += body.Samples[i].AreaWeight;
                if (points[i].State == CoverState.Bare) continue;
                covered += body.Samples[i].AreaWeight;
                outer.Add(points[i].Outer);
            }
            outer.Sort();
            bands.Add(new(group.Key.Side, group.Key.Level * 2, group.Key.Level * 2 + 2, covered / area, outer.Count == 0 ? null : outer[outer.Count / 2]));
        }
        return bands;
    }

    /// Profundidade da camada visível, medida de longe na direção dada. Mediana numa pequena janela, para ignorar fivelas e costuras.
    private static double? Relief(Cloth garment, int side, ReadOnlySpan<double> columns, double bottom, double top)
    {
        const double From = 40;
        var depths = new List<double>();
        int rays = 0;
        foreach (double x in columns)
            for (double z = bottom; z <= top; z += 1)
            {
                rays++;
                if (garment.First(new(x, side * From, z), new(0, -side, 0), From) is { } hit) depths.Add(From - hit.Distance);
            }
        if (depths.Count < rays * .6) return null;
        depths.Sort();
        return depths[depths.Count / 2];
    }

    private static List<HeightBand> BackHem(PreparedBody body, PointMeasurement[] points)
    {
        var bands = new List<HeightBand>();
        for (int z = 54; z < 80; z++)
            bands.Add(new(z, z + 1, null, Coverage(body, points, region => IsLeg(region) || BodyRegions.IsTorso(region), (z, z + 1), normal => normal.Y < -.3), null));
        return bands;
    }

    /// <summary>
    /// Desce da virilha ao tornozelo olhando o vão entre as pernas. Numa saia o tecido do meio fica tão à frente quanto o
    /// das coxas. Numa calça ele não existe ou recua para o gancho.
    /// </summary>
    private static double? Curtain(Cloth garment, BodyLandmarks marks, int side)
    {
        const double From = 40, Sag = 2, Beside = 6;
        double? lowest = null;
        int misses = 0;
        for (double z = marks.GluteFold.Bottom - 1; z > 10; z -= .5)
        {
            if (Level(z)) { lowest = z; misses = 0; }
            else if (++misses > 4) break;
        }
        return lowest;

        double? Depth(double x, double z)
        {
            var hit = garment.First(new(x, side * From, z), new(0, -side, 0), From);
            return hit is { } h ? From - h.Distance : null;
        }
        bool Level(double z)
        {
            int found = 0;
            foreach (double x in (ReadOnlySpan<double>)[-.8, 0, .8])
            {
                if (Depth(x, z) is not { } middle) continue;
                double sides = Math.Min(Depth(-Beside, z) ?? middle, Depth(Beside, z) ?? middle);
                if (middle >= sides - Sag) found++;
            }
            return found >= 2;
        }
    }

    /// <summary>
    /// A visão de quem olha do chão. Em cada altura perto da virilha, entra no vão atrás da camada de fora e desce: numa saia
    /// não há nada no caminho, e num short, calça ou calcinha o próprio gancho fecha.
    /// </summary>
    private static double OpenBelow(PreparedBody body, Cloth garment, BodyLandmarks marks, int side)
    {
        const double From = 40, Room = .5, Step = .5;
        var hits = new List<RayHit>();
        double open = 0;
        for (double z = marks.GluteFold.Bottom - 6; z <= marks.GluteFold.Bottom + 9; z += Step)
        {
            int free = 0;
            foreach (double x in (ReadOnlySpan<double>)[-1.6, -.8, 0, .8, 1.6])
            {
                Vec3 origin = new(x, side * From, z), inward = new(0, -side, 0);
                garment.All(origin, inward, From, hits);
                if (hits.Count == 0) continue;
                double outer = hits[0].Distance, next = From;
                foreach (var hit in hits) if (hit.Distance - outer > Room) { next = hit.Distance; break; }
                if (body.Tree.Raycast(origin, inward, From) is { } skin) next = Math.Min(next, skin.Distance);
                if (next - outer < Room) continue;
                double depth = outer + Math.Min((next - outer) / 2, 1);
                if (garment.First(new(x, side * (From - depth), z), new(0, 0, -1), z) is null) free++;
            }
            if (free >= 3) open += Step;
        }
        return open;
    }

    /// Liga, renda e placa cobrem os lados do quadril e somam área de glúteo, mas deixam as nádegas de fora. Short cobre de um lado ao outro.
    private static double? CheekCover(PreparedBody body, Cloth garment, BodyLandmarks marks)
    {
        int rays = 0, covered = 0;
        for (double z = marks.GluteFold.Bottom + 4; z <= marks.GluteFold.Bottom + 10; z += 1)
            foreach (double x in (ReadOnlySpan<double>)[-7, -6, -5, -4, 4, 5, 6, 7])
            {
                Vec3 origin = new(x, -40, z), inward = new(0, 1, 0);
                if (body.Tree.Raycast(origin, inward, 60) is not { } skin) continue;
                rays++;
                if (garment.First(origin, inward, skin.Distance + body.Options.EmbedDepth) is not null) covered++;
            }
        return rays == 0 ? null : (double)covered / rays;
    }

    /// <summary>
    /// Raios da ponta de cada seio para a frente. Vale o lado mais descoberto: um seio de fora já é busto à mostra. Muita roupa
    /// traz o próprio corpo, com outra forma, e aí a ponta é a dele. Sem corpo próprio, a peça aparece sobre o de referência.
    /// </summary>
    private static double? BustPeak(PreparedBody body, Cloth garment, TriangleMesh[] ownSkin)
    {
        var own = ownSkin.Where(mesh => mesh.HasUvs).ToArray();
        var tree = own.Length == 0 ? null : new Bvh(own);
        double? least = null;
        foreach (int side in (ReadOnlySpan<int>)[-1, 1])
        {
            if (body.Peak(side) is not { } peak) return null;
            double? share = tree is not null && peak.Uv is { } uv ? Find(own, uv) switch
            {
                (OwnPoint.Found, var point) => Share(tree, point, garment, OwnSkinDepth),
                // Só se recorta a pele que a roupa esconde.
                (OwnPoint.Cut, _) => 1,
                _ => null,
            } : null;
            share ??= Share(body.Tree, peak.Position, garment, body.Options.EmbedDepth);
            if (share is null) return null;
            least = Math.Min(least ?? 1, share.Value);
        }
        return least;
    }

    /// Na pele da própria roupa o tecido não afunda. Na de referência, afunda um pouco.
    private const double OwnSkinDepth = .4;

    private enum OwnPoint { Missing, Cut, Found }

    /// Procura o ponto na textura da pele. Recortado é quando falta só ele, com pele em volta.
    private static (OwnPoint, Vec3) Find(TriangleMesh[] skin, (double U, double V) uv)
    {
        const double Same = .006, Around = .05;
        double best = double.MaxValue;
        Vec3 point = default;
        int around = 0;
        foreach (var mesh in skin)
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                var (u, w) = mesh.Uv(v);
                double distance = Math.Sqrt((u - uv.U) * (u - uv.U) + (w - uv.V) * (w - uv.V));
                if (!(distance < Around)) continue;
                around++;
                if (distance < best) (best, point) = (distance, mesh.Vertex(v));
            }
        return best < Same ? (OwnPoint.Found, point) : around >= 12 ? (OwnPoint.Cut, default) : (OwnPoint.Missing, default);
    }

    private static double? Share(Bvh skin, Vec3 peak, Cloth garment, double depth)
    {
        int rays = 0, covered = 0;
        for (double x = -1; x <= 1; x += .5)
            for (double z = -1; z <= 1; z += .5)
            {
                if (x * x + z * z > 1.1) continue;
                if (skin.Raycast(new(peak.X + x, peak.Y + 20, peak.Z + z), new(0, -1, 0), 40) is not { } hit) continue;
                rays++;
                if (garment.First(new(peak.X + x, peak.Y + 20 - hit.Distance - depth, peak.Z + z), new(0, 1, 0), 60) is not null) covered++;
            }
        return rays == 0 ? null : (double)covered / rays;
    }

    private static List<HeightBand> Bands(PreparedBody body, PointMeasurement[] points, Func<BodyRegion, bool> include)
    {
        var options = body.Options;
        var indices = Enumerable.Range(0, points.Length).Where(i => include(body.Samples[i].Region)).ToArray();
        return [.. indices.GroupBy(i => (int)Math.Floor(body.Samples[i].Position.Z / options.BandHeight)).OrderBy(group => group.Key)
            .Select(group => new HeightBand(group.Key * options.BandHeight, (group.Key + 1) * options.BandHeight,
                Side(group, normal => normal.Y > .5), Side(group, normal => normal.Y < -.5), Side(group, normal => Math.Abs(normal.Y) <= .5)))];

        double? Side(IEnumerable<int> group, Func<Vec3, bool> facing)
        {
            double area = 0, covered = 0;
            int count = 0;
            foreach (int i in group)
            {
                if (!facing(body.Samples[i].Normal)) continue;
                count++;
                area += body.Samples[i].AreaWeight;
                if (points[i].State != CoverState.Bare) covered += body.Samples[i].AreaWeight;
            }
            return count < options.MinimumBandSamples ? null : covered / area;
        }
    }
}
