using System.Reflection;
using Anatomy.Contracts;
using Sakr.Classification;

public sealed class CatalogTests
{
    public void HasTheFortyKeywordsOfTheAuthenticatedPlugin()
    {
        Check.Equal(40, SakrCatalog.All.Count, "keywords");
        Check.Equal(40, SakrCatalog.All.Select(k => k.LocalId).Distinct().Count(), "IDs distintos");
        Check.Equal(26, SakrCatalog.All.Count(k => k.IsBase), "bases");
        Check.Equal("00081F", SakrCatalog.Named("topTagHalterTop").LocalId, "HalterTop");
        Check.Throws<ArgumentException>(() => SakrCatalog.FromId("0026BD"), "keyword de controle interno não é roupa");
    }

    public void ClassifierDoesNotDependOnTheGeometryEngine()
    {
        foreach (var reference in typeof(GarmentClassifier).Assembly.GetReferencedAssemblies())
            Check.True(reference.Name is "Anatomy.Contracts" || reference.Name!.StartsWith("System"), $"dependência indevida: {reference.Name}");
    }
}

/// Valores conferidos à mão em SAKR_Player.psc com os padrões do MCM.
public sealed class RatingTests
{
    private static void Expect(int upper, int lower, params string[] worn)
    {
        var score = SakrRating.Of(worn);
        Check.True(score.Upper == upper && score.Lower == lower, $"{string.Join("+", worn)}: esperado {upper}/{lower}, veio {score.Upper}/{score.Lower}");
    }

    public void FollowsTheOriginalScript()
    {
        Expect(100, 100);
        Expect(25, 30, "topFull", "topTagTight", "pantsLong", "pantsTagTight");
        Expect(73, 100, "topFull", "topTagSheer");
        Expect(20, 100, "topLowCutCleavage", "braNormal");
        Expect(99, 100, "braMicroBikini", "braTagSheer");
        Expect(100, 58, "skirtMini", "shoesHighHeels");
        Expect(100, 80, "skirtMini", "skirtTagSheer", "pantyThong");
        Expect(100, 5, "pantsLong", "stockingsLong", "stockingsTagSheer");
        Expect(100, 99, "pantyGString", "shoesKillerHeels");
        Expect(100, 100, "shoesHighHeels");
        Check.Equal(29, SakrRating.Of(["topFull", "topTagTight", "pantsLong", "pantsTagTight"]).Overall, "nota geral");
    }

    public void TagsWithoutBaseAreIgnored() => Expect(100, 100, "topTagCropTop", "topTagTight", "pantsTagTight", "skirtTagSheer");
}

public sealed class ClassifierTests
{
    /// Relatório montado à mão: só o que cada teste define fica coberto.
    private sealed class Sketch
    {
        public Dictionary<BodyRegion, (double Covered, double Gap, double Opacity, bool Known)> Regions { get; } = [];
        public ShapeDescriptors Shape { get; init; } = Form();
        public double Center { get; init; }
        public double Waist { get; init; } = 1;
        public double Bottom { get; init; } = 50;

        public Sketch Cover(double covered, double gap, params BodyRegion[] regions) { foreach (var r in regions) Regions[r] = (covered, gap, 1, true); return this; }
        public Sketch Sheer(double opacity, bool known, params BodyRegion[] regions) { foreach (var r in regions) Regions[r] = Regions[r] with { Opacity = opacity, Known = known }; return this; }

        public AnatomyReport Build() => new()
        {
            EngineVersion = "teste", GarmentId = "peça", BodyId = "corpo", Shape = Shape, Parts = [], Warnings = [], Extent = (Bottom, 100),
            Total = Report(.3, .5, 1, true),
            Regions = Enum.GetValues<BodyRegion>().ToDictionary(r => r, r => Regions.TryGetValue(r, out var v) ? Report(v.Covered, v.Gap, v.Opacity, v.Known) : Report(0, 0, 0, true)),
            FrontView = new Dictionary<BodyRegion, ViewReport> { [BodyRegion.Cleavage] = new(100, Regions.GetValueOrDefault(BodyRegion.Cleavage).Covered), [BodyRegion.BustCenter] = new(100, Center), [BodyRegion.BustFront] = new(100, Regions.GetValueOrDefault(BodyRegion.BustFront).Covered),
                [BodyRegion.BustUnder] = new(100, Regions.GetValueOrDefault(BodyRegion.BustUnder).Covered), [BodyRegion.Waist] = new(100, Waist) },
            BackView = new Dictionary<BodyRegion, ViewReport>(),
        };

