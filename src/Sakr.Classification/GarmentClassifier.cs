using System.Text.RegularExpressions;
using Anatomy.Contracts;

namespace Sakr.Classification;

/// <summary>
/// Sugere keywords em dois passos: primeiro que peça é, depois que variação. Os dois saem da geometria, com as definições
/// do próprio SAKR e as regras de rotulagem de 06_CONJUNTO_NOVO. O nome só escolhe entre opções que a geometria não
/// distingue, como roupa íntima e short.
/// </summary>
public static partial class GarmentClassifier
{
    public const string Version = "sakr-5.5";

    public static SuggestionSet Classify(AnatomyReport report, GarmentFacts? facts = null) => new Run(report, facts ?? new()).Execute();

    [GeneratedRegex(@"armou?r(?!ed)", RegexOptions.IgnoreCase)] private static partial Regex ArmorName();
    [GeneratedRegex(@"pant(y|ies)(?!hose)|thong|g-?string|briefs?|underwear|calcinha", RegexOptions.IgnoreCase)] private static partial Regex UnderwearName();

    private sealed class Run(AnatomyReport report, GarmentFacts facts)
    {
        private readonly List<Suggestion> _suggestions = [];
        private readonly List<string> _doubts = [];
        private readonly ShapeDescriptors _shape = report.Shape;

        /// Rede aberta em cima: os furos não contam como coberto, então uma blusa inteira mede pouco. Isto desfaz o desconto.
        private double _net = 1;

        private double Covered(BodyRegion region) => report.Regions.TryGetValue(region, out var r) ? Math.Min(1, r.Covered * _net) : 0;
        private Quantiles? Gap(BodyRegion region) => report.Regions.TryGetValue(region, out var r) && r.Covered > .1 ? r.Clearance : null;

        public SuggestionSet Execute()
        {
            if (report.Regions.Count == 0) throw new ArgumentException("Relatório sem regiões.", nameof(report));
            if (report.Total.Covered > 0 && report.Total.Embedded / report.Total.Covered > .25)
                _doubts.Add("Mais de um quarto da roupa está dentro da pele. Confira se o corpo é o da roupa.");
            LowerBody();
            UpperBody();
            _net = 1;
            Shoes();

            // Cinto, jaqueta aberta e colete passam por aqui e não vestem. Fica sem resposta o que fecha embaixo, envolve o quadril ou tapa a frente.
            bool relevant = (_shape.CrotchClosed ?? 0) > .2 || Covered(BodyRegion.Pelvis) > .25 && Covered(BodyRegion.Glute) > .25 || Covered(BodyRegion.Pelvis) > .5;
            return new()
            {
                ClassifierVersion = Version,
                EngineVersion = report.EngineVersion,
                Outcome = _suggestions.Count > 0 ? Outcome.Suggested : relevant ? Outcome.Undetermined : Outcome.NotApplicable,
                Suggestions = _suggestions,
                Doubts = _doubts,
            };
        }

        private double BustShare => (Covered(BodyRegion.BustUnder) + Covered(BodyRegion.BustFront)) / 2;

        // ---- Da cintura para baixo

