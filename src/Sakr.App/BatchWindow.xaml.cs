using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Sakr.Project;
using static Sakr.Words.Language;

namespace Sakr.App;

/// <summary>Uma roupa na página: a foto, a sugestão e se ela entra na aprovação.</summary>
public sealed class TileView(GarmentRow row) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _in = true;

    public GarmentRow Row { get; } = row;
    public string Title => Row.Title;
    public string Suggestion => Row.Summary;
    public ImageSource? Photo { get; private set; }
    public string Waiting { get; private set; } = L("Preparando a foto…", "Preparing the picture…");
    /// <summary>A foto já apareceu, ou já se sabe que não vem.</summary>
    public bool IsReady { get; private set; }
    /// <summary>Ainda dá para decidir.</summary>
    public bool IsOpen => Row.Decision is null;
    public bool IsIn
    {
        get => _in;
        set { if (_in == value) return; _in = value; Tell(nameof(IsIn), nameof(Note), nameof(IsWarning)); }
    }
    private IReadOnlyList<string> Warnings => Row.Analysis is not { } analysis ? [] :
        [.. analysis.Suggestions.Doubts.Select(doubt => KeywordText.Readable(Engine(doubt))), .. analysis.Suggestions.Suggestions.Select(ReviewBatch.Caution).OfType<string>()];
    public bool IsWarning => !IsIn || Warnings.Count > 0;
    public string Note => !IsOpen ? L("Aprovada", "Approved") : !IsIn ? L("Fica para depois", "Left for later") : Warnings is [var first, ..] ? FirstSentence(first) : Row.Garment.Mod is { Length: > 0 } mod ? mod : Row.Plugin;
    /// O resto da explicação fica no balão: embaixo da foto só cabe uma linha.
    private static string FirstSentence(string text) => text.IndexOf(". ", StringComparison.Ordinal) is > 0 and var end ? text[..end] : text.TrimEnd('.');
    public string Help => string.Join("\n", new[] { Title, Suggestion }.Concat(Warnings).Append($"{Row.Plugin}{(Row.Garment.Mod.Length > 0 ? L(", em ", ", in ") + Row.Garment.Mod : "")}"));

    public void Show(ImageSource? photo)
    {
        (Photo, Waiting, IsReady) = (photo, photo is null ? L("Sem foto", "No picture") : "", true);
        Tell(nameof(Photo), nameof(Waiting));
        // O que não dá para ver não dá para aprovar aqui.
        if (photo is null) IsIn = false;
    }

    private void Tell(params string[] names)
    {
        foreach (string name in names) PropertyChanged?.Invoke(this, new(name));
    }
}

/// <summary>
/// Conferência de várias roupas por vez: fotos de roupas com a mesma sugestão, lado a lado. A pessoa tira as erradas e aprova
/// as outras. Nada é aprovado sem ter aparecido na tela.
/// </summary>
public partial class BatchWindow : Window
{
    private readonly IReadOnlyList<GarmentRow> _rows;
    private readonly PhotoStudio _studio;
    private readonly Func<IReadOnlyList<GarmentRow>, bool> _approve;
    private readonly Func<bool> _undo;
    /// As que a pessoa tirou. Elas esperam na tela principal, e não voltam aqui.
    private readonly HashSet<GarmentRow> _left = [];
    private readonly Stack<(int Page, GarmentRow[] Left)> _approved = [];
    private IReadOnlyList<ReviewBatch.Page<GarmentRow>> _pages = [];
    private TileView[] _tiles = [];
    private Trust _part;
    private int _page;

    internal IReadOnlyList<TileView> Shown => _tiles;
    internal int PageCount => _pages.Count;

