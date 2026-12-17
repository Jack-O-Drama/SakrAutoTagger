namespace Anatomy.Contracts;

/// <summary>Ponto da superfície do corpo onde se mede.</summary>
/// <param name="AreaWeight">Área de pele que o ponto representa. Totais devem ser ponderados por ela.</param>
public readonly record struct SurfaceSample(Vec3 Position, Vec3 Normal, BodyRegion Region, double AreaWeight);

public enum CoverState : byte
{
    Bare,
    /// <summary>Há roupa para fora da pele.</summary>
    Covered,
    /// <summary>A roupa existe ali, mas passou para dentro da pele. Sinal de corpo ou preset incompatível.</summary>
    Embedded,
}

/// <summary>Medida de um ponto. Distâncias são NaN quando não se aplicam.</summary>
public readonly record struct PointMeasurement(
    CoverState State,
    /// Folga até o tecido mais próximo. Só existe em pele coberta.
    double Clearance,
    /// Profundidade da roupa dentro da pele. Só existe em <see cref="CoverState.Embedded"/>.
    double Penetration,
    /// Quanto o tecido acompanha a orientação da pele: 1 é paralelo, 0 é perpendicular.
    double Alignment,
    double OpacityLow,
    double OpacityHigh,
    int Layers,
    /// Índice da parte mais próxima da pele em <see cref="AnatomyReport.Parts"/>, ou -1.
    int Part,
    bool AccessoryOnly)
{
    /// <summary>Distância até a camada mais externa, a que aparece. Zero quando o tecido só existe dentro da pele.</summary>
    public double Outer { get; init; } = double.NaN;
}

public sealed record Quantiles(double P10, double P50, double P75, double P90);

public sealed record RegionReport
{
    public required int Samples { get; init; }
    public required double Area { get; init; }
    /// <summary>Fração com roupa, para fora ou para dentro da pele.</summary>
    public required double Covered { get; init; }
    /// <summary>Parte de <see cref="Covered"/> em que a roupa está dentro da pele.</summary>
    public required double Embedded { get; init; }
    public required double AccessoryOnly { get; init; }
    /// <summary>Opacidade vista de fora. Os dois valores diferem quando há material desconhecido.</summary>
    public required double OpacityLow { get; init; }
    public required double OpacityHigh { get; init; }
    /// <summary>Erro-padrão amostral de <see cref="Covered"/>.</summary>
    public required double CoveredError { get; init; }
    /// <summary>Folga medida somente em pele coberta. Nulo quando não há pele coberta.</summary>
    public Quantiles? Clearance { get; init; }
    public double? Alignment { get; init; }
    /// <summary>Distância da pele até a camada visível. Conta como zero o tecido que afundou na pele.</summary>
    public Quantiles? Outer { get; init; }
}

/// <summary>Cobertura de quem olha numa direção, só para a pele que o próprio corpo não esconde.</summary>
public sealed record ViewReport(int VisibleSamples, double Covered);