        private void LowerBody()
        {
            double pelvis = Covered(BodyRegion.Pelvis), glute = Covered(BodyRegion.Glute), closed = _shape.CrotchClosed ?? 0;
            var legs = new[] { Leg(-1), Leg(1) };
            bool named = facts.Name is { } name && UnderwearName().IsMatch(name);
            // Biquíni de fio cobre pouca pelve, mas fecha embaixo. Um cinto com bolsas envolve o quadril e não fecha.
            bool bottom = pelvis > .25 && (glute > .03 || closed > .4) || closed > .4 || closed > .2 && pelvis > .1 && Covered(BodyRegion.Hip) < .1;

            if (!bottom)
            {
                if (legs.Any(leg => leg.PastKnee)) Stockings("cobre a perna e passa do joelho, sem chegar ao quadril");
                return;
            }

            bool wraps = pelvis > .6 && glute > .5
                // Barra curtinha, com o vão aberto dos dois lados e nada fechando embaixo.
                || closed < .1 && pelvis > .5 && glute > .4 && _shape.OpenBelowFront >= 4 && _shape.OpenBelowBack >= 4;
            // Olhando do chão: um vão aberto na frente e atrás é saia, mesmo com outra peça por baixo. Aba e cauda abrem um lado só.
            bool fromBelow = wraps && _shape.OpenBelowFront >= 5 && _shape.OpenBelowBack >= 2;
            // Até onde desce um tecido único na frente das duas pernas. Abaixo da virilha por pouco ainda é gancho de calça.
            bool curtain = fromBelow || Math.Min(_shape.CurtainFront ?? 99, _shape.CurtainBack ?? 99) < SkirtStart;
            // O comprimento é o da frente: cauda e aba de casaco só existem atrás.
            double hem = _shape.CurtainFront ?? _shape.CurtainBack ?? 99;

            // Nada na virilha nem entre as coxas: um tubo só em volta das duas pernas. Com fenda na frente, quem dá o comprimento são as costas.
            if (legs.Any(leg => leg.Dressed) && wraps && closed < .3 && _shape.FabricBetweenThighs is < .1)
            {
                Skirt(Math.Min(hem, _shape.CurtainBack ?? 99), closed);
                return;
            }
            // Saia com meia: as duas camadas podem se encontrar num dos lados e parecer uma calça. Calça de verdade cobre a coxa inteira.
            bool skirtAndStocking = curtain && wraps && legs.Any(leg => leg.Stocking) || fromBelow && legs.All(leg => leg.Sock);
            // Barra de minissaia, vão por baixo e pernas coladas: é vestido com meia opaca, e não casaco sobre calça.
            bool miniOverTights = wraps && _shape.OpenBelowFront >= 5 && _shape.OpenBelowBack >= 1 && _shape.CurtainFront is >= MiniFront and < CrotchLine
                && Outer(BodyRegion.Knee)?.P50 < 1.35 && Outer(BodyRegion.Calf)?.P50 < 1.5;
            skirtAndStocking |= miniOverTights && legs.All(leg => leg.Dressed);
            curtain |= miniOverTights;
            // Bota alta, meia ou perneira com calcinha ou maiô: a perna está coberta, mas o quadril não.
            bool bareHips = pelvis < .7 && glute < .7 && legs.Any(leg => leg.PastKnee);
            if (legs.Any(leg => leg.Dressed) && !skirtAndStocking && !bareHips)
            {
                if (IsHosiery())
                {
                    Stockings("cobre pernas e quadril, transparente e colada");
                    if (curtain || wraps && _shape.OpenBelowFront >= 4 && _shape.OpenBelowBack >= 4) Skirt(hem, closed, true);
                    return;
                }
                if (legs.Any(leg => leg.Stocking)) Stockings("termina na coxa, com pele à mostra acima");
                if (_shape.CurtainFront < LongHem && _shape.CurtainBack < LongHem)
                {
                    Skirt(hem, closed);
                    _doubts.Add("Pode ser um casaco comprido fechado sobre calça (pantsLong).");
                    return;
                }
                Pants(glute, closed, true);
                if (curtain && wraps) _doubts.Add("Há uma barra solta por cima da calça. Se for saia ou vestido, avalie uma keyword de saia.");
                return;
            }
            if (legs.Any(leg => leg.Stocking || leg.PastKnee && !leg.Dressed) || skirtAndStocking || bareHips) Stockings("passa do joelho e termina na coxa, com pele à mostra acima");
            if (wraps && (closed < .3 || curtain))
            {
                Skirt(hem, closed, skirtAndStocking || legs.Any(leg => leg.Stocking || leg.Sock));
                if (closed >= .3) _doubts.Add("Há um short por baixo. Se ele aparecer, avalie pantsShorts.");
                return;
            }
            // Frente aberta, com a virilha à mostra: aba de casaco não é saia.
            if (closed < .2 || closed < .3 && Covered(BodyRegion.Hip) >= .1) return;
            double hip = Covered(BodyRegion.Hip);
            // Com perneira ou coldre, o quadril coberto não é da peça de baixo. Com liga ou placas dos lados, as nádegas ficam de fora.
            if (named || hip < .2 && glute < .5 || hip < .1 && pelvis < .65 || hip < .2 && pelvis < .65 || bareHips && (_shape.GluteFold ?? 1) < .5 || glute >= .3 && _shape.CheekCover is < .35) Panty(glute, named);
            else Pants(glute, closed, false);
        }

