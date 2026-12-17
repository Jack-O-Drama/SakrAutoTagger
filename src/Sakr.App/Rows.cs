using System.ComponentModel;
using System.Globalization;
using Sakr.Classification;
using Sakr.Project;
using Sakr.Review;
using static Sakr.Words.Language;

namespace Sakr.App;

public enum RowState
{
    /// <summary>Ninguém conferiu.</summary>
    Pending,
    /// <summary>Alguém mudou, mas não aprovou.</summary>
    Edited,
    /// <summary>Aprovada, só que a roupa mudou depois.</summary>
    Changed,
    Approved,
}

/// <summary>Uma linha da lista: a roupa, o que o gerador sugeriu e o que a pessoa decidiu.</summary>
public sealed class GarmentRow(GarmentEntry garment, FingerprintMemo memo) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public GarmentEntry Garment { get; } = garment;
    public string Title => Garment.Name;
    public string Plugin => Garment.Plugin.Length > 0 ? Garment.Plugin : L("Sem dados do mod", "No mod data");
    public GarmentAnalysis? Analysis { get; private set; }
    public string? Failure { get; private set; }
    public string Fingerprint { get; private set; } = "";
    public Decision? Decision { get; private set; }

    /// <summary>Onde esta roupa discorda de outra, na mesma peça. Vazio quando não discorda ou quando a pessoa disse que está certo.</summary>
    public IReadOnlyList<Contradiction> Contradictions { get; internal set; } = [];
    /// <summary>As ainda por conferir mostram o aviso, mas não contam: a pessoa nem passou por elas.</summary>
    public bool Contradicts => Contradictions.Count > 0 && State == RowState.Approved;

    public bool IsReady => Analysis is not null || Failure is not null;
    /// <summary>A sugestão como escolha. O classificador nunca sugere uma combinação inválida, e um teste garante isso.</summary>
    public KeywordChoice Suggested { get; private set; } = KeywordChoice.None;
    public KeywordChoice Choice => Decision?.Choice ?? Suggested;

    public RowState State => Decision switch
    {
        null => RowState.Pending,
        { Status: ReviewStatus.Edited } => RowState.Edited,
        _ when Fingerprint.Length > 0 && !StillApplies(Decision) => RowState.Changed,
        _ => RowState.Approved,
    };

    /// Com outra textura na mesma forma, a decisão vale se o gerador continua vendo o que via quando a pessoa decidiu.
    private bool StillApplies(Decision decision) => memo.Compare(decision.Fingerprint, Fingerprint) switch
    {
        SameGarment.Yes => true,
        SameGarment.SameShape => Suggested.Names.ToHashSet().SetEquals(decision.Suggested),
        _ => false,
    };

    public string Mark => State switch { RowState.Approved => "✓", RowState.Edited => L("Mudada", "Changed"), RowState.Changed => L("Conferir de novo", "Review again"), _ => "" };
    public string Summary => Decision is not null ? KeywordText.Summary(Decision.Choice.Keywords)
        : Analysis is not null ? KeywordText.Summary(Analysis.Suggestions) : Failure is not null ? L("Não deu para analisar", "Could not be analyzed") : L("Na fila", "In line");

    public void Finish(AnalysisQueue.Finished finished)
    {
        (Analysis, Failure, Fingerprint) = (finished.Analysis, finished.Failure, finished.Fingerprint);
        Suggested = Analysis is null ? KeywordChoice.None : KeywordChoice.Of(Analysis.Suggestions.Suggestions.Select(s => s.Keyword.Name));
        Changed();
    }

    public void Decide(Decision? decision)
    {
        Decision = decision is { Status: ReviewStatus.Reopened } ? null : decision;
        Changed();
    }

    private void Changed()
    {
        foreach (string property in new[] { nameof(Summary), nameof(State), nameof(Mark) }) PropertyChanged?.Invoke(this, new(property));
    }

    public bool Matches(string text) => text.Length == 0
        || new[] { Garment.Name, Garment.EditorId, Garment.Mod, Garment.Plugin, Garment.Author, Garment.Code, Summary }.Any(value =>
            CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
}