    /// <param name="rows">Na ordem da lista principal.</param>
    /// <param name="approve">Grava a aprovação. Falso quando não deu.</param>
    internal BatchWindow(IReadOnlyList<GarmentRow> rows, PhotoStudio studio, Func<IReadOnlyList<GarmentRow>, bool> approve, Func<bool> undo)
    {
        (_rows, _studio, _approve, _undo) = (rows, studio, approve, undo);
        InitializeComponent();
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Count();
        // A primeira parte que tiver alguma coisa.
        (Waiting(Trust.Likely).Any() ? Likely : Waiting(Trust.Nothing).Any() ? Nothing : Doubtful).IsChecked = true;
    }

    private IEnumerable<GarmentRow> Waiting(Trust part) => _rows.Where(row => row.Decision is null && row.Analysis is not null && !_left.Contains(row) && ReviewBatch.Of(row.Analysis) == part);

    private void Count()
    {
        Likely.Content = L($"Mais prováveis ({Waiting(Trust.Likely).Count()})", $"Most likely ({Waiting(Trust.Likely).Count()})");
        Nothing.Content = L($"Nada para marcar ({Waiting(Trust.Nothing).Count()})", $"Nothing to tag ({Waiting(Trust.Nothing).Count()})");
        Doubtful.Content = L($"Com dúvida ({Waiting(Trust.Doubtful).Count()})", $"Doubtful ({Waiting(Trust.Doubtful).Count()})");
    }

    /// <summary>Muda de página sem decidir nada.</summary>
    internal void Skip() => Turn(1);

    private void OnPart(object sender, RoutedEventArgs e) => Open(sender == Likely ? Trust.Likely : sender == Nothing ? Trust.Nothing : Trust.Doubtful);

    internal void Open(Trust part)
    {
        (_part, _page) = (part, 0);
        _approved.Clear();
        _pages = ReviewBatch.Pages(Waiting(part), row => row.Summary);
        ShowPage();
    }