        /// Alturas no corpo de referência: a virilha fica perto de 65 e o joelho, de 41.
        private const double SkirtStart = 62.9, MiniHem = 50, LongHem = 40, MiniFront = 58.5, CrotchLine = 64.9;

        /// <param name="PastKnee">Um tubo sem falha do meio da panturrilha até acima do joelho, como meia ou bota alta. Joelheira e tiras não são.</param>
        /// <param name="Sock">Fina até acima do joelho, com falha no alto da coxa. Só quer dizer meia quando há uma saia por cima.</param>
        private readonly record struct LegState(bool Dressed, bool Stocking, bool Sock, bool PastKnee);

        /// Uma perna está vestida quando o tecido passa do joelho sem faixa de pele até o quadril. Com faixa de pele no alto
        /// da coxa, o que cobre embaixo é meia, se for fina, ou bota e proteção, se não for.
        private LegState Leg(int side)
        {
            var bands = report.Shape.LegSides.Where(band => band.Side == side).ToArray();
            var knee = bands.Where(band => band.Bottom is >= 32 and < 44).ToArray();
            if (knee.Length == 0 || knee.Min(band => band.Covered) < .12) return default;
            double thigh = bands.Where(band => band.Bottom is >= 44 and < 64).Select(band => band.Covered).DefaultIfEmpty(1).Min();
            var tube = bands.Where(band => band.Bottom is >= 30 and < 46).ToArray();
            var distances = tube.Select(band => band.Outer ?? 9).Order().ToArray();
            bool thin = tube.All(band => band.Covered >= .9) && distances[distances.Length / 2] < 1;
            bool past = bands.Where(band => band.Bottom is >= 22 and < 44).All(band => band.Covered >= .6) && distances[distances.Length / 2] < 2.2;
            // Meia de furinhos ou arrastão aberto: pouco fio, mas da canela à coxa sem falha.
            var whole = bands.Where(band => band.Bottom is >= 18 and < 52).Select(band => band.Covered).Order().ToArray();
            bool net = whole.Length > 0 && whole[0] >= .12 && whole[whole.Length / 2] is >= .22 and < .6 && thigh < .6 && Opacity(BodyRegion.Calf) is < .9;
            return new(thigh >= .35 && knee.Min(band => band.Covered) >= .5, thin && thigh < .55, thin && thigh < .83, past || net);
        }

        private bool IsHosiery() => Covered(BodyRegion.Calf) > .5 && Opacity(BodyRegion.Calf) is < .9 && Outer(BodyRegion.Calf)?.P50 < .6;

        private void Stockings(string why)
        {
            double calf = Covered(BodyRegion.Calf);
            Add("stockingsLong", Margin(calf, .25, .15), new Evidence($"Panturrilha coberta: {why}", (calf, .25)));
            Sheer("stockingsTagSheer", BodyRegion.Calf, .9);
        }