/// <summary>Um grupo do SAKR no painel da direita, com as opções que podem ser clicadas.</summary>
public sealed class GroupView : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public SakrGroup Group { get; }
    public string Title => KeywordText.Group(Group);
    public IReadOnlyList<ChipView> Bases { get; }
    public IReadOnlyList<ChipView> Tags { get; }
    /// <summary>Por que o gerador sugeriu, uma linha por keyword.</summary>
    public IReadOnlyList<string> Reasons { get; }
    /// <summary>Aberto porque tem algo escolhido ou sugerido, ou porque a pessoa abriu.</summary>
    public bool IsOpen { get; private set; }
    public bool IsClosed => !IsOpen;

    public GroupView(SakrGroup group, SuggestionSet? set)
    {
        Group = group;
        var suggestions = set?.Suggestions.Where(s => s.Keyword.Group == group).ToArray() ?? [];
        var chips = SakrCatalog.All.Where(k => k.Group == group).Select(k => new ChipView(k, suggestions.FirstOrDefault(s => s.Keyword == k))).ToArray();
        (Bases, Tags) = ([.. chips.Where(c => c.Keyword.IsBase)], [.. chips.Where(c => !c.Keyword.IsBase)]);
        Reasons = [.. suggestions.OrderByDescending(s => s.Keyword.IsBase).Select(s =>
            $"{KeywordText.Name(s.Keyword)}{(KeywordText.IsGuess(s) ? L(" (palpite)", " (guess)") : "")}: {LowerFirst(string.Join(". ", s.For.Select(e => Engine(e.Text))))}.")];
        IsOpen = suggestions.Length > 0;
    }

    /// Depois de dois-pontos. Siglas ficam como estão.
    private static string LowerFirst(string text) => text.Length > 1 && (char.IsLower(text[1]) || text[1] == ' ') ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    public void Open()
    {
        IsOpen = true;
        PropertyChanged?.Invoke(this, new(nameof(IsOpen)));
        PropertyChanged?.Invoke(this, new(nameof(IsClosed)));
    }

    public void Show(KeywordChoice choice)
    {
        foreach (var chip in Bases.Concat(Tags)) chip.Show(choice);
        if (!IsOpen && choice.HasBase(Group)) Open();
    }
}

/// <summary>Uma keyword clicável.</summary>
public sealed class ChipView(SakrKeyword keyword, Suggestion? suggestion) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public SakrKeyword Keyword { get; } = keyword;
    public string Name => KeywordText.Name(Keyword);
    public string FullName => $"{KeywordText.Group(Keyword.Group)} {Name}";
    public bool IsChosen { get; private set; }
    public bool IsAllowed { get; private set; } = true;
    public bool IsGuess { get; } = suggestion is not null && KeywordText.IsGuess(suggestion);
    public string Help { get; } = string.Join("\n", new[] { KeywordText.Meaning(keyword), keyword.EditorId }.Concat(
        suggestion?.For.Where(e => e.Measured is not null).Select(e => L($"{e.Text}: medida {e.Measured!.Value.Value:0.##}, limite {e.Measured.Value.Limit:0.##}", $"{Engine(e.Text)}: measured {e.Measured.Value.Value:0.##}, limit {e.Measured.Value.Limit:0.##}")) ?? []));

    public void Show(KeywordChoice choice)
    {
        (IsChosen, IsAllowed) = (choice.Has(Keyword), choice.CanToggle(Keyword));
        // Avisa sempre: o botão se marca sozinho no clique e precisa voltar se a escolha não mudou.
        PropertyChanged?.Invoke(this, new(nameof(IsChosen)));
        PropertyChanged?.Invoke(this, new(nameof(IsAllowed)));
    }
}
