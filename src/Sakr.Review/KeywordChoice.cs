using Sakr.Classification;

namespace Sakr.Review;

/// <summary>
/// Keywords escolhidas para uma roupa. Imutável, e só representa escolhas que o SAKR entende: uma base por grupo, e tag só
/// com a base do mesmo grupo. Sem a base, o SAKR ignora a tag e a personagem conta como nua ali.
/// </summary>
public sealed class KeywordChoice : IEquatable<KeywordChoice>
{
    public static KeywordChoice None { get; } = new([]);

    /// <summary>Na ordem do catálogo, para a mesma escolha ter sempre o mesmo texto.</summary>
    public IReadOnlyList<SakrKeyword> Keywords { get; }
    public IEnumerable<string> Names => Keywords.Select(keyword => keyword.Name);
    /// <summary>A nota muda de um SAKR para o outro, porque cada um faz a sua conta.</summary>
    public SakrScore ScoreIn(SakrVersion version) => version == SakrVersion.Redux ? ReduxRating.Of(this) : SakrRating.Of(Names);

    private KeywordChoice(IEnumerable<SakrKeyword> keywords)
    {
        var chosen = keywords.ToHashSet();
        Keywords = [.. SakrCatalog.All.Where(chosen.Contains)];
    }

    /// <exception cref="ArgumentException">Há duas bases num grupo ou uma tag sem base.</exception>
    public static KeywordChoice Of(IEnumerable<string> names)
    {
        var choice = new KeywordChoice(names.Select(SakrCatalog.Named));
        foreach (var group in choice.Keywords.GroupBy(keyword => keyword.Group))
            if (group.Count(keyword => keyword.IsBase) is var bases && bases != 1)
                throw new ArgumentException(bases == 0 ? $"{group.First().Name} está sem a base do grupo." : $"Duas bases no mesmo grupo: {string.Join(", ", group.Where(k => k.IsBase).Select(k => k.Name))}.");
        return choice;
    }

    public bool Has(SakrKeyword keyword) => Keywords.Contains(keyword);
    public bool HasBase(SakrGroup group) => Keywords.Any(keyword => keyword.Group == group && keyword.IsBase);

    /// <summary>Uma tag só pode ser marcada com a base do grupo.</summary>
    public bool CanToggle(SakrKeyword keyword) => keyword.IsBase || HasBase(keyword.Group);

    /// <summary>Marca ou desmarca. Trocar a base mantém as tags do grupo. Tirar a base leva as tags junto.</summary>
    public KeywordChoice Toggle(SakrKeyword keyword)
    {
        if (!CanToggle(keyword)) return this;
        bool remove = Has(keyword);
        var others = Keywords.Where(k => k != keyword && !(keyword.IsBase && k.Group == keyword.Group && (remove || k.IsBase)));
        return new(remove ? others : others.Append(keyword));
    }

    public bool Equals(KeywordChoice? other) => other is not null && Keywords.SequenceEqual(other.Keywords);
    public override bool Equals(object? obj) => Equals(obj as KeywordChoice);
    public override int GetHashCode() => Keywords.Aggregate(17, (hash, keyword) => HashCode.Combine(hash, keyword));
    public override string ToString() => string.Join(", ", Names);
}