        private void Skirt(double hem, double closed, bool stockings = false)
        {
            var one = closed < .3 ? new Evidence("Aberta por baixo: não há tecido na virilha", (closed, .3))
                : new Evidence("Um tecido único passa na frente das duas pernas", (hem, SkirtStart));
            double fold = _shape.GluteFold ?? 1, thigh = _shape.MidThighWrap ?? 0, hip = Covered(BodyRegion.Hip);
            // Aberta dos dois lados até o quadril, mostra as coxas inteiras, por mais que os panos desçam.
            if (hem < CrotchLine && hip < .5)
            {
                var slit = new Evidence("Aberta dos lados até o quadril, com as coxas à mostra", (hip, .5));
                if (fold >= .35) Add("skirtMini", Margin(hip, .5, .1), one, slit);
                else Add("skirtMicro", Margin(fold, .35, .15), one, slit, new("Deixa a dobra do glúteo à mostra", (fold, .35)));
            }
            else if (hem < LongHem) Add("skirtLong", Margin(hem, LongHem, 4), one, new("Chega ao joelho ou passa dele", (hem, LongHem)));
            else if (hem < MiniHem) Add("skirtShort", Margin(hem, MiniHem, 4), one, new("Desce cobrindo boa parte da coxa", (hem, MiniHem)));
            // Com meia, a coxa coberta não diz nada sobre a saia.
            else if (!stockings && thigh >= .7) Add("skirtShort", Margin(thigh, .7, .15), one, new("Envolve a coxa", (thigh, .7)));
            else if (fold >= .35) Add("skirtMini", Margin(fold, .35, .15), one, new("A barra termina logo abaixo do glúteo", (fold, .35)));
            else Add("skirtMicro", Margin(fold, .35, .15), one, new("Deixa a dobra do glúteo à mostra", (fold, .35)));

            // Justa é acompanhar a curva: a folga quase não muda ao longo do glúteo.
            if (closed < .3 && hip >= .5 && Gap(BodyRegion.Glute) is { } gap && gap.P50 < 2.6 && gap.P90 - gap.P50 < .65)
                Add("skirtTagTight", EvidenceLevel.Weak, new Evidence("A folga quase não varia no glúteo", (gap.P90 - gap.P50, .65)));
            if (closed < .3) Sheer("skirtTagSheer", BodyRegion.Glute);
        }

        private void Pants(double glute, double closed, bool dressedLegs)
        {
            var shut = new Evidence("Cada perna tem o seu tecido", (closed, .3));
            double thigh = _shape.MidThighWrap ?? 0, fold = _shape.GluteFold ?? 1;
            if (dressedLegs) Add("pantsLong", EvidenceLevel.Moderate, shut, new("Passa do joelho sem mostrar a coxa"));
            else if (glute < .3) Add("pantsThong", Margin(glute, .3, .08), shut, new("Mostra quase todo o glúteo", (glute, .3)));
            else if (thigh >= .3 && fold >= .8 || thigh >= .2 && fold >= .95) Add("pantsShorts", Margin(thigh, .3, .1), shut, new("Cobre o glúteo e o alto da coxa", (thigh, .3)));
            else Add("pantsHotPants", Margin(thigh, .3, .1), shut, new("A barra fica na altura do glúteo", (thigh, .3)));
            if (!dressedLegs && thigh < .3) _doubts.Add("Curta assim, também pode ser roupa íntima (pantyNormal ou pantyThong).");

            // Calça justa desenha o glúteo no próprio tecido e assenta na cintura. Cinto e jaqueta por cima escondem a cintura, mas não o
            // vinco. Short curto não tem coxa para comparar: vale só o vinco.
            // Macacão e farda larga também vincam: com a cintura escondida, a perna precisa ser justa no joelho, ou a curva, forte.
            bool bulge = _shape.GluteBulge is >= BulgeTight and < 4.6, cleft = _shape.GluteCleft is >= CleftTight;
            bool waist = (Outer(BodyRegion.Waist)?.P90 ?? 0) < 2.1, fitted = _shape.GluteBulge is >= 3 || (Gap(BodyRegion.Knee)?.P50 ?? 0) < .9;
            if (dressedLegs && bulge && cleft && !waist && !fitted) _doubts.Add("O glúteo aparece, mas a perna é larga. Confira se é pantsTagTight.");
            if (dressedLegs ? bulge && (waist || cleft && fitted)
                    : thigh < .3 ? _shape.GluteCleft is >= .1 : bulge && cleft)
                Add("pantsTagTight", dressedLegs ? Margin(_shape.GluteBulge!.Value, BulgeTight, .5) : EvidenceLevel.Weak,
                    dressedLegs ? new Evidence("O tecido desenha a curva do glúteo", (_shape.GluteBulge!.Value, BulgeTight))
                        : new Evidence("O tecido desenha o vinco do glúteo", (_shape.GluteCleft!.Value, .1)));
            Sheer("pantsTagSheer", BodyRegion.Glute);
        }