public sealed record AnatomyReport
{
    public required string EngineVersion { get; init; }
    public required string GarmentId { get; init; }
    public required string BodyId { get; init; }
    public required RegionReport Total { get; init; }
    public required IReadOnlyDictionary<BodyRegion, RegionReport> Regions { get; init; }
    public required IReadOnlyDictionary<BodyRegion, ViewReport> FrontView { get; init; }
    public required IReadOnlyDictionary<BodyRegion, ViewReport> BackView { get; init; }
    public required ShapeDescriptors Shape { get; init; }
    /// <summary>Menor e maior altura do tecido. Nulo quando não há superfície.</summary>
    public (double Bottom, double Top)? Extent { get; init; }
    /// <summary>Fração da pele mais próxima de cada parte, entre a pele com roupa.</summary>
    public required IReadOnlyList<PartShare> Parts { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}

public sealed record PartShare(string Name, PartRole Role, double Share);

/// <summary>Características de forma, sem vocabulário de roupa.</summary>
public sealed record ShapeDescriptors
{
    /// <summary>Entre as pernas, fração da pele vestida em que há tecido antes da outra perna. Nulo sem amostra suficiente.</summary>
    public double? FabricBetweenThighs { get; init; }
    public required int ThighPairsMeasured { get; init; }
    /// <summary>
    /// Fração da pele da virilha voltada para baixo que tem tecido logo abaixo. Separa peças fechadas por baixo das abertas
    /// mesmo quando são curtas demais para <see cref="FabricBetweenThighs"/>. Nulo sem amostra suficiente.
    /// </summary>
    public double? CrotchClosed { get; init; }
    /// <summary>Quanto o tecido envolve a perna na altura do joelho: o menor valor entre frente e costas.</summary>
    public double? KneeWrap { get; init; }
    /// <summary>O mesmo no alto da coxa, logo abaixo do glúteo.</summary>
    public double? MidThighWrap { get; init; }
    /// <summary>Cobertura, por trás, da dobra inferior do glúteo.</summary>
    public double? GluteFold { get; init; }
    /// <summary>Altura da maior faixa contínua de barriga à mostra, em unidades do jogo.</summary>
    public double? MidriffGap { get; init; }
    /// <summary>Cobertura por faixa de altura do tronco e das pernas.</summary>
    public required IReadOnlyList<HeightBand> Torso { get; init; }
    public required IReadOnlyList<HeightBand> Legs { get; init; }
    /// <summary>Cada perna em separado, de baixo para cima. O lado é o sinal de X no corpo.</summary>
    public IReadOnlyList<LegBand> LegSides { get; init; } = [];
    /// <summary>Cobertura das costas do quadril e da coxa, em faixas finas, para achar a barra.</summary>
    public IReadOnlyList<HeightBand> BackHem { get; init; } = [];
    /// <summary>Altura até onde um tecido único passa na frente das duas pernas, como uma saia. Nulo quando não há.</summary>
    public double? CurtainFront { get; init; }
    /// <summary>O mesmo por trás.</summary>
    public double? CurtainBack { get; init; }
    /// <summary>
    /// Olhando do chão para cima, na frente e no meio das pernas: altura do trecho em que há um vão aberto entre o tecido de
    /// fora e o que está por dentro. Uma saia abre esse vão mesmo com outra peça por baixo. Um gancho o fecha.
    /// </summary>
    public double OpenBelowFront { get; init; }
    /// <summary>O mesmo por trás.</summary>
    public double OpenBelowBack { get; init; }
    /// <summary>
    /// Quanto da ponta do busto tem tecido na frente, no lado mais descoberto. É o que separa decote de busto de fora.
    /// Nulo num corpo sem busto marcado.
    /// </summary>
    public double? BustPeak { get; init; }
    /// <summary>Por trás, quanto do meio das nádegas tem tecido, sem contar os lados nem a faixa central. Nulo sem corpo marcado.</summary>
    public double? CheekCover { get; init; }
    /// <summary>Relevo do próprio tecido, sem depender do corpo: quanto a curva do glúteo avança em relação ao alto da coxa.</summary>
    public double? GluteBulge { get; init; }
    /// <summary>Profundidade do vinco entre os glúteos no tecido.</summary>
    public double? GluteCleft { get; init; }
    /// <summary>Quanto o tecido recua embaixo do busto.</summary>
    public double? BustUndercut { get; init; }
    /// <summary>Quanto o tecido recua entre os seios.</summary>
    public double? BustValley { get; init; }
}

/// <param name="Side">-1 ou 1.</param>
/// <param name="Outer">Mediana da distância até a camada visível.</param>
public sealed record LegBand(int Side, double Bottom, double Top, double Covered, double? Outer);

/// <summary>Faixa horizontal do corpo. Valores nulos quando a faixa não tem amostra suficiente daquele lado.</summary>
public sealed record HeightBand(double Bottom, double Top, double? Front, double? Back, double? Sides);