        private static RegionReport Report(double covered, double gap, double opacity, bool known) => new()
        {
            Samples = 400, Area = 1, Covered = covered, Embedded = 0, AccessoryOnly = 0, CoveredError = 0,
            OpacityLow = known ? covered * opacity : 0, OpacityHigh = covered * opacity,
            Clearance = covered > 0 ? new(gap * .6, gap, gap * 1.15, gap * 1.3) : null, Outer = covered > 0 ? new(gap * .6, gap, gap * 1.15, gap * 1.3) : null, Alignment = covered > 0 ? 1 : null,
        };
    }

    /// <param name="hem">Barra de um tecido único na frente das duas pernas. Nulo quando cada perna tem o seu tecido.</param>
    private static ShapeDescriptors Form(double closed = 0, double thigh = 0, double fold = 0, double? hem = null, double? bulge = null, LegBand[]? legs = null, double below = 0, double? between = null, double gap = 0, double? peak = null, double? cheek = null, double? cleft = null) =>
        new() { ThighPairsMeasured = 0, CrotchClosed = closed, KneeWrap = 0, MidThighWrap = thigh, GluteFold = fold, MidriffGap = gap, FabricBetweenThighs = between, OpenBelowFront = below, OpenBelowBack = below, BustPeak = peak, CheekCover = cheek, Torso = [], Legs = [],
            CurtainFront = hem, CurtainBack = hem, GluteBulge = bulge, GluteCleft = cleft, LegSides = legs ?? Tubes(0, 0) };

    /// Pernas cobertas entre duas alturas. O joelho fica perto de 41 e a virilha, de 65.
    private static LegBand[] Tubes(double from, double to, double outer = .3, int side = 0) =>
        [.. new[] { -1, 1 }.SelectMany(s => Enumerable.Range(0, 32).Select(i => i * 2).Select(z =>
            new LegBand(s, z, z + 2, (side == 0 || side == s) && z >= from && z < to ? 1 : 0, (side == 0 || side == s) && z >= from && z < to ? outer : null)))];

    private static string Names(Sketch sketch, GarmentFacts? facts = null) =>
        string.Join(",", GarmentClassifier.Classify(sketch.Build(), facts).Suggestions.Select(s => s.Keyword.Name).Order(StringComparer.Ordinal));

    private static Sketch Hips(ShapeDescriptors shape, double glute, double pelvis = .9, double gap = 3) =>
        // Saia inteira passa pelo quadril. A aberta dos lados descobre o quadril no próprio teste.
        new Sketch { Shape = shape }.Cover(glute, gap, BodyRegion.Glute).Cover(pelvis, gap, BodyRegion.Pelvis).Cover(shape.CurtainFront is null ? 0 : 1, gap, BodyRegion.Hip);

    private static readonly BodyRegion[] Legs = [BodyRegion.Calf, BodyRegion.Knee, BodyRegion.ThighFront];

    public void SkirtLengths()
    {
        Check.Equal("skirtLong", Names(Hips(Form(thigh: 1, fold: 1, hem: 25), 1)), "longa");
        Check.Equal("skirtShort", Names(Hips(Form(thigh: 1, fold: 1, hem: 45), 1)), "curta");
        Check.Equal("skirtShort", Names(Hips(Form(thigh: .9, fold: 1, hem: 56), 1)), "curta que envolve a coxa");
        Check.Equal("skirtMini", Names(Hips(Form(thigh: .1, fold: .7, hem: 62), .9)), "mini");
        Check.Equal("skirtMicro", Names(Hips(Form(fold: .1), .7)), "micro");
    }

    /// Regra de Jack: panos que descem até o pé, mas abertos dos dois lados, mostram as coxas como uma mini.
    public void SkirtsOpenAtBothSidesShowTheThighs()
    {
        Sketch Slit(double fold, double hip, double hem = 22) => Hips(Form(thigh: .5, fold: fold, hem: hem, below: 15), .7).Cover(hip, 1, BodyRegion.Hip);
        Check.Equal("skirtMini", Names(Slit(.75, 0)), "aberta até o quadril");
        Check.Equal("skirtMini", Names(Slit(.5, 0, 47)), "qipao");
        Check.Equal("skirtMicro", Names(Slit(.1, 0)), "aberta e com a dobra à mostra");
        Check.Equal("skirtLong", Names(Slit(.75, .74)), "fenda de um lado só");
        Check.Equal("skirtMicro", Names(Hips(Form(fold: 0, below: 5), .46, .58)), "barrinha que mal passa da virilha");
    }