        private const double BulgeTight = 2.15, CleftTight = .85;

        private void Panty(double glute, bool named)
        {
            var because = new Evidence(named ? "O nome indica roupa íntima e a forma permite" : "Fechada por baixo, com o quadril quase todo à mostra", (Covered(BodyRegion.Hip), .2));
            if (glute >= .7) Add("pantyNormal", Margin(glute, .7, .1), because, new("Cobre o glúteo", (glute, .7)));
            else if (glute >= .1) Add("pantyThong", Margin(glute, .1, .06), because, new("Mostra boa parte do glúteo", (glute, .7)));
            else
            {
                // Atrás é só um fio. Quem desempata é a frente: larga é thong, estreita é fio dental.
                double front = Covered(BodyRegion.Pelvis);
                if (front >= .35) Add("pantyThong", EvidenceLevel.Weak, because, new("Atrás é um fio, mas a frente cobre bem", (front, .35)));
                else Add("pantyGString", Margin(front, .35, .1), because, new("Glúteo inteiro à mostra", (glute, .1)), new("Frente estreita", (front, .35)));
                if (front is >= .22 and < .45) _doubts.Add("Fica entre Thong e G-string. Se a frente cobre bem, é Thong.");
            }
            Sheer("pantyTagSheer", BodyRegion.Pelvis);
        }

        // ---- Da cintura para cima

        private void UpperBody()
        {
            bool net = OpenNet();
            double bust = BustShare, center = Seen(BodyRegion.BustCenter), front = Seen(BodyRegion.BustFront);
            if (bust < .08) return;
            double upperBack = Covered(BodyRegion.UpperBack), shoulder = Covered(BodyRegion.Shoulder), arm = Covered(BodyRegion.UpperArm);
            double abdomen = Covered(BodyRegion.UpperAbdomen);

            if (facts.Name is { } name && ArmorName().IsMatch(name))
            {
                ArmorTop(bust, Math.Max(Math.Max(abdomen, Covered(BodyRegion.LowerAbdomen)), Math.Max(upperBack, Math.Max(shoulder, arm))));
                return;
            }
            double under = Seen(BodyRegion.BustUnder);
            // Com o mamilo de fora a peça não veste: com uma base de top, o jogo contaria como vestida. Basta um dos lados. Tecido
            // que afundou no corpo deixa a ponta descoberta, mas cobre todo o resto.
            double peak = net ? 1 : _shape.BustPeak ?? (center < .1 && front < .35 ? 0 : 1);
            bool open = front < .8 && peak < .35 || front + under < .2;
            // Camiseta cortada embaixo do busto cobre o colo. Sutiã deixa o colo à mostra.
            bool shirt = center > .5 && Covered(BodyRegion.Cleavage) > .5;
            if (!shirt && shoulder < .165 && arm < .1 && upperBack < .65 && abdomen < .32)
            {
                // Cachecol, alça de bolsa e arreio passam pelo busto sem cobrir.
                if (front + under < .1 || Covered(BodyRegion.BustUnder) < .03 || front < .8 && _shape.BustPeak is < .35) return;
                Bra();
                DoubtPeak(front);
                return;
            }
            if (open)
            {
                // Sozinha, a jaqueta não veste nada e pronto. Com outra peça, quem confere precisa saber por que falta o top.
                if (_suggestions.Count > 0) _doubts.Add("Em cima, o busto fica à mostra. Não conta como top.");
                return;
            }
            Top(shoulder, arm, upperBack, center, front);
            if (net)
            {
                Add("topTagSheer", EvidenceLevel.Weak, new Evidence("Rede aberta: dá para ver a pele pelos furos", (1 / _net, 1)));
                return;
            }
            DoubtPeak(front);
            if (shoulder < .25 && abdomen < .5) _doubts.Add("Cobre pouco além do busto: também pode ser sutiã.");
        }

