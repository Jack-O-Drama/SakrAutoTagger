using Sakr.Classification;
using static Sakr.Words.Language;

namespace Sakr.Project;

/// <summary>Quanto vale a pena olhar cada sugestão de perto.</summary>
public enum Trust
{
    /// <summary>Nenhuma regra ficou perto do limite, e o gerador não levantou dúvida. É só o mais provável: em mods novos ainda erra.</summary>
    Likely,
    /// <summary>A peça não cobre nada que o SAKR descreva.</summary>
    Nothing,
    /// <summary>Tem palpite, dúvida ou corpo que não combina.</summary>
    Doubtful,
    /// <summary>O gerador não soube dizer. Não dá para conferir uma resposta que não existe.</summary>
    Unknown,
}

public static class ReviewBatch
{
    /// <summary>
    /// Nas 102 roupas de desenvolvimento, as de <see cref="Trust.Likely"/> saíram iguais à marcação em 29 de 30, contando as 8 de
    /// corpo diferente, que aqui ficam de fora por cautela. As demais, em 50 de 72. São roupas que ajudaram a criar as regras,
    /// então em mods novos o acerto deve ser menor: a conferência continua sendo pelas fotos. A T16 confirmou isso com o sutiã
    /// bikini, sugerido para mochila, cachecol, maiô e camiseta curta em mods que o gerador nunca tinha visto.
    /// </summary>
    public static Trust Of(GarmentAnalysis analysis) => analysis.Suggestions switch
    {
        { Outcome: Outcome.Undetermined } => Trust.Unknown,
        { Doubts.Count: > 0 } => Trust.Doubtful,
        _ when analysis.Inside > .1 => Trust.Doubtful,
        { Outcome: Outcome.NotApplicable } => Trust.Nothing,
        var set => set.Suggestions.Any(s => Caution(s) is not null) ? Trust.Doubtful : Trust.Likely,
    };

    /// <summary>Por que desconfiar desta keyword, numa frase curta. Nulo quando não há motivo conhecido.</summary>
    public static string? Caution(Suggestion suggestion) => suggestion.Keyword.Name == "braBikini" ? L("Confira: pode ser alça, cachecol ou blusa curta", "Check it: it may be a strap, a scarf or a short top")
        : KeywordText.IsGuess(suggestion) ? L($"{KeywordText.Group(suggestion.Keyword.Group)} {KeywordText.Name(suggestion.Keyword)} é palpite", $"{KeywordText.Group(suggestion.Keyword.Group)} {KeywordText.Name(suggestion.Keyword)} is a guess") : null;

    /// <param name="Suggestion">A sugestão de todas as roupas da página. Nulo quando a página mistura sugestões raras.</param>
    public sealed record Page<T>(string? Suggestion, IReadOnlyList<T> Items);

    /// <summary>
    /// Junta as roupas de mesma sugestão, para a errada saltar aos olhos no meio das iguais. Sugestões com poucas roupas
    /// dividem páginas, em vez de deixar quase tudo vazio.
    /// </summary>
    /// <param name="items">Na ordem em que devem aparecer dentro de cada sugestão.</param>
    /// <param name="fewest">Com menos roupas do que isto, a sugestão não ganha página própria.</param>
    public static IReadOnlyList<Page<T>> Pages<T>(IEnumerable<T> items, Func<T, string> suggestion, int size = 10, int fewest = 5)
    {
        var groups = items.GroupBy(suggestion).ToLookup(group => group.Count() >= fewest);
        return [.. groups[true].OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).SelectMany(group => group.Chunk(size).Select(chunk => new Page<T>(group.Key, chunk))),
            .. groups[false].OrderBy(group => group.Key, StringComparer.Ordinal).SelectMany(group => group).Chunk(size).Select(chunk => new Page<T>(null, chunk))];
    }
}