    /// Um vestido continua sendo saia quando há um short fechado por baixo, e a meia não alonga a saia.
    public void SkirtsOverOtherLayers()
    {
        Check.Equal("skirtMini", Names(Hips(Form(1, .2, 1, hem: 60), 1)), "com short por baixo");
        Check.Equal("skirtMini,stockingsLong", Names(Hips(Form(0, 1, 1, hem: 58, legs: Tubes(0, 52)), 1).Cover(1, .2, Legs)), "com meia");
    }

    public void PantsLengths()
    {
        Check.Equal("pantsLong", Names(Hips(Form(1, 1, 1, legs: Tubes(0, 70, 2)), 1).Cover(1, 3, Legs)), "longa");
        Check.Equal("pantsLong", Names(Hips(Form(1, 1, 1, hem: 45, legs: Tubes(0, 70, 2)), 1).Cover(1, 3, Legs)), "longa sob casaco");
        Check.Equal("pantsShorts", Names(Hips(Form(1, .6, 1), 1)), "short");
        Check.Equal("pantsHotPants", Names(Hips(Form(1, 0, .4), .7)), "hot pants");
        Check.Equal("pantsHotPants", Names(Hips(Form(1, 0, 1), 1)), "cobre o glúteo mas não a coxa");
        Check.Equal("pantsLong,pantsTagTight", Names(Hips(Form(1, 1, 1, bulge: 3, legs: Tubes(0, 70, 1)), 1).Cover(1, 1, Legs)), "justa");
        Check.Equal("pantsLong,pantsTagTight", Names(Hips(Form(1, 1, 1, bulge: 3.5, cleft: 1, legs: Tubes(0, 70, 1)), 1).Cover(1, 1, Legs).Cover(1, 3, BodyRegion.Waist)), "justa com cinto por cima");
        Check.Equal("pantsLong", Names(Hips(Form(1, 1, 1, bulge: 3, cleft: .2, legs: Tubes(0, 70, 1)), 1).Cover(1, 1, Legs).Cover(1, 3, BodyRegion.Waist)), "larga na cintura e sem vinco");
        Check.Equal("pantsShorts,pantsTagTight", Names(Hips(Form(1, 1, 1, bulge: 3.5, cleft: 2), 1)), "short de academia");
        Check.Equal("pantsShorts", Names(Hips(Form(1, .7, 1, bulge: 3, cleft: .4), 1)), "short comprido e folgado");
    }

    public void UnderwearByShape()
    {
        Check.Equal("pantyThong", Names(Hips(Form(.5), .2, .5)), "fio dental");
        Check.Equal("pantyGString", Names(Hips(Form(.4), .09, .3)), "g-string");
        Check.Equal("pantyGString", Names(Hips(Form(.42), 0, .08)), "biquíni de fio");
        Check.Equal("pantyThong", Names(Hips(Form(.6), .06, .44)), "fio atrás e frente larga");
        Check.Equal("pantyThong", Names(Hips(Form(.76, fold: .36), .53, .58)), "maiô que cobre metade do glúteo");
        Check.Equal("", Names(Hips(Form(.24), .28, .33).Cover(.68, 1, BodyRegion.Hip)), "cinto com bolsas");
        Check.Equal("pantyThong", Names(Hips(Form(.8, fold: .11, cheek: .1), .41, .62).Cover(.46, 1, BodyRegion.Hip)), "calcinha com liga");
        Check.Equal("pantsHotPants", Names(Hips(Form(.64, fold: .06, cheek: 1), .43, .74).Cover(.4, 1, BodyRegion.Hip)), "shortinho com as mesmas medidas");
    }

    public void NamesOnlyChooseAmongWhatTheShapeAllows()
    {
        var shorts = Hips(Form(1, fold: .4), .7);
        Check.Equal("pantyNormal", Names(shorts, new() { Name = "Lace_Panties" }), "o nome desempata");
        var skirt = Hips(Form(thigh: .9, fold: 1, hem: 45), 1);
        Check.Equal("skirtShort", Names(skirt, new() { Name = "Bikini_Thong_Panties_Pants" }), "o nome não muda a forma");
        Check.Equal("", Names(new Sketch(), new() { Name = "Bikini_Top_Skirt" }), "o nome não cria sugestão");
    }

