using Anatomy.Contracts;
using Anatomy.Engine;

public sealed class EngineTests
{
    private static readonly AnalysisOptions Small = new() { Samples = 4000, MinimumPerRegion = 200 };
    private static AnatomyReport Measure(BodyModel body, GarmentModel garment) =>
        AnatomyAnalyzer.Analyze(new(body, Small), garment).Report;
    private static AnatomyReport OnSkin(params GarmentPart[] parts) => Measure(Shapes.Skin(), new("roupa", parts));
    private static GarmentPart Part(TriangleMesh mesh, SurfaceMaterial material, PartRole role = PartRole.Fabric) => new(mesh, material, role);

    public void HalfCoveredSkinMeasuresHalf()
    {
        var report = Measure(Shapes.Skin(), Shapes.Garment(new TriangleMesh("meio", [-5, -5, 1, 0, -5, 1, 0, 5, 1, -5, 5, 1], [0, 1, 2, 0, 2, 3])));
        Check.Near(.5, report.Total.Covered, .01, "cobertura");
        Check.Near(0, report.Total.Embedded, 0, "roupa por dentro");
    }

    /// Defeito da Phase3: a distância até a borda da roupa entrava na mediana da pele nua.
    public void ClearanceIgnoresBareSkin()
    {
        var garment = Shapes.Garment(new TriangleMesh("meio", [-5, -5, .5f, 0, -5, .5f, 0, 5, .5f, -5, 5, .5f], [0, 1, 2, 0, 2, 3]));
        var report = Measure(Shapes.Skin(), garment);
        Check.Near(.5, report.Total.Clearance?.P50, 1e-6, "folga mediana");
        Check.Near(.5, report.Total.Clearance?.P90, 1e-6, "folga no percentil 90");
        var body = new PreparedBody(Shapes.Skin(), Small);
        double?[] old = [.. Phase3Probe.Measure(garment, body.Samples).Select(p => p.Distance).Order()];
        Check.True(old[(int)(.9 * old.Length)] > 3, "a medida antiga deveria estar contaminada neste caso");
    }

    public void BareSkinHasNoClearance()
    {
        var report = Measure(Shapes.Skin(), Shapes.Garment(Shapes.Plane(50)));
        Check.Near(0, report.Total.Covered, 0, "cobertura");
        Check.True(report.Total.Clearance is null && report.Total.Alignment is null, "pele nua não tem folga nem alinhamento");
    }

    public void GarmentInsideSkinIsReportedNotLost()
    {
        var report = Measure(Shapes.Skin(), Shapes.Garment(Shapes.Plane(-.4)));
        Check.Near(1, report.Total.Covered, 0, "continua coberto");
        Check.Near(1, report.Total.Embedded, 0, "marcado como por dentro");
        Check.True(report.Total.Clearance is null, "não há folga em roupa por dentro");
        Check.True(report.Warnings.Any(w => w.Contains("por dentro")), "aviso de incompatibilidade");
        Check.Near(0, Measure(Shapes.Skin(), Shapes.Garment(Shapes.Plane(-2))).Total.Covered, 0, "fundo demais não conta");
    }

    public void SheerLayersCombine()
    {
        Check.Near(.5, OnSkin(Part(Shapes.Plane(1), Shapes.Sheer(128))).Total.OpacityLow, .01, "uma camada");
        var two = OnSkin(Part(Shapes.Plane(1), Shapes.Sheer(128)), Part(Shapes.Plane(2), Shapes.Sheer(128)));
        Check.Near(.75, two.Total.OpacityLow, .01, "duas camadas");
        Check.Near(1, two.Total.Covered, 0, "cobertura geométrica não muda com a transparência");
        Check.Near(1, OnSkin(Part(Shapes.Plane(1), Shapes.Sheer(10)), Part(Shapes.Plane(2), SurfaceMaterial.Opaque)).Total.OpacityLow, 1e-9, "opaco por cima");
    }

