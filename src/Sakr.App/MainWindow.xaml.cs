using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
using Anatomy.GameData;
using Sakr.Classification;
using Sakr.Mods;
using Sakr.Project;
using Sakr.Review;
using Sakr.Scene;
using static Sakr.Words.Language;

namespace Sakr.App;

public partial class MainWindow : Window
{
    private readonly string? _firstFolder;
    private IGarmentSource? _source;
    private FingerprintMemo? _memo;
    private Analyzer? _analyzer;
    private AnalysisQueue? _queue;
    private AnalysisCache? _cache;
    private Dictionary<string, GarmentRow> _rows = [];
    private Dictionary<string, GarmentRow> _byKey = [];
    private ReviewJournal? _journal;
    private string _journalProblem = "";
    private AcceptedContradictions? _accepted;
    /// Cada SAKR tem a sua conta da nota. A escolha é feita na primeira abertura, no começo da lista ou em Gerar patch.
    private SakrVersion _sakr;
    private ICollectionView? _view;
    private IReadOnlySet<GarmentRow>? _only;
    private int _done;
    /// Resultados que chegaram das threads de trabalho e ainda não foram para a tela.
    private readonly System.Collections.Concurrent.ConcurrentQueue<AnalysisQueue.Finished> _arrived = new();
    private readonly System.Windows.Threading.DispatcherTimer _delivery = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
    /// <summary>Maior tempo gasto de uma vez só para pôr resultados na tela. O autoteste lê.</summary>
    internal TimeSpan WorstDelivery { get; private set; }

    /// <summary>A roupa escolhida terminou de aparecer no 3D.</summary>
    internal event Action<GarmentRow>? Displayed;
    internal IReadOnlyCollection<GarmentRow> Rows => _rows.Values;
    internal int Done => _done;
    internal Analyzer? Analyzer => _analyzer;
    internal IGarmentSource? Source => _source;
    private GarmentRow? Selected => Garments.SelectedItem as GarmentRow;

    public MainWindow(string? folder)
    {
        _firstFolder = folder;
        InitializeComponent();
        Viewport.Ready += name => Adapter.Text = name;
        Viewport.Failed += message => Notice(message);
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        _delivery.Tick += (_, _) => Deliver();
        Loaded += OnLoaded;
        Closed += (_, _) => { _queue?.Dispose(); _memo?.Save(); _journal?.Dispose(); };
    }

    /// A versão em uso, no título, no começo da lista e na cor do programa. Avisa quando o jogo usa a outra.
    internal async void ShowSakr()
    {
        _sakr = Settings.Load().Sakr ?? SakrVersion.Original;
        string name = Sakr.Export.SakrEdition.Title(_sakr), inside = Sakr.Export.SakrEdition.Label(_sakr);
        (Title, SakrName.Text, WelcomeSakr.Text) = ($"{name} - SAKR Auto Tagger", name, L($"Patches para o {inside}", $"Patches for {inside}"));
        System.Windows.Automation.AutomationProperties.SetName(SakrButton, L($"Em uso: {name}. Trocar", $"In use: {name}. Change"));
        if (Selected is { } row) ShowReview(row);

        string? mods = (_source as ModGarments)?.Catalog.Instance.Mods ?? Settings.Load().ModsFolder;
        var (asked, installed) = (_sakr, await Task.Run(() => Sakr.Export.ModsFolder.FindSakr(mods)));
        // A pessoa pode ter trocado enquanto a pasta era lida.
        if (asked != _sakr) return;
        bool other = installed is [var only] && only != _sakr;
        SakrOther.Text = other ? L($"No seu jogo está ligado o {Sakr.Export.SakrEdition.Label(installed[0])}.", $"Your game has {Sakr.Export.SakrEdition.Label(installed[0])} enabled.") : "";
        SakrOther.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnChangeSakr(object sender, RoutedEventArgs e)
    {
        string? mods = (_source as ModGarments)?.Catalog.Instance.Mods ?? Settings.Load().ModsFolder;
        new SakrWindow(Sakr.Export.ModsFolder.FindSakr(mods), _sakr) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false }.ShowDialog();
        ShowSakr();
        // As teclas da revisão voltam a valer sem outro clique.
        if (Selected is not null) FocusSelected();
    }