    public void StockingsAndHosiery()
    {
        Check.Equal("stockingsLong,stockingsTagSheer", Names(new Sketch { Shape = Form(legs: Tubes(0, 54)) }.Cover(.9, .2, Legs).Sheer(.6, true, Legs)), "meia transparente");
        Check.Equal("stockingsLong", Names(new Sketch { Shape = Form(legs: Tubes(0, 54)) }.Cover(.9, .2, Legs)), "meia opaca");
        Check.Equal("stockingsLong,stockingsTagSheer", Names(Hips(Form(1, 1, 1, legs: Tubes(0, 70, .2)), 1, gap: .2).Cover(1, .2, Legs).Sheer(.6, true, Legs)), "meia-calça");
        Check.Equal("pantsLong,pantsTagTight", Names(Hips(Form(1, 1, 1, bulge: 3, legs: Tubes(0, 70, .2)), 1, gap: .2).Cover(1, .2, Legs)), "calça colada e opaca");
        Check.Equal("pantsHotPants,stockingsLong", Names(Hips(Form(1, 0, .4, legs: Tubes(0, 50, .2)), .7).Cover(.9, .2, Legs)), "hot pants com meia");
        Check.Equal("pantsHotPants", Names(Hips(Form(1, 0, .4, legs: Tubes(0, 50, 4)), .7).Cover(.9, 2, Legs)), "perneira solta não é meia");
    }

    /// Meia de furinhos tem pouco fio, mas sobe sem falha. Placas de armadura não sobem.
    public void OpenNetIsAStocking()
    {
        static LegBand[] Net(double from) => [.. Tubes(0, 64).Select(band => band with { Covered = band.Bottom < from || band.Bottom >= 56 ? 0 : .3 })];
        Check.Equal("stockingsLong,stockingsTagSheer", Names(new Sketch { Shape = Form(legs: Net(0)) }.Cover(.3, .5, Legs).Sheer(.6, true, Legs)), "arrastão");
        Check.Equal("", Names(new Sketch { Shape = Form(legs: Net(0)) }.Cover(.3, .5, Legs)), "placas opacas");
        Check.Equal("", Names(new Sketch { Shape = Form(legs: Net(30)) }.Cover(.2, .5, Legs).Sheer(.6, true, Legs)), "joelheira vazada");
    }

    /// Regra de Jack: bota que passa do joelho conta como meia longa. Joelheira, tiras e bota no joelho não.
    public void TallBootsCountAsStockings()
    {
        Check.Equal("stockingsLong", Names(new Sketch { Shape = Form(legs: Tubes(0, 54, 1.3)) }.Cover(.9, 1.3, Legs)), "bota alta");
        Check.Equal("", Names(new Sketch { Shape = Form(legs: Tubes(0, 40, 1.3)) }.Cover(.6, 1.3, Legs)), "bota até o joelho");
        Check.Equal("", Names(new Sketch { Shape = Form(legs: Tubes(30, 44, .9)) }.Cover(.3, .9, BodyRegion.Calf).Cover(1, .9, BodyRegion.Knee)), "joelheira");
        Check.Equal("pantyThong,stockingsLong", Names(Hips(Form(.7, .45, .3, legs: Tubes(0, 64, 1.3)), .45, .5).Cover(1, 1.3, Legs).Cover(.3, 1.3, BodyRegion.Hip)), "maiô com bota e coldre não é calça");
    }

    /// Olhando do chão dá para ver que há uma saia em volta, com qualquer coisa por baixo.
    public void SkirtsSeenFromBelow()
    {
        Check.Equal("skirtMini", Names(Hips(Form(.7, 0, .5, hem: 64, below: 9), .86).Cover(1, 3, BodyRegion.Hip)), "com calcinha");
        Check.Equal("pantsHotPants", Names(Hips(Form(.7, 0, .5, hem: 64), .86).Cover(1, 3, BodyRegion.Hip)), "a mesma forma sem o vão é short");
        LegBand[] tights = [.. Tubes(0, 70).Select(band => band.Bottom is >= 60 and < 64 ? band with { Covered = .7 } : band)];
        Check.Equal("skirtMini,stockingsLong", Names(Hips(Form(.7, 1, 1, hem: 56, legs: tights, below: 12), 1).Cover(1, .4, Legs)), "com meia opaca");
        Check.Equal("skirtMini,stockingsLong", Names(Hips(Form(.9, 1, 1, hem: 62, legs: Tubes(0, 70, .5), below: 7), 1).Cover(1, .5, Legs)), "com meia opaca inteira");
        Check.Equal("pantsLong", Names(Hips(Form(.8, 1, 1, hem: 47, legs: Tubes(0, 70, 1), below: 9), 1).Cover(1, 1, Legs)), "camisa comprida sobre calça continua calça");
        Check.Equal("skirtLong", Names(Hips(Form(0, .9, 1, hem: 20, legs: Tubes(0, 70, 6), between: 0), 1).Cover(1, 6, Legs)), "vestido com fenda");
    }