        /// Pouco tecido, mas o mesmo tanto em todo o busto, de perto e de frente. Alça e recorte cobrem tudo num ponto e nada no outro.
        private bool OpenNet()
        {
            BodyRegion[] bust = [BodyRegion.Cleavage, BodyRegion.BustFront, BodyRegion.BustCenter, BodyRegion.BustUnder];
            double[] shares = [.. bust.Select(Covered), .. bust.Select(Seen)];
            if (shares.Min() < .1 || shares.Max() > .35 || shares.Max() > shares.Min() * 1.5 || _shape.BustPeak is null or >= .35) return false;
            _net = shares.Length / shares.Sum();
            return true;
        }

        private void DoubtPeak(double front)
        {
            if (front < .8 && _shape.BustPeak is >= .35 and < .8) _doubts.Add("O mamilo fica no limite do tecido. Se ele aparece, não marque nada em cima.");
        }

        private void ArmorTop(double bust, double beyond)
        {
            var named = new Evidence("O nome indica armadura. Pela forma seria top ou sutiã");
            if (bust > .7 && beyond > .6) Add("armorTopFull", EvidenceLevel.Weak, named, new("Cobre busto e tronco", (beyond, .6)));
            else if (bust > .25) Add("armorTopBreast", EvidenceLevel.Weak, named, new("Cobre o busto", (bust, .25)));
            else Add("armorTopLewd", EvidenceLevel.Weak, named, new("Mal cobre o busto", (bust, .25)));
        }

        private void Bra()
        {
            double under = Covered(BodyRegion.BustUnder), front = Covered(BodyRegion.BustFront);
            var only = new Evidence("Cobre o busto e quase nada além dele");
            if (under >= .62) Add("braNormal", Margin(under, .62, .1), only, new("Sustenta o busto por baixo", (under, .62)));
            else if (under >= .2 || front >= .15) Add("braBikini", Margin(under, .2, .06), only, new("Cobre parte do busto", (under, .2)));
            else Add("braMicroBikini", Margin(under, .2, .05), only, new("Mal cobre o busto", (under, .2)));
            Sheer("braTagSheer", BodyRegion.BustFront);
        }