    /// As janelas leem o idioma quando nascem. Abrir de novo é rápido, porque as análises estão guardadas.
    private void OnLanguage(object sender, RoutedEventArgs e) => App.SwitchLanguage(this, _firstFolder);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ShowSakr();
        // Só quem já abriu um pacote de roupas sabe o que é um. Para os outros, o botão só confundiria.
        OpenButton.Visibility = OpenOther.Visibility = _firstFolder is null && Settings.Load().LastFolder is null ? Visibility.Collapsed : Visibility.Visible;
        OpenModsButton.Focus();
        if (_firstFolder is { } folder) await OpenAsync(folder);
        else if (Settings.Load() is { OpensMods: true, Organizer: { } organizer, Profile: { } profile, Plugins: { Length: > 0 } plugins }) await ReopenModsAsync(organizer, profile, plugins);
    }

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("Escolha a pasta com as roupas", "Choose the folder with the outfits"), InitialDirectory = (_source as GarmentLibrary)?.Root ?? "" };
        if (dialog.ShowDialog(this) == true) await OpenAsync(dialog.FolderName);
    }

    private async void OnOpenMods(object sender, RoutedEventArgs e)
    {
        OpenJournal();
        var window = new ModsWindow([.. _journal?.Current.Where(d => d.Status != ReviewStatus.Reopened).Select(d => d.Garment.Split('|')[0]) ?? []], (_source as ModGarments)?.Catalog) { Owner = this };
        if (window.ShowDialog() == true && window.Catalog is { } catalog) await OpenModsAsync(catalog, window.Chosen);
    }

    internal static string MemoFile => Path.Combine(Settings.Home, "impressoes.json");
    private static string BodiesFolder => Path.Combine(Settings.Home, "referencia");

    internal Task OpenAsync(string folder) => OpenAsync(L("Abrindo…", "Opening…"), memo =>
    {
        var library = GarmentLibrary.Open(folder, memo);
        var analyzer = new Analyzer(library.Root);
        // Sem os corpos guardados, os mods só não poderão ser abertos depois que esta pasta sumir.
        try { PackageLegacy.KeepBodies(library.Root, BodiesFolder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (library, analyzer);
    }, settings => settings with { LastFolder = Path.GetFullPath(folder), OpensMods = false });

    /// <param name="plugins">Mods escolhidos.</param>
    internal async Task OpenModsAsync(ModCatalog catalog, IReadOnlyCollection<string> plugins)
    {
        if (!await HasBodiesAsync(catalog)) return;
        // O caderno de decisões é desta thread: o que a outra precisa vai copiado.
        OpenJournal();
        (string, string)[] decided = [.. _journal?.Current.Select(d => (d.Garment, d.Fingerprint)) ?? []];
        string? package = Settings.Load().LastFolder;
        await OpenAsync(L("Preparando as roupas…", "Preparing the outfits…"), memo =>
        {
            var analyzer = new Analyzer(BodiesFolder);
            if (package is not null) PackageLegacy.Translate(package, decided, memo, analyzer.Skin);
            return (catalog.Choose(plugins, memo), analyzer);
        }, settings => settings with { Organizer = catalog.Instance.Root, Profile = catalog.Profile, Plugins = [.. plugins], ModsFolder = catalog.Instance.Mods, OpensMods = true });
    }

    /// Sem os corpos de referência não há como medir. Na primeira vez, eles são montados do CBBE da própria pessoa.
    private async Task<bool> HasBodiesAsync(ModCatalog catalog)
    {
        string? package = Settings.Load().LastFolder;
        if (package is not null) await Task.Run(() => { try { PackageLegacy.KeepBodies(package, BodiesFolder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } });
        if (PackageLegacy.HasBodies(BodiesFolder)) return true;
        (OpenButton.IsEnabled, OpenModsButton.IsEnabled, OpenOther.IsEnabled, OpenOtherMods.IsEnabled) = (false, false, false, false);
        WelcomeNotice.Text = L("Primeira vez: preparando os corpos de medida a partir do seu CBBE…", "First time: building the measuring bodies from your CBBE…");
        try
        {
            for (string? chosen = null; ;)
            {
                string problem;
                try
                {
                    await Task.Run(() => ReferenceBodies.Build(chosen is null ? ReferenceBodies.Find(catalog.Instance, catalog.Profile) : ReferenceBodies.Find(chosen), BodiesFolder));
                    return true;
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { problem = Engine(e.Message); }
                WelcomeNotice.Text = L("Falta o CBBE para medir as roupas.", "CBBE is needed to measure the outfits.");
                var answer = MessageBox.Show(this, L($"{problem}\n\nO programa mede cada roupa sobre o corpo do CBBE, e usa os arquivos que vêm com ele para o BodySlide. Ele não precisa estar ligado: serve a pasta do mod ou a de um download já extraído.\n\nQuer mostrar onde ele está?", $"{problem}\n\nThe program measures each outfit on the CBBE body, using the BodySlide files that come with it. CBBE does not have to be enabled: the mod folder works, and so does an extracted download.\n\nDo you want to show where it is?"),
                    Title, MessageBoxButton.OKCancel, MessageBoxImage.Information);
                var dialog = new OpenFolderDialog { Title = L("Escolha a pasta do CBBE", "Choose the CBBE folder"), InitialDirectory = chosen ?? catalog.Instance.Mods };
                if (answer != MessageBoxResult.OK || dialog.ShowDialog(this) != true)
                {
                    WelcomeNotice.Text = L("As roupas não foram abertas, porque falta o CBBE. Instale o CBBE com os arquivos do BodySlide e abra os mods de novo.", "The outfits were not opened because CBBE is missing. Install CBBE with its BodySlide files and open the mods again.");
                    return false;
                }
                chosen = dialog.FolderName;
            }
        }
        finally { (OpenButton.IsEnabled, OpenModsButton.IsEnabled, OpenOther.IsEnabled, OpenOtherMods.IsEnabled) = (true, true, true, true); }
    }

    private async Task ReopenModsAsync(string organizer, string profile, string[] plugins)
    {
        (OpenButton.IsEnabled, OpenModsButton.IsEnabled) = (false, false);
        ModCatalog? catalog = null;
        try { catalog = await Task.Run(() => ModCatalog.Read(Mo2Instance.Open(organizer), profile, text => Dispatcher.BeginInvoke(() => { if (catalog is null) WelcomeNotice.Text = L($"{text}, no perfil {profile}…", $"{Engine(text)}, in profile {profile}…"); }))); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { WelcomeNotice.Text = L("Não consegui reabrir os mods da última vez. ", "I couldn't reopen the mods from last time. ") + Engine(e.Message); }
        finally { (OpenButton.IsEnabled, OpenModsButton.IsEnabled) = (true, true); }
        if (catalog is null) return;
        string[] present = [.. plugins.Intersect(catalog.Mods.Select(mod => mod.Plugin), StringComparer.OrdinalIgnoreCase)];
        if (present.Length == 0) WelcomeNotice.Text = L($"Os mods que você tinha aberto não estão mais ligados no perfil {profile}. Abra os mods de novo para escolher outros.", $"The mods you had open are no longer enabled in profile {profile}. Open the mods again to choose others.");
        else await OpenModsAsync(catalog, present);
    }

    /// <param name="read">Roda fora da thread da janela.</param>
    /// <param name="remember">O que gravar nas preferências quando der certo.</param>
    private async Task OpenAsync(string message, Func<FingerprintMemo, (IGarmentSource Source, Analyzer Analyzer)> read, Func<Settings, Settings> remember)
    {
        (OpenButton.IsEnabled, OpenModsButton.IsEnabled, OpenOther.IsEnabled, OpenOtherMods.IsEnabled) = (false, false, false, false);
        WelcomeNotice.Text = message;
        if (_source is not null) ProgressText.Text = message;
        try
        {
            var memo = _memo ??= await Task.Run(() => new FingerprintMemo(MemoFile));
            var (source, analyzer) = await Task.Run(() => read(memo));
            if (source.Garments.Count == 0) throw new InvalidDataException(L("Não há nenhuma roupa nos mods escolhidos.", "There are no outfits in the chosen mods."));
            // Fechar a fila antiga espera a roupa em andamento: fora da thread da janela, para ela não travar.
            if (_queue is { } old) { _queue = null; await Task.Run(old.Dispose); }
            _arrived.Clear();
            (_source, _analyzer, _done) = (source, analyzer, 0);
            OpenJournal();
            _rows = source.Garments.ToDictionary(g => g.Code, g => new GarmentRow(g, memo));
            _byKey = _rows.Values.GroupBy(row => row.Garment.Key).ToDictionary(group => group.Key, group => group.First());
            foreach (var row in _byKey.Values) row.Decide(_journal?.Find(row.Garment.Key));
            var rows = source.Garments.Select(g => _rows[g.Code]).ToList();
            _view = new ListCollectionView(rows) { Filter = item => item is GarmentRow row && _only?.Contains(row) != false && InFilter(row) && row.Matches(Search.Text.Trim()) };
            _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GarmentRow.Plugin)));
            Garments.ItemsSource = _view;
            Progress.Maximum = rows.Count;
            // A rotulagem usa os códigos do pacote, que não existem nos mods.
            Import.Visibility = source is GarmentLibrary ? Visibility.Visible : Visibility.Collapsed;
            ShowProgress();
            (Work.Visibility, Welcome.Visibility) = (Visibility.Visible, Visibility.Collapsed);

            _cache ??= await Task.Run(() => new AnalysisCache(Path.Combine(Settings.Home, "analises.json")));
            // Metade do processador, em prioridade baixa. O resto fica para a janela, a placa de vídeo e o que mais a pessoa tiver aberto.
            int share = Math.Max(1, Environment.ProcessorCount / 2), workers = Math.Clamp(share / 2, 1, 4);
            var queue = _queue = new AnalysisQueue(analyzer, source, _cache, workers, share - workers);
            queue.Completed += _arrived.Enqueue;
            _delivery.Start();
            Garments.SelectedIndex = 0;
            Garments.Focus();
            queue.Start();
            remember(Settings.Load()).Save();
            ShowSakr();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            string problem = e is InvalidDataException ? Engine(e.Message) : L("Não consegui ler essa pasta. ", "I couldn't read that folder. ") + e.Message;
            if (_source is null) WelcomeNotice.Text = problem;
            else { ShowProgress(); MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Information); }
        }
        finally
        {
            (OpenButton.IsEnabled, OpenModsButton.IsEnabled, OpenOther.IsEnabled, OpenOtherMods.IsEnabled) = (true, true, true, true);
            if (_source is not null) WelcomeNotice.Text = "";
        }
    }

    /// Em grupos: um aviso por roupa redesenharia a janela o tempo todo e faria o 3D engasgar.
    private void Deliver()
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        GarmentRow? shown = null;
        int before = _done;
        while (_arrived.TryDequeue(out var finished))
        {
            var row = _rows[finished.Garment.Code];
            row.Finish(finished);
            _done++;
            if (ReferenceEquals(row, Selected)) shown = row;
        }
        if (_done == _rows.Count)
        {
            _delivery.Stop();
            // Terminou: guarda já, para uma queda de energia depois não custar a análise inteira.
            if (_memo is { } memo && _cache is { } cache) _ = Task.Run(() => { memo.Save(); cache.Save(); });
        }
        if (_done == before) return;
        ShowProgress();
        if (shown is not null) _ = ShowAsync(shown);
        var spent = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        if (spent > WorstDelivery) WorstDelivery = spent;
    }

    /// Depois da análise, a cada decisão: marcar uma roupa muda o que se espera das que têm a mesma peça.
    private void FindContradictions()
    {
        if (_done < _rows.Count) return;
        _accepted ??= new(Path.Combine(Settings.Home, "contradicoes.json"));
        var found = Contradictions.Find(_byKey.Values.Where(row => row.Analysis?.Pieces is not null)
            .Select(row => new Contradictions.Marked(row.Garment.Key, row.Title, row.Analysis!.Pieces!, row.Choice.Keywords, row.State == RowState.Approved)));
        foreach (var row in _byKey.Values) row.Contradictions = found.TryGetValue(row.Garment.Key, out var list) ? [.. list.Where(c => !_accepted.Has(c))] : [];
        int count = _byKey.Values.Count(row => row.Contradicts);
        FilterContradictions.Content = count > 0 ? L($"Contradições ({count})", $"Contradictions ({count})") : L("Contradições", "Contradictions");
        FilterContradictions.Visibility = count > 0 || FilterContradictions.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowProgress()
    {
        FindContradictions();
        int total = _rows.Count, failed = _rows.Values.Count(row => row.Failure is not null);
        Progress.Value = _done;
        Progress.Visibility = _done < total ? Visibility.Visible : Visibility.Collapsed;
        ProgressText.Margin = new(_done < total ? 0 : 16, 0, 0, 0);
        int approved = _rows.Values.Count(row => row.State == RowState.Approved);
        Export.IsEnabled = approved > 0;
        Import.IsEnabled = _done == total && _journal is not null;
        Batch.IsEnabled = Import.IsEnabled && _rows.Values.Any(row => row.Decision is null && row.Analysis is not null);
        Batch.ToolTip = Batch.IsEnabled ? L("Mostra fotos de roupas com a mesma sugestão, lado a lado.", "Shows pictures of outfits with the same suggestion, side by side.") : _done < total ? L("Espere a análise terminar.", "Wait for the analysis to finish.") : null;
        ProgressText.Text = (_done < total ? L($"{_done} de {total} roupas analisadas", $"{_done} of {total} outfits analyzed") : L($"{total} roupas analisadas", $"{total} outfits analyzed"))
            + L($", {approved} {(approved == 1 ? "aprovada" : "aprovadas")}", $", {approved} approved") + (failed > 0 ? L($", {failed} com problema", $", {failed} with problems") : "");
        ProgressText.ToolTip = _cache?.Problem is { } trouble ? Engine(trouble) : null;
        if (_done == total && _cache?.Problem is not null) ProgressText.Text += L(". Não consegui guardar os resultados, então elas serão analisadas de novo na próxima vez.", ". I couldn't save the results, so they will be analyzed again next time.");
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (Selected is not { } row) return;
        _queue?.Prioritize(row.Garment);
        _ = ShowAsync(row);
    }

    private async Task ShowAsync(GarmentRow row)
    {
        Describe(row);
        Details.ScrollToTop();
        if (row.Analysis is not { } analysis || _analyzer is not { } analyzer || _source is not { } source)
        {
            Notice(row.Failure is null ? L("Analisando esta roupa…", "Analyzing this outfit…") : "");
            if (row.Failure is not null) await Viewport.ShowAsync(null);
            return;
        }
        try
        {
            var scene = await Task.Run(() => GarmentScene.Build(row.Garment, source.Load(row.Garment, analyzer.Skin).Asset, analysis, analyzer));
            if (!ReferenceEquals(row, Selected)) return;
            if (!await Viewport.ShowAsync(scene)) return;
            Notice(analysis.Inside > .1 ? L("Esta roupa foi feita para outro formato de corpo. A pele pode aparecer em manchas no tecido, e as medidas ficam menos confiáveis.", "This outfit was made for another body shape. Skin may show through in patches, and the measurements are less reliable.") : "");
            Displayed?.Invoke(row);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { if (ReferenceEquals(row, Selected)) Notice(L("Não consegui mostrar esta roupa em 3D. ", "I couldn't show this outfit in 3D. ") + Engine(e.Message)); }
    }

    private void Describe(GarmentRow row)
    {
        var garment = row.Garment;
        GarmentName.Text = garment.Name;
        GarmentOrigin.Text = string.Join("\n", new[] { _source is ModGarments ? garment.Mod : garment.Author.Length == 0 || garment.Author.StartsWith("não informado") ? L("Autor não informado", "Unknown author") : L("De ", "By ") + garment.Author, garment.Plugin }.Where(text => text.Length > 0));
        var set = row.Analysis?.Suggestions;
        var groups = KeywordText.Groups.Select(group => new GroupView(group, set)).ToArray();
        Groups.ItemsSource = groups;
        ClosedGroups.ItemsSource = groups;
        Doubts.ItemsSource = set?.Doubts.Select(doubt => KeywordText.Readable(Engine(doubt)));
        DoubtPanel.Visibility = set is { Doubts.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        State.Text = row switch
        {
            { Failure: { } failure } => L("Não deu para analisar esta roupa. Você ainda pode marcar as keywords. ", "This outfit could not be analyzed. You can still tag it. ") + Engine(failure),
            { Analysis: null } => L("Ainda na fila. Esta roupa passou na frente e já aparece.", "Still in line. This outfit was moved ahead and will show up soon."),
            { Analysis.Suggestions.Outcome: Outcome.NotApplicable } => L("O gerador acha que esta peça não cobre nada que o SAKR descreva.", "The program thinks this piece covers nothing that SAKR describes."),
            { Analysis.Suggestions.Outcome: Outcome.Undetermined } => L("Há roupa aqui, mas nenhuma regra serviu.", "There is clothing here, but no rule matched."),
            _ => "",
        };
        State.Visibility = State.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowReview(row);
    }

    // ---- Revisão

    private void OpenJournal()
    {
        if (_journal is not null) return;
        string file = Path.Combine(Settings.Home, "decisoes.jsonl");
        try
        {
            _journal = new(file);
            _journalProblem = "";
            if (_journal.Unreadable > 1)
                MessageBox.Show(this, L($"{_journal.Unreadable} linhas do arquivo de decisões estão estragadas e foram puladas. Nada foi apagado dele: {file}", $"{_journal.Unreadable} lines of the decisions file are damaged and were skipped. Nothing was deleted from it: {file}"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _journalProblem = L("Não dá para aprovar nem mudar agora, porque suas decisões não podem ser guardadas. Veja se o programa já está aberto em outra janela. ", "You can't approve or change anything now, because your decisions can't be saved. Check whether the program is already open in another window. ") + e.Message;
        }
    }

    /// Só o que muda com uma decisão. Os botões continuam os mesmos, e o teclado não perde o lugar.
    private void ShowReview(GarmentRow row)
    {
        bool can = _journal is not null && row.IsReady;
        foreach (GroupView group in Groups.Items) group.Show(row.Choice);
        (Groups.IsEnabled, ClosedGroups.IsEnabled, Approve.IsEnabled) = (can, can, can);
        var score = row.Choice.ScoreIn(_sakr);
        Score.Text = row.Choice.Keywords.Count > 0 ? L($"Nota do {(_sakr == SakrVersion.Redux ? "SAKR Redux" : "SAKR")}: {score.Upper} em cima, {score.Lower} embaixo", $"{(_sakr == SakrVersion.Redux ? "SAKR Redux" : "SAKR")} rating: {score.Upper} upper, {score.Lower} lower") : "";
        Score.Visibility = Score.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Standing.Text = _journal is null ? _journalProblem : row.State switch
        {
            _ when !row.IsReady => L("Esperando a análise.", "Waiting for the analysis."),
            RowState.Edited => L("Você mudou a sugestão. Falta aprovar.", "You changed the suggestion. It still needs approval."),
            RowState.Changed => L("Você aprovou, mas a roupa mudou depois. Confira e aprove de novo.", "You approved it, but the outfit changed afterwards. Check it and approve again."),
            RowState.Approved => L("Aprovada em ", "Approved on ") + Moment(row.Decision!.Time.LocalDateTime) + (row.Decision.Source switch { null => "", BatchSource => L(", numa página com outras", ", on a page with others"), _ => L(", vinda da sua rotulagem", ", from your labels") })
                + (row.Choice.Equals(row.Suggested) ? L(", igual à sugestão.", ", same as the suggestion.") : L(", diferente da sugestão.", ", different from the suggestion.")),
            _ => L("Por conferir.", "To review.") + (row.Analysis?.Suggestions.Suggestions.Any(KeywordText.IsGuess) == true ? L(" As laranjas são palpites.", " The orange ones are guesses.") : ""),
        };
        ContradictionLines.ItemsSource = row.Contradictions.Select(c => c.Text);
        ContradictionPanel.Visibility = row.Contradictions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Approve.Content = row.State == RowState.Approved ? FilterContradictions.IsChecked == true ? L("Ir para a próxima contradição", "Go to the next contradiction") : L("Ir para a próxima por conferir", "Go to the next one to review")
            : row.Choice.Keywords.Count == 0 ? L("Aprovar sem keyword e ir para a próxima", "Approve without keywords and go on") : L("Aprovar e ir para a próxima", "Approve and go on");
        Restore.IsEnabled = can && (row.Decision is not null || !row.Choice.Equals(row.Suggested));
        UndoButton.IsEnabled = _journal?.CanUndo == true;
    }

    /// <returns>Falso quando não deu para gravar. Nesse caso nada muda na tela.</returns>
    private bool Decide(GarmentRow row, ReviewStatus status, KeywordChoice choice)
    {
        if (_journal is null || !row.IsReady) return false;
        if (!Saved(() => _journal.Record(new Decision(row.Garment.Key, status, choice, row.Fingerprint, [.. row.Suggested.Names], DateTimeOffset.Now)))) return false;
        row.Decide(_journal.Find(row.Garment.Key));
        ShowProgress();
        return true;
    }

    private bool Saved(Action write)
    {
        try { write(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, L("Não consegui gravar, então nada mudou. ", "I couldn't save, so nothing changed. ") + e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void OnChip(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row || sender is not FrameworkElement { DataContext: ChipView chip }) return;
        var choice = row.Choice.Toggle(chip.Keyword);
        if (!choice.Equals(row.Choice)) Decide(row, choice.Equals(row.Suggested) ? ReviewStatus.Reopened : ReviewStatus.Edited, choice);
        ShowReview(row);
    }

    private void OnOpenGroup(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GroupView group }) group.Open();
    }

    private void OnRestore(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        Decide(row, ReviewStatus.Reopened, row.Suggested);
        ShowReview(row);
    }

    private void OnApprove(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row || _journal is null || !row.IsReady) return;
        if (row.State != RowState.Approved && !Decide(row, ReviewStatus.Approved, row.Choice)) return;
        GoOn(row);
    }

    /// Aceitar também segue para a próxima: com o filtro das contradições, dá para passar por todas sem voltar à lista.
    private void OnKeep(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row || _accepted is not { } accepted || !Saved(() => accepted.Accept(row.Contradictions))) return;
        ShowProgress();
        if (FilterContradictions.IsChecked == true) GoOn(row); else ShowReview(row);
    }

    private void GoOn(GarmentRow row)
    {
        // A próxima é achada antes de o filtro tirar esta da lista.
        var rows = Garments.Items.Cast<GarmentRow>().ToList();
        int here = rows.IndexOf(row);
        var next = rows.Skip(here + 1).Concat(rows.Take(here)).FirstOrDefault(other => FilterContradictions.IsChecked == true ? other.Contradicts : other.State != RowState.Approved);
        if (FilterAll.IsChecked != true) _view?.Refresh();
        if (next is not null) { Select(next); FocusSelected(); }
        else
        {
            // Com o filtro, a lista pode ter ficado vazia: sem roupa escolhida, não há o que mudar.
            if (Selected is not null) ShowReview(row);
            else
            {
                (Groups.IsEnabled, ClosedGroups.IsEnabled, Approve.IsEnabled, Restore.IsEnabled) = (false, false, false, false);
                ContradictionPanel.Visibility = Visibility.Collapsed;
            }
            Notice(FilterContradictions.IsChecked == true ? L("Não há mais nenhuma contradição.", "There are no more contradictions.") : _rows.Values.All(other => other.State == RowState.Approved) ? L("Todas as roupas abertas estão aprovadas.", "All open outfits are approved.") : L("Todas as roupas desta lista estão aprovadas.", "All outfits in this list are approved."));
        }
        ShowEmptiness();
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Travel(journal => journal.Undo());

    /// <returns>Falso quando não deu para gravar.</returns>
    private bool Travel(Func<ReviewJournal, IReadOnlyList<string>> step)
    {
        if (_journal is not { } journal) return false;
        IReadOnlyList<string> keys = [];
        if (!Saved(() => keys = step(journal))) return false;
        var rows = keys.Distinct().Select(key => _byKey.GetValueOrDefault(key)).OfType<GarmentRow>().ToArray();
        foreach (var row in rows) row.Decide(journal.Find(row.Garment.Key));
        ShowProgress();
        if (FilterAll.IsChecked != true) _view?.Refresh();
        if (rows is [var only])
        {
            // Mostra o que mudou, mesmo que o filtro atual esconda essa roupa.
            if (!Garments.Items.Contains(only)) { Search.Clear(); FilterAll.IsChecked = true; }
            if (!ReferenceEquals(only, Selected)) Select(only);
        }
        if (Selected is { } selected) ShowReview(selected);
        if (keys.Count > 0 && rows.Length == 0) Notice(L("A última decisão era de uma roupa que não está aberta agora, e foi ela que mudou.", "The last decision was for an outfit that is not open now, and that is the one that changed."));
        ShowEmptiness();
        return true;
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = L("Escolha o arquivo baixado pela tela de rotulagem", "Choose the file downloaded from the labeling page"), Filter = L("Rotulagem (*.json)|*.json", "Labels (*.json)|*.json") };
        if (_journal is null || dialog.ShowDialog(this) != true) return;
        try
        {
            var file = LabelFile.Read(File.ReadAllBytes(dialog.FileName));
            var found = file.Labels.Where(label => _rows.ContainsKey(label.Code)).Select(label => (Label: label, Row: _rows[label.Code])).ToArray();
            var fresh = found.Where(pair => pair.Row.Decision is null).ToArray();
            string details = L($"O arquivo tem {file.Labels.Count} roupas marcadas, e {found.Length} estão nesta pasta.", $"The file has {file.Labels.Count} tagged outfits, and {found.Length} are in this folder.")
                + (found.Length > fresh.Length ? L($" {found.Length - fresh.Length} já foram mexidas aqui e ficam como estão.", $" {found.Length - fresh.Length} were already changed here and stay as they are.") : "")
                + (file.Skipped > 0 ? L($" {file.Skipped} não puderam ser aproveitadas.", $" {file.Skipped} could not be used.") : "");
            if (fresh.Length == 0) { MessageBox.Show(this, details + L(" Não há nada para trazer.", " There is nothing to bring in."), Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show(this, details + L($"\n\nTrazer {fresh.Length} como aprovadas? Dá para desfazer tudo com um Ctrl+Z.", $"\n\nBring in {fresh.Length} as approved? One Ctrl+Z undoes all of it."), Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            TakeLabels(file, fresh);
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, failure.Message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void TakeLabels(LabelFile file, IReadOnlyList<(ImportedLabel Label, GarmentRow Row)> labels)
    {
        if (_journal is not { } journal) return;
        Decision[] decisions = [.. labels.Select(pair => new Decision(pair.Row.Garment.Key, file.Doubtful.Contains(pair.Label.Code) ? ReviewStatus.Edited : ReviewStatus.Approved,
            pair.Label.Choice, pair.Row.Fingerprint, [.. pair.Row.Suggested.Names], DateTimeOffset.Now, "rotulagem"))];
        if (!Saved(() => journal.Record(decisions))) return;
        foreach (var (_, row) in labels) row.Decide(journal.Find(row.Garment.Key));
        ShowProgress();
        _view?.Refresh();
        if (Selected is { } selected) ShowReview(selected);
        ShowEmptiness();
    }

    private const string BatchSource = "lote";

    private void OnBatch(object sender, RoutedEventArgs e)
    {
        if (_source is not { } source || _analyzer is not { } analyzer || _journal is null) return;
        using var studio = new PhotoStudio(source, analyzer, Path.Combine(Settings.Home, "fotos"));
        BatchWith(studio).ShowDialog();
        _view?.Refresh();
        if (Selected is { } selected) ShowReview(selected);
        ShowEmptiness();
    }

    internal BatchWindow BatchWith(PhotoStudio studio) =>
        new([.. _source!.Garments.Select(garment => _rows[garment.Code])], studio, ApproveTogether, () => Travel(journal => journal.Undo())) { Owner = this };

    /// Uma página é uma ação só: um desfazer leva todas de volta.
    private bool ApproveTogether(IReadOnlyList<GarmentRow> rows)
    {
        if (_journal is not { } journal) return false;
        Decision[] decisions = [.. rows.Select(row => new Decision(row.Garment.Key, ReviewStatus.Approved, row.Suggested, row.Fingerprint, [.. row.Suggested.Names], DateTimeOffset.Now, BatchSource))];
        if (!Saved(() => journal.Record(decisions))) return false;
        foreach (var row in rows) row.Decide(journal.Find(row.Garment.Key));
        ShowProgress();
        return true;
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var approved = _rows.Values.Where(row => row.State == RowState.Approved).Select(row => new Sakr.Export.PatchGarment(row.Garment.Plugin, row.Garment.LocalId, row.Garment.Name, row.Choice)).ToArray();
        new ExportWindow(approved, _rows.Count - approved.Length, (_source as ModGarments)?.Catalog.Instance.Mods) { Owner = this }.ShowDialog();
        ShowSakr();
    }

    private bool InFilter(GarmentRow row) => FilterContradictions.IsChecked == true ? row.Contradicts : FilterPending.IsChecked == true ? row.State != RowState.Approved : FilterApproved.IsChecked != true || row.State == RowState.Approved;

    private void OnFilter(object sender, RoutedEventArgs e)
    {
        // O primeiro aviso chega antes de a janela terminar de montar.
        if (_view is null) return;
        _view.Refresh();
        ShowEmptiness();
        if (Selected is null && Garments.Items.Count > 0) Garments.SelectedIndex = 0;
    }

    private void ShowEmptiness() => NothingFound.Visibility = _view is { IsEmpty: true } ? Visibility.Visible : Visibility.Collapsed;

    private void Notice(string message)
    {
        ViewNotice.Text = message;
        ViewNotice.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _view?.Refresh();
        ShowEmptiness();
    }

    private void OnView(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string angles }) return;
        var parts = angles.Split(',');
        Viewport.Look(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, BodyToggle)) Viewport.ShowBody = BodyToggle.IsChecked == true;
        else if (ReferenceEquals(sender, TextureToggle)) Viewport.ShowTexture = TextureToggle.IsChecked == true;
        else if (ReferenceEquals(sender, CloseToggle)) Viewport.CloseUp = CloseToggle.IsChecked == true;
        else if (ReferenceEquals(sender, TurnToggle)) Viewport.AutoTurn = TurnToggle.IsChecked == true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_source is null) return;
        if (Keyboard.FocusedElement is TextBox)
        {
            // Da busca para a lista sem soltar o teclado.
            if (e.Key is Key.Down or Key.Enter && Garments.Items.Count > 0) { if (Garments.SelectedIndex < 0) Garments.SelectedIndex = 0; FocusSelected(); e.Handled = true; }
            else if (e.Key == Key.Escape) { Search.Clear(); FocusSelected(); e.Handled = true; }
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is (Key.Z or Key.Y))
        {
            Travel(e.Key == Key.Z ? journal => journal.Undo() : journal => journal.Redo());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); e.Handled = true; return; }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        // Enter sempre aprova, mesmo logo depois de clicar numa keyword. Os outros botões continuam com o Enter deles.
        if (e.Key == Key.Enter && Keyboard.FocusedElement is not Button) { OnApprove(this, e); e.Handled = true; return; }
        ButtonBase? pressed = e.Key switch
        {
            Key.F => Front, Key.C => Back, Key.L => Side, Key.D => Below,
            Key.B => BodyToggle, Key.T => TextureToggle, Key.A => CloseToggle, Key.G => TurnToggle, _ => null,
        };
        if (pressed is null) return;
        if (pressed is ToggleButton toggle) toggle.IsChecked = toggle.IsChecked != true;
        pressed.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, pressed));
        e.Handled = true;
    }

    private void FocusSelected()
    {
        if (Garments.SelectedItem is { } item) { Garments.ScrollIntoView(item); Garments.UpdateLayout(); }
        if (Garments.ItemContainerGenerator.ContainerFromItem(Garments.SelectedItem) is ListBoxItem line) line.Focus(); else Garments.Focus();
    }

    /// <summary>Deixa na lista só estas roupas, para as imagens do teste não mostrarem as outras.</summary>
    internal void ShowOnly(IReadOnlySet<GarmentRow> rows)
    {
        _only = rows;
        _view?.Refresh();
    }

    /// <summary>Escolhe uma roupa, como um clique na lista.</summary>
    internal void Select(GarmentRow row)
    {
        Garments.SelectedItem = row;
        Garments.ScrollIntoView(row);
    }
}