    private void ShowPage()
    {
        bool over = _page >= _pages.Count;
        _tiles = over ? [] : [.. _pages[_page].Items.Select(row => new TileView(row) { IsIn = !_left.Contains(row) })];
        foreach (var tile in _tiles) tile.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TileView.IsIn)) ShowActions(); };
        Tiles.ItemsSource = _tiles;
        // Esta, as duas seguintes e a anterior.
        _studio.Prepare([.. new[] { _page, _page + 1, _page + 2, _page - 1 }.Where(i => i >= 0 && i < _pages.Count).SelectMany(i => _pages[i].Items).Distinct()]);
        foreach (var tile in _tiles) _ = LoadAsync(tile);

        Finished.Visibility = over ? Visibility.Visible : Visibility.Collapsed;
        if (over)
        {
            (Heading.Text, Explanation.Text) = (L("Acabou esta parte", "This part is done"), "");
            int unknown = _rows.Count(row => row.Decision is null && (row.Analysis is null || ReviewBatch.Of(row.Analysis) == Trust.Unknown));
            string[] notes = [_left.Count > 0 ? L($"{Amount(_left.Count)} que você tirou {(_left.Count == 1 ? "espera" : "esperam")} na tela principal, no filtro “Por conferir”.", $"{Amount(_left.Count)} you took out {(_left.Count == 1 ? "is" : "are")} waiting in the main window, under “To review”.") : "",
                unknown > 0 ? L($"{Amount(unknown)} sem sugestão também {(unknown == 1 ? "precisa" : "precisam")} ser {(unknown == 1 ? "marcada" : "marcadas")} lá, uma por uma.", $"{Amount(unknown)} without a suggestion also {(unknown == 1 ? "needs" : "need")} to be tagged there, one by one.") : "",
                Waiting(Trust.Likely).Any() || Waiting(Trust.Nothing).Any() || Waiting(Trust.Doubtful).Any() ? L("Escolha outra parte ali em cima para continuar.", "Pick another part above to go on.") : L("Não falta mais nada aqui.", "Nothing left here.")];
            Finished.Text = string.Join(" ", notes.Where(note => note.Length > 0));
        }
        else
        {
            var page = _pages[_page];
            Heading.Text = page.Suggestion ?? L("Sugestões variadas", "Mixed suggestions");
            Explanation.Text = (page.Suggestion is null ? L("Cada roupa tem a sua sugestão, escrita embaixo da foto. ", "Each outfit has its own suggestion, written under the picture. ") : _part switch
            {
                Trust.Nothing => L("O gerador acha que estas peças não cobrem nada que o SAKR descreva. ", "The program thinks these pieces cover nothing that SAKR describes. "),
                _ => L("Todas com a mesma sugestão. ", "All with the same suggestion. "),
            }) + L("Clique nas que estiverem erradas para tirar e aprove as outras.", "Click the wrong ones to take them out, then approve the rest.");
        }
        Count();
        ShowActions();
        // Os blocos antigos saíram da tela, e o teclado não pode ir junto com eles.
        Focus();
    }

    private static string Amount(int count) => count == 1 ? L("1 roupa", "1 outfit") : L($"{count} roupas", $"{count} outfits");

    private void ShowActions()
    {
        bool over = _page >= _pages.Count;
        int chosen = _tiles.Count(tile => tile.IsOpen && tile.IsIn);
        ApproveButton.IsEnabled = !over && _tiles.All(tile => tile.IsReady);
        ApproveButton.Content = !over && !ApproveButton.IsEnabled ? L("Preparando as fotos…", "Preparing the pictures…") : chosen > 0 ? L($"Aprovar {Amount(chosen)} e continuar", $"Approve {Amount(chosen)} and go on") : L("Continuar", "Go on");
        SkipButton.IsEnabled = !over;
        BackButton.IsEnabled = _page > 0;
        UndoButton.IsEnabled = _approved.Count > 0;
        Outcome.Text = over ? "" : L($"Página {_page + 1} de {_pages.Count}", $"Page {_page + 1} of {_pages.Count}");
    }

    private async Task LoadAsync(TileView tile)
    {
        tile.Show(await _studio.Of(tile.Row));
        ShowActions();
    }

    private void OnApprove(object sender, RoutedEventArgs e) => Approve();

    internal void Approve()
    {
        if (_page >= _pages.Count || !_tiles.All(tile => tile.IsReady)) return;
        GarmentRow[] chosen = [.. _tiles.Where(tile => tile.IsOpen && tile.IsIn).Select(tile => tile.Row)], left = [.. _tiles.Where(tile => tile.IsOpen && !tile.IsIn && _left.Add(tile.Row)).Select(tile => tile.Row)];
        if (chosen.Length > 0)
        {
            if (!_approve(chosen)) { _left.ExceptWith(left); return; }
            _left.ExceptWith(chosen);
            _approved.Push((_page, left));
        }
        _page++;
        ShowPage();
    }

    private void OnSkip(object sender, RoutedEventArgs e) => Turn(1);
    private void OnBack(object sender, RoutedEventArgs e) => Turn(-1);

    private void Turn(int pages)
    {
        if (_page + pages < 0 || _page + pages > _pages.Count) return;
        _page += pages;
        ShowPage();
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Undo();

    internal void Undo()
    {
        if (_approved.Count == 0 || !_undo()) return;
        var (page, left) = _approved.Pop();
        _left.ExceptWith(left);
        _page = page;
        ShowPage();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        // Enter segurado aprovaria páginas que ninguém viu.
        if (e.IsRepeat && e.Key == Key.Enter) { e.Handled = true; return; }
        switch (e.Key)
        {
            // Com o teclado em outro botão, Enter aperta aquele botão.
            case Key.Enter when Keyboard.FocusedElement is not Button button || button == ApproveButton: Approve(); break;
            case Key.PageDown: Turn(1); break;
            case Key.PageUp: Turn(-1); break;
            case Key.Z when Keyboard.Modifiers == ModifierKeys.Control: Undo(); break;
            case Key.Escape: Close(); break;
            default: return;
        }
        e.Handled = true;
    }
}