    private static Sketch Torso(double center, double waist = 1, double back = 1, double sleeve = 1, double gap = 3, double bust = 1) =>
        new Sketch { Center = center, Waist = waist }.Cover(bust, gap, BodyRegion.BustUnder, BodyRegion.BustFront, BodyRegion.BustSide)
            .Cover(1, gap, BodyRegion.UpperAbdomen, BodyRegion.Waist).Cover(back, gap, BodyRegion.UpperBack, BodyRegion.LowerBack)
            .Cover(sleeve, gap, BodyRegion.Shoulder, BodyRegion.UpperArm, BodyRegion.Armpit);

    public void Necklines()
    {
        Check.Equal("topFull", Names(Torso(1)), "fechado");
        Check.Equal("topCleavage", Names(Torso(.5)), "decote");
        Check.Equal("topLowCutCleavage", Names(Torso(.05)), "decote profundo");
        Check.Equal("topFull,topTagTight", Names(Torso(1, gap: .5).Cover(1, .5, BodyRegion.Cleavage, BodyRegion.LowerAbdomen)), "fechada e justa");
        Check.Equal("", Names(Torso(.02, bust: .3)), "jaqueta aberta com o busto à mostra não é top");
        Check.Equal("topFull,topTagTight", Names(Torso(1, gap: .5).Cover(1, .5, BodyRegion.Cleavage, BodyRegion.LowerAbdomen)), "justa");
    }

    /// Os furos da rede não contam como tecido. O mesmo tanto em todo o busto denuncia a blusa inteira.
    public void OpenNetIsATop()
    {
        BodyRegion[] bust = [BodyRegion.Cleavage, BodyRegion.BustUnder, BodyRegion.BustFront];
        Sketch Net(double cleavage) => new Sketch { Center = .16, Waist = 0, Shape = Form(peak: .08) }.Cover(.17, 1, bust).Cover(cleavage, 1, BodyRegion.Cleavage)
            .Cover(.16, 1, BodyRegion.BustCenter, BodyRegion.UpperBack).Cover(.08, 1, BodyRegion.Shoulder).Cover(.33, 1, BodyRegion.UpperAbdomen);
        Check.Equal("topFull,topTagCropTop,topTagSheer,topTagTankTop", Names(Net(.16)), "blusa de rede");
        Check.Equal("", Names(Net(.6)), "alças e recortes não são rede");
    }

    /// Definição oficial: manga e costas são independentes, então uma peça pode ter as duas tags.
    public void SleevesAndBackAreIndependent()
    {
        Check.Equal("topFull,topTagTankTop", Names(Torso(1, sleeve: 0)), "sem manga");
        Check.Equal("topFull,topTagHalterTop", Names(Torso(1, back: 0)), "costas nuas");
        Check.Equal("topFull,topTagHalterTop,topTagTankTop", Names(Torso(1, back: 0, sleeve: 0)), "as duas");
        Check.Equal("topFull,topTagCropTop", Names(Torso(1, waist: .3)), "barriga à mostra");
        Check.Equal("topFull", Names(Torso(1, waist: .9)), "fresta estreita não é cropped");
        Sketch Suit(double gap) { var suit = new Sketch { Center = 1, Waist = .5, Shape = Form(.7, gap: gap) }; foreach (var (region, value) in Torso(1).Regions) suit.Regions[region] = value; return suit.Cover(.3, 1, BodyRegion.Glute).Cover(.5, 1, BodyRegion.Pelvis); }
        Check.Equal("pantyThong,topFull", Names(Suit(2)), "maiô cavado não é cropped");
        Check.Equal("pantyThong,topFull,topTagCropTop", Names(Suit(8)), "blusa curta com calcinha é");
    }

