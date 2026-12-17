using Anatomy.Contracts;

namespace Sakr.Classification;

/// <summary>O que se sabe da peça além das medidas. Tudo opcional: o classificador precisa funcionar só com o relatório.</summary>
public sealed record GarmentFacts
{
    /// <summary>Nome ou EditorID. Só desempata entre opções que a geometria já permite.</summary>
    public string? Name { get; init; }
    /// <summary>Altura de salto declarada pelo mod, em unidades do jogo.</summary>
    public double? HeelHeight { get; init; }
}

public enum EvidenceLevel
{
    /// <summary>Medida perto do limite da regra, ou regra que falha com frequência.</summary>
    Weak,
    /// <summary>Medida longe do limite.</summary>
    Moderate,
    /// <summary>Reservado a regras com precisão comprovada em peças reservadas. Nenhuma tem isso ainda.</summary>
    Strong,
}

/// <param name="Text">Frase pronta para a tela de revisão.</param>
/// <param name="Measured">Valor medido e limite usado, quando a evidência é uma medida.</param>
public sealed record Evidence(string Text, (double Value, double Limit)? Measured = null);

public sealed record Suggestion(SakrKeyword Keyword, EvidenceLevel Level, IReadOnlyList<Evidence> For);

public enum Outcome
{
    Suggested,
    /// <summary>Não cobre nada que o SAKR descreva.</summary>
    NotApplicable,
    /// <summary>Há roupa numa região relevante, mas nenhuma regra se aplica com segurança.</summary>
    Undetermined,
}

public sealed record SuggestionSet
{
    public required string ClassifierVersion { get; init; }
    public required string EngineVersion { get; init; }
    public required Outcome Outcome { get; init; }
    public required IReadOnlyList<Suggestion> Suggestions { get; init; }
    /// <summary>O que pode estar errado, para quem revisa.</summary>
    public required IReadOnlyList<string> Doubts { get; init; }
    public SakrScore Score => SakrRating.Of(Suggestions.Select(s => s.Keyword.Name));
}