    /// Muitos mods usam a malha inteira e recortam a peça na textura. O recorte não é tecido.
    public void CutoutsAreNotCloth()
    {
        var map = new AlphaMap(2, 1, [0, 255]);
        var material = new SurfaceMaterial { AlphaTest = true, AlphaThreshold = 128, AlphaMap = map, TwoSided = true };
        var total = OnSkin(Part(Shapes.Plane(1), material)).Total;
        Check.Near(.5, total.Covered, .02, "metade recortada");
        Check.Near(total.Covered, total.OpacityLow, .001, "o que sobra é opaco");
        Check.Near(total.Covered, total.OpacityHigh, .001, "sem dúvida no valor");
        Check.Near(1, OnSkin(Part(Shapes.Plane(1), material), Part(Shapes.Plane(2), SurfaceMaterial.Opaque)).Total.Covered, 0, "a camada de trás aparece");
    }

    /// Renda e tela têm furos, mas com fio por perto: continuam cobrindo.
    public void LaceIsStillCloth()
    {
        var pixels = new byte[256 * 256];
        for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++) pixels[y * 256 + x] = (byte)((x / 2 + y / 2) % 2 == 0 ? 255 : 0);
        var lace = new SurfaceMaterial { AlphaTest = true, AlphaThreshold = 128, AlphaMap = new(256, 256, pixels), TwoSided = true };
        var total = OnSkin(Part(Shapes.Plane(1), lace)).Total;
        Check.Near(1, total.Covered, 0, "a tela cobre");
        Check.Near(.5, total.OpacityLow, .05, "e metade deixa ver a pele");
    }

    /// Folga é até a camada de dentro. O que se vê é a de fora.
    public void OuterMeasuresTheVisibleLayer()
    {
        var total = OnSkin(Part(Shapes.Plane(1), SurfaceMaterial.Opaque), Part(Shapes.Plane(3), SurfaceMaterial.Opaque)).Total;
        Check.Near(1, total.Clearance?.P50, 1e-6, "folga");
        Check.Near(3, total.Outer?.P50, 1e-6, "camada visível");
    }

    public void UnknownMaterialGivesARange()
    {
        var report = OnSkin(Part(Shapes.Plane(1), SurfaceMaterial.Unknown("textura não encontrada")));
        Check.Near(0, report.Total.OpacityLow, 0, "mínimo");
        Check.Near(1, report.Total.OpacityHigh, 0, "máximo");
        Check.True(report.Warnings.Any(w => w.Contains("textura não encontrada")), "motivo no aviso");
        var missing = OnSkin(Part(Shapes.Plane(1), new SurfaceMaterial { AlphaBlend = true, TwoSided = true }));
        Check.Near(1, missing.Total.OpacityHigh - missing.Total.OpacityLow, 0, "alfa sem mapa também é desconhecido");
    }

    public void BackFacesAreHiddenOnlyWhenOneSided()
    {
        double[] Range(bool? twoSided)
        {
            var total = OnSkin(Part(Shapes.Plane(1, flip: true), new SurfaceMaterial { TwoSided = twoSided })).Total;
            return [total.OpacityLow, total.OpacityHigh];
        }
        Check.True(Range(true) is [1, 1], "dois lados: visível");
        Check.True(Range(false) is [0, 0], "um lado, de costas: invisível");
        Check.True(Range(null) is [0, 1], "sem informação: intervalo");
    }

    public void AccessoriesAndSkinAreSeparated()
    {
        var report = OnSkin(Part(Shapes.Plane(1, 1), SurfaceMaterial.Opaque, PartRole.Accessory), Part(Shapes.Plane(.5), SurfaceMaterial.Opaque, PartRole.Skin));
        Check.Near(.04, report.Total.Covered, .006, "o corpo embutido não conta como roupa");
        Check.Near(report.Total.Covered, report.Total.AccessoryOnly, 1e-12, "só acessório");
        Check.Equal(1, report.Parts.Count, "partes medidas");
    }

    public void PantsAndSkirtsDiffer()
    {
        var body = Shapes.Legs();
        var pants = Measure(body, Shapes.Garment(Shapes.Tube(3.4, 40, 70, -5), Shapes.Tube(3.4, 40, 70, 5))).Shape;
        var skirt = Measure(body, Shapes.Garment(Shapes.Tube(10, 40, 70))).Shape;
        Check.Near(1, pants.FabricBetweenThighs, .01, "um tubo por perna");
        Check.Near(0, skirt.FabricBetweenThighs, 0, "um tubo para as duas");
        var shirt = Measure(body, Shapes.Garment(Shapes.Plane(200))).Shape;
        Check.True(shirt.FabricBetweenThighs is null && shirt.ThighPairsMeasured == 0, "sem roupa nas pernas não há valor");
    }

    public void LengthsUseTheBodyLandmarks()
    {
        var mesh = Shapes.Merge("pernas", Shapes.Tube(3, 40, 70, -5), Shapes.Tube(3, 40, 70, 5));
        var marks = new BodyLandmarks((44, 48), (60, 64), (66, 70), (50, 60));
        var body = new BodyModel("teste", mesh, [.. Enumerable.Repeat(BodyRegion.ThighFront, mesh.VertexCount)], marks);
        var shape = Measure(body, Shapes.Garment(Shapes.Tube(10, 55, 70))).Shape;
        Check.Near(0, shape.KneeWrap, 0, "não chega ao joelho");
        Check.Near(1, shape.MidThighWrap, 0, "envolve a coxa");
        // Só a frente coberta não é envolver.
        var apron = new TriangleMesh("avental", [-12, 5, 40, 12, 5, 40, 12, 5, 70, -12, 5, 70], [0, 2, 1, 0, 3, 2]);
        Check.Near(0, Measure(body, Shapes.Garment(apron)).Shape.MidThighWrap, 0, "avental");
        Check.True(Measure(Shapes.Legs(), Shapes.Garment(apron)).Shape.KneeWrap is null, "corpo sem marcos não tem comprimento");
    }

    public void MidriffGapIsTheLongestBareBand()
    {
        var marks = new BodyLandmarks((1, 2), (2, 3), (3, 4), (76, 92));
        var mesh = Shapes.Tube(8, 70, 100, rows: 60);
        var body = new BodyModel("teste", mesh, [.. Enumerable.Repeat(BodyRegion.Waist, mesh.VertexCount)], marks);
        double? Gap(params TriangleMesh[] garment) => Measure(body, Shapes.Garment(garment)).Shape.MidriffGap;
        Check.Near(6, Gap(Shapes.Tube(9, 70, 80), Shapes.Tube(9, 86, 100)), 0, "entre a calça e a blusa");
        Check.Near(0, Gap(Shapes.Tube(9, 70, 100)), 0, "tudo coberto");
        Check.Near(16, Gap(Shapes.Tube(9, 70, 71)), 0, "tudo à mostra");
    }

    public void CrotchClosureNeedsFabricRightBelow()
    {
        // Pele virada para baixo, com uma placa virada para cima que não pode entrar na conta.
        var body = Shapes.Body(Shapes.Merge("virilha", Shapes.Plane(50, flip: true), Shapes.Plane(50, 5, 30)), _ => BodyRegion.Pelvis);
        Check.Near(1, Measure(body, Shapes.Garment(Shapes.Plane(49.5, flip: true))).Shape.CrotchClosed, 0, "tecido encostado");
        Check.Near(.5, Measure(body, Shapes.Garment(new TriangleMesh("meio", [-5, -5, 49.5f, 0, -5, 49.5f, 0, 5, 49.5f, -5, 5, 49.5f], [0, 2, 1, 0, 3, 2]))).Shape.CrotchClosed, .02, "metade");
        Check.Near(0, Measure(body, Shapes.Garment(Shapes.Plane(44, flip: true))).Shape.CrotchClosed, 0, "tecido solto mais abaixo");
        Check.Near(0, Measure(body, Shapes.Garment(Shapes.Plane(51, 5, 30))).Shape.CrotchClosed, 0, "só a pele de cima vestida");
        Check.True(Measure(Shapes.Legs(), Shapes.Garment(Shapes.Plane(1))).Shape.CrotchClosed is null, "sem virilha não há valor");
    }

    public void HeightBandsFindTheHem()
    {
        var bands = Measure(Shapes.Legs(), Shapes.Garment(Shapes.Tube(3.4, 52, 70, -5), Shapes.Tube(3.4, 52, 70, 5))).Shape.Legs;
        Check.Near(1, bands.Single(b => b.Bottom == 54).Front, .02, "acima da barra");
        Check.Near(0, bands.Single(b => b.Bottom == 48).Front, .02, "abaixo da barra");
    }

    public void ViewIgnoresSkinHiddenByTheBody()
    {
        // Duas placas de pele viradas para a frente, a de trás escondida pela outra.
        TriangleMesh Wall(float y, string name) => new(name, [-5, y, 0, 5, y, 0, 5, y, 10, -5, y, 10], [0, 2, 1, 0, 3, 2]);
        var body = Shapes.Body(Shapes.Merge("corpo", Wall(0, "a"), Wall(3, "b")), p => p.Y > 1 ? BodyRegion.BustFront : BodyRegion.UpperBack);
        var view = Measure(body, Shapes.Garment(Wall(4, "roupa"))).FrontView;
        Check.Near(1, view[BodyRegion.BustFront].Covered, 0, "pele da frente coberta");
        Check.True(!view.ContainsKey(BodyRegion.UpperBack), "pele escondida não aparece na vista");
    }

    public void EmptyGarmentIsExplicit()
    {
        var report = Measure(Shapes.Skin(), new("vazia", []));
        Check.Near(0, report.Total.Covered, 0, "cobertura");
        Check.True(report.Warnings.Any(w => w.Contains("não tem superfície")), "aviso");
    }

    public void ResultsDoNotDependOnThreads()
    {
        var body = new PreparedBody(Shapes.Legs(), Small);
        var garment = Shapes.Garment(Shapes.Tube(3.4, 45, 70, -5), Shapes.Tube(4, 45, 70, 5));
        var first = AnatomyAnalyzer.Analyze(body, garment).Points;
        for (int i = 0; i < 5; i++) Check.True(first.SequenceEqual(AnatomyAnalyzer.Analyze(body, garment).Points), "repetição idêntica");
    }

    public void CancellationStopsTheAnalysis()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        Check.Throws<OperationCanceledException>(() => AnatomyAnalyzer.Analyze(new(Shapes.Skin(), Small), Shapes.Garment(Shapes.Plane(1)), source.Token), "cancelamento");
    }

    /// Cada perna é medida sozinha: uma meia só, ou uma perna de calça rasgada, não some na média.
    public void LegsAreMeasuredOneByOne()
    {
        var bands = Measure(Shapes.Legs(), Shapes.Garment(Shapes.Tube(3.3, 40, 70, -5))).Shape.LegSides.Where(band => band.Bottom >= 46 && band.Top <= 62).ToArray();
        Check.True(bands.Any(band => band.Side == -1) && bands.Any(band => band.Side == 1), "as duas pernas aparecem");
        Check.True(bands.Where(band => band.Side == -1).All(band => band.Covered > .95), "a perna vestida");
        Check.True(bands.Where(band => band.Side == 1).All(band => band.Covered < .25), $"a perna nua: {bands.Where(band => band.Side == 1).Max(band => band.Covered):0.00}");
    }

    /// Saia é um tecido único na frente das duas pernas. Dois tubos, por mais perto que estejam, não são.
    public void CurtainTellsSkirtFromTrousers()
    {
        var legs = Shapes.Legs().Mesh;
        var body = new BodyModel("teste", legs, [.. Enumerable.Repeat(BodyRegion.ThighFront, legs.VertexCount)], new((44, 48), (60, 64), (66, 70), (50, 60)));
        var skirt = Measure(body, Shapes.Garment(Shapes.Tube(11, 50, 72))).Shape;
        Check.Near(50, skirt.CurtainFront, 1.1, "barra da saia na frente");
        Check.Near(50, skirt.CurtainBack, 1.1, "barra da saia atrás");
        var trousers = Measure(body, Shapes.Garment(Shapes.Tube(3.5, 40, 70, -5), Shapes.Tube(3.5, 40, 70, 5))).Shape;
        Check.True(trousers.CurtainFront is null && trousers.CurtainBack is null, "calça não tem barra única");
    }

    /// Vista do chão, a saia abre um vão na frente e atrás mesmo com um short por dentro. Um gancho fecha esse vão.
    public void LooksFromBelow()
    {
        var legs = Shapes.Merge("corpo", Shapes.Tube(3, 40, 66, -5), Shapes.Tube(3, 40, 66, 5), Shapes.Tube(8.5, 66, 80));
        var body = new BodyModel("teste", legs, [.. Enumerable.Repeat(BodyRegion.Pelvis, legs.VertexCount)], new((44, 48), (60, 64), (66, 70), (70, 78)));
        TriangleMesh[] shorts = [Shapes.Tube(9, 64, 80), Shapes.Plane(64, 9, name: "gancho")];
        var alone = Measure(body, Shapes.Garment(shorts)).Shape;
        Check.Near(0, alone.OpenBelowFront + alone.OpenBelowBack, 0, "short");
        var under = Measure(body, Shapes.Garment([.. shorts, Shapes.Tube(12, 60, 80)])).Shape;
        Check.True(under.OpenBelowFront >= 5 && under.OpenBelowBack >= 5, $"saia sobre short: {under.OpenBelowFront} e {under.OpenBelowBack}");
        Check.Near(0, Measure(body, Shapes.Garment(Shapes.Tube(3.4, 40, 66, -5), Shapes.Tube(3.4, 40, 66, 5))).Shape.OpenBelowFront, 0, "um tubo por perna");
    }

    /// A ponta do seio é achada pela malha mais detalhada. Com corpo próprio na roupa, vale a dele, mesmo em outro lugar.
    public void FindsTheBustPeakOfTheRightBody()
    {
        var body = new BodyModel("teste", Chest(7, 98), [.. Enumerable.Repeat(BodyRegion.BustFront, Chest(7, 98).VertexCount)]);
        TriangleMesh Patch(double x, double z) => Shapes.Merge("pano", Wall(-x, z, 2, .5f), Wall(x, z, 2, .5f));
        double? Peak(params GarmentPart[] parts) => AnatomyAnalyzer.Analyze(new(body), new("roupa", parts)).Report.Shape.BustPeak;
        GarmentPart Cloth(TriangleMesh mesh) => new(mesh, SurfaceMaterial.Opaque, PartRole.Fabric);
        GarmentPart Skin(TriangleMesh mesh) => new(mesh, SurfaceMaterial.Opaque, PartRole.Skin);
        Check.Near(1, Peak(Cloth(Patch(7, 98))), 0, "coberto no corpo de referência");
        Check.Near(0, Peak(Cloth(Wall(7, 98, 2, .5f))), 0, "um lado de fora já conta");
        Check.Near(0, Peak(Cloth(Patch(11, 92))), 0, "pano longe da ponta");
        Check.Near(1, Peak(Cloth(Patch(11, 92)), Skin(Chest(11, 92))), 0, "o corpo da roupa tem a ponta em outro lugar");
        Check.Near(0, Peak(Cloth(Patch(7, 98)), Skin(Chest(11, 92))), 0, "e é ela que vale");
    }

    /// Placa voltada para a frente.
    private static TriangleMesh Wall(double x, double z, double half, float y) =>
        new("placa", [(float)(x - half), y, (float)(z - half), (float)(x + half), y, (float)(z - half), (float)(x + half), y, (float)(z + half), (float)(x - half), y, (float)(z + half)], [0, 2, 1, 0, 3, 2]);

    /// Peito plano, com malha miúda só em volta das duas pontas. A textura acompanha a ponta, e não a posição.
    private static TriangleMesh Chest(double peakX, double peakZ)
    {
        var (positions, uvs, triangles) = (new List<float>(), new List<float>(), new List<int>());
        foreach (int side in new[] { -1, 1 })
        {
            double[] steps = [-6, -4, -2, -.4, -.2, 0, .2, .4, 2, 4, 6];
            int first = positions.Count / 3, n = steps.Length;
            foreach (double dz in steps)
                foreach (double dx in steps)
                {
                    positions.AddRange([(float)(side * peakX + dx), 0, (float)(peakZ + dz)]);
                    uvs.AddRange([(float)(.5 + side * .2 + dx * .01), (float)(.5 + dz * .01)]);
                }
            for (int r = 0; r < n - 1; r++)
                for (int c = 0; c < n - 1; c++)
                {
                    int a = first + r * n + c;
                    triangles.AddRange([a, a + n, a + 1, a + 1, a + n, a + n + 1]);
                }
        }
        return new("peito", [.. positions], [.. triangles], [.. uvs]);
    }
}