    /// Regra de Jack: com o mamilo de fora, mesmo de um lado só, nada em cima conta.
    public void ABareNippleMeansNotDressed()
    {
        Sketch Open(double peak, double bust, double center = .1) { var torso = new Sketch { Center = center, Shape = Form(peak: peak) }; foreach (var (region, value) in Torso(center, bust: bust).Regions) torso.Regions[region] = value; return torso; }
        Check.Equal("", Names(Open(0, .5)), "jaqueta aberta");
        Check.Equal("", Names(Open(0, .6, .4)), "um seio de fora");
        Check.Equal("topLowCutCleavage", Names(Open(.6, .5)), "decote até a cintura, com o mamilo coberto");
        Check.Equal("topFull", Names(Open(0, .95, 1)), "tecido que afundou no corpo");
        Check.True(GarmentClassifier.Classify(Open(.6, .5).Build()).Doubts.Any(d => d.Contains("mamilo")), "no limite, avisa");
        Check.True(GarmentClassifier.Classify(Open(1, .5).Build()).Doubts.All(d => !d.Contains("mamilo")), "coberto, não avisa");
        Sketch Bra(double peak) => new Sketch { Shape = Form(peak: peak) }.Cover(.8, 3, BodyRegion.BustUnder).Cover(.3, 3, BodyRegion.BustFront);
        Check.Equal("", Names(Bra(0)), "faixa abaixada");
        Check.Equal("braNormal", Names(Bra(1)), "sutiã");
    }

    public void BraSizes()
    {
        Sketch Bra(double under, double front) => new Sketch().Cover(under, 3, BodyRegion.BustUnder).Cover(front, 3, BodyRegion.BustFront);
        Check.Equal("braNormal", Names(Bra(.9, .5)), "normal");
        Check.Equal("braBikini", Names(Bra(.4, .25)), "biquíni");
        Check.Equal("braMicroBikini", Names(Bra(.12, .1)), "micro");
        Check.Equal("", Names(Bra(0, .3)), "cachecol ou alça de bolsa");
    }

    public void UnknownTransparencyIsADoubtNotATag()
    {
        var set = GarmentClassifier.Classify(Torso(1).Sheer(1, false, BodyRegion.BustFront).Build());
        Check.True(set.Suggestions.All(s => !s.Keyword.Name.Contains("Sheer")), "não sugere Sheer");
        Check.True(set.Doubts.Any(d => d.Contains("topTagSheer")), "registra a dúvida");
    }

    public void AccessoriesAndUnclearPiecesAreDifferent()
    {
        Check.Equal(Outcome.NotApplicable, GarmentClassifier.Classify(new Sketch().Build()).Outcome, "acessório");
        // Tapa a frente mas não passa pelo glúteo: não é saia nem calcinha para nenhuma regra.
        Check.Equal(Outcome.Undetermined, GarmentClassifier.Classify(Hips(Form(), 0, .6).Build()).Outcome, "tapa-sexo solto");
    }

    /// Uma tag sem base é ignorada pelo SAKR, então o classificador nunca pode produzir uma.
    public void NeverSuggestsATagWithoutItsBaseOrTwoBasesInAGroup()
    {
        var random = new Random(11);
        for (int i = 0; i < 5000; i++)
        {
            var sketch = new Sketch
            {
                Center = random.NextDouble(), Bottom = random.Next(-10, 80),
                Waist = random.NextDouble(),
                Shape = Form(random.NextDouble(), random.NextDouble(), random.NextDouble(), random.Next(2) == 0 ? null : random.Next(15, 66), random.NextDouble() * 5,
                    Tubes(0, random.Next(0, 72), random.NextDouble() * 2, random.Next(-1, 2))),
            };
            foreach (var region in Enum.GetValues<BodyRegion>())
                if (random.Next(3) > 0) sketch.Cover(random.NextDouble(), random.NextDouble() * 4, region).Sheer(random.NextDouble(), random.Next(2) == 0, region);
            var facts = random.Next(3) == 0 ? new GarmentFacts { Name = "Armor_Thong", HeelHeight = 6 } : null;
            foreach (var group in GarmentClassifier.Classify(sketch.Build(), facts).Suggestions.GroupBy(s => s.Keyword.Group))
                Check.Equal(1, group.Count(s => s.Keyword.IsBase), $"bases em {group.Key}");
        }
    }

    /// "Forte" é uma promessa de precisão medida em peças reservadas, e isso ainda não existe.
    public void NothingIsStrongYet()
    {
        foreach (var sketch in new[] { Torso(1), Hips(Form(1, 1, 1, legs: Tubes(0, 70)), 1).Cover(1, 3, Legs), Hips(Form(hem: 25), 1) })
            Check.True(GarmentClassifier.Classify(sketch.Build()).Suggestions.All(s => s.Level != EvidenceLevel.Strong && s.For.Count > 0), "nível ou evidência");
    }
}