        private void Top(double shoulder, double arm, double upperBack, double center, double front)
        {
            double under = Covered(BodyRegion.BustUnder);
            if (center >= .8 && front >= .75 && under >= .4) Add("topFull", Margin(center, .8, .08), new Evidence("De frente, cobre todo o busto", (center, .8)));
            else if (center >= .3) Add("topCleavage", Margin(center, .3, .1), new Evidence("Mostra boa parte do busto", (center, .8)));
            else Add("topLowCutCleavage", Margin(center, .3, .1), new Evidence("O centro do busto fica à mostra", (center, .3)));

            double waist = Seen(BodyRegion.Waist);
            // Maiô cavado mostra os lados da cintura sem mostrar a barriga.
            bool onePiece = _suggestions.Any(s => s.Keyword.Name.StartsWith("panty", StringComparison.Ordinal)) && _shape.MidriffGap is <= 2;
            if (waist < .72 && !onePiece) Add("topTagCropTop", Margin(waist, .72, .1), new Evidence("A barriga aparece de frente", (waist, .72)));
            if (shoulder < .8) Add("topTagTankTop", Margin(shoulder, .8, .12), new Evidence("Sem manga, com ombro e axila à mostra", (shoulder, .8)));
            if (upperBack < .68) Add("topTagHalterTop", Margin(upperBack, .68, .06), new Evidence("Boa parte das costas altas à mostra", (upperBack, .68)));

            // Justo é acompanhar o tronco na camada que aparece. Região sem tecido não decide.
            // O colo entre 0,62 e 0,72 dividiu a opinião de quem conferiu: ali o programa avisa, e não marca.
            double? chest = Outer(BodyRegion.Cleavage)?.P50;
            double?[] distances = [chest / .72, Outer(BodyRegion.LowerAbdomen)?.P50 / 1.35, Outer(BodyRegion.LowerBack)?.P90 / 2.24];
            if (distances.Count(value => value is not null) >= 2 && distances.All(value => value is null or < 1))
            {
                if (chest >= .62) _doubts.Add("A parte de cima está entre justa e folgada. Confira se é topTagTight.");
                else Add("topTagTight", Margin(distances.Max()!.Value, 1, .25), new Evidence("A camada visível acompanha o tronco", (distances.Max()!.Value, 1)));
            }
            if (Covered(BodyRegion.BustSide) < .2 && Covered(BodyRegion.BustFront) > .25) _doubts.Add("A lateral do busto parece à mostra. Avalie topTagSideBoob.");
            if (_net == 1) Sheer("topTagSheer", BodyRegion.BustFront);
        }

        // ---- Pés

        private void Shoes()
        {
            bool raised = report.Extent is { } extent && extent.Bottom < -3;
            // Meia feita para salto também desce abaixo do chão, mas é transparente ou sobe pela perna.
            bool shoe = raised && Covered(BodyRegion.Foot) > .05 && !_suggestions.Any(s => s.Keyword.Name == "stockingsLong");
            if (facts.HeelHeight is { } height && height >= 4)
                Add("shoesHighHeels", shoe ? EvidenceLevel.Moderate : EvidenceLevel.Weak, new Evidence("O mod declara altura de salto", (height, 4)));
            else if (shoe)
                Add("shoesHighHeels", EvidenceLevel.Weak, new Evidence("O solado fica abaixo da linha do chão", (report.Extent!.Value.Bottom, -3)));
        }

        // ---- Apoio

        /// Distância da pele até a camada que aparece, quando a região está coberta.
        private Quantiles? Outer(BodyRegion region) => report.Regions.TryGetValue(region, out var r) && r.Covered > .1 ? r.Outer : null;

        private double Seen(BodyRegion region) => report.FrontView.TryGetValue(region, out var view) ? Math.Min(1, view.Covered * _net) : 0;

        /// Opacidade do tecido, ou nulo quando há material desconhecido na região.
        private double? Opacity(BodyRegion region) =>
            report.Regions.TryGetValue(region, out var r) && r.Covered > .1 && r.OpacityHigh - r.OpacityLow < .05 ? r.OpacityHigh / r.Covered : null;

        private void Sheer(string tag, BodyRegion region, double limit = .85)
        {
            if (Opacity(region) is { } opacity)
            {
                if (opacity < limit) Add(tag, Margin(limit - opacity, 0, .08), new Evidence("Deixa ver a pele através do tecido", (opacity, limit)));
            }
            else if (Covered(region) > .1) _doubts.Add($"Transparência desconhecida. Avalie {tag}.");
        }

        private static EvidenceLevel Margin(double value, double limit, double margin) =>
            Math.Abs(value - limit) >= margin ? EvidenceLevel.Moderate : EvidenceLevel.Weak;

        private void Add(string name, EvidenceLevel level, params Evidence[] evidence) =>
            _suggestions.Add(new(SakrCatalog.Named(name), level, evidence));
    }
}
