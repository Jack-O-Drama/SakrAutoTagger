using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using Anatomy.GameData;
using Microsoft.Win32;
using Sakr.Mods;
using static Sakr.Words.Language;

namespace Sakr.App;

/// <summary>Um mod da lista, marcado ou não.</summary>
public sealed class ModChoice(ModGroup mod) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _chosen;

    public ModGroup Mod { get; } = mod;
    public string Plugin => Mod.Plugin;
    public string Detail => (Mod.Garments == 1 ? L("1 roupa", "1 outfit") : L($"{Mod.Garments} roupas", $"{Mod.Garments} outfits")) + (Mod.IsGame ? L(", do próprio jogo", ", from the game itself") : Mod.Folder.Length > 0 ? L(", em ", ", in ") + (Mod.Folder == "[Data]" ? L("pasta do jogo", "the game folder") : Mod.Folder) : "");
    public bool IsChosen
    {
        get => _chosen;
        set { if (_chosen == value) return; _chosen = value; PropertyChanged?.Invoke(this, new(nameof(IsChosen))); }
    }
}

/// <summary>Escolha do perfil e dos mods. Lê a lista do Mod Organizer, sem alterar nada nela.</summary>
public partial class ModsWindow : Window
{
    private readonly IReadOnlySet<string> _known;
    private Mo2Instance? _instance;
    private List<Mo2Instance> _installed = [];
    private CancellationTokenSource? _reading;
    private IReadOnlyList<ModChoice> _choices = [];
    private ICollectionView? _view;

    /// <summary>O perfil lido. Nulo enquanto não há um pronto.</summary>
    public ModCatalog? Catalog { get; private set; }
    public IReadOnlyList<string> Chosen => [.. _choices.Where(choice => choice.IsChosen).Select(choice => choice.Plugin)];

    /// <param name="known">Plugins com roupas já decididas, em minúsculas. Na primeira vez, são os que vêm marcados.</param>
    /// <param name="open">O que já está aberto na janela principal, para não ler de novo.</param>
    public ModsWindow(IEnumerable<string> known, ModCatalog? open)
    {
        _known = known.ToHashSet(StringComparer.OrdinalIgnoreCase);
        InitializeComponent();
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Closed += (_, _) => _reading?.Cancel();
        Explain();
        Loaded += (_, _) =>
        {
            var settings = Settings.Load();
            _installed = [.. Mo2Instance.Installed()];
            if (open is not null) { Catalog = open; OpenInstance(open.Instance, open.Profile); Fill(open); }
            else if ((settings.Organizer ?? settings.ModsFolder) is { } folder && Directory.Exists(folder)) TryOpen(folder);
            else if (_installed is [var first, ..]) OpenInstance(first, first.Selected);
        };
    }

    private void Explain() => Explanation.Text = _instance is null
        ? L("Escolha a pasta do seu Mod Organizer 2. É a que tem as pastas “mods” e “profiles” dentro.", "Choose your Mod Organizer 2 folder. It is the one with “mods” and “profiles” inside.")
        : L($"Mod Organizer em {_instance.Base}. O programa só lê: nada ali é alterado.", $"Mod Organizer in {_instance.Base}. The program only reads it: nothing there is changed.");

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("Escolha a pasta do Mod Organizer 2", "Choose the Mod Organizer 2 folder"), InitialDirectory = _instance?.Base ?? "" };
        if (dialog.ShowDialog(this) == true) TryOpen(dialog.FolderName);
    }

    private void TryOpen(string folder)
    {
        try
        {
            var instance = Mo2Instance.Open(folder);
            var settings = Settings.Load();
            string? last = string.Equals(settings.Organizer, instance.Root, StringComparison.OrdinalIgnoreCase) ? instance.Names.FirstOrDefault(name => name == settings.Profile) : null;
            OpenInstance(instance, last ?? instance.Selected);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { Explanation.Text = Engine(e.Message); }
    }

    private void OpenInstance(Mo2Instance instance, string? profile)
    {
        _instance = instance;
        Explain();
        if (_installed.FindIndex(other => string.Equals(other.Root, instance.Root, StringComparison.OrdinalIgnoreCase)) is var known && known < 0) { _installed.Add(instance); known = _installed.Count - 1; }
        InstancePanel.Visibility = _installed.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Instances.ItemsSource = _installed.ToArray();
        Instances.SelectedIndex = known;
        Profiles.ItemsSource = instance.Names;
        Profiles.SelectedItem = profile;
        if (profile is null) Status.Text = L("Escolha um perfil.", "Choose a profile.");
    }

    private async void OnProfile(object sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is string profile && Catalog?.Profile != profile) await ReadAsync(profile);
    }

    private async void OnReload(object sender, RoutedEventArgs e)
    {
        if (Profiles.SelectedItem is string profile) await ReadAsync(profile);
    }

    internal async Task ReadAsync(string profile)
    {
        if (_instance is not { } instance) return;
        _reading?.Cancel();
        var reading = _reading = new();
        Fill(null);
        Status.Text = L("Lendo o perfil…", "Reading the profile…");
        try
        {
            var catalog = await Task.Run(() => ModCatalog.Read(instance, profile, text => Dispatcher.BeginInvoke(() => { if (_reading == reading && Catalog is null) Status.Text = Engine(text) + "…"; }), reading.Token));
            if (_reading == reading) Fill(catalog);
        }
        catch (OperationCanceledException) { }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException) { if (_reading == reading) Status.Text = L("Não consegui ler esse perfil. ", "I couldn't read that profile. ") + Engine(failure.Message); }
    }

    private void OnInstance(object sender, SelectionChangedEventArgs e)
    {
        if (Instances.SelectedItem is not Mo2Instance chosen || string.Equals(chosen.Root, _instance?.Root, StringComparison.OrdinalIgnoreCase)) return;
        // Dois Mod Organizer podem ter um perfil de mesmo nome: sem limpar, o segundo não seria lido.
        _reading?.Cancel();
        Fill(null);
        Profiles.ItemsSource = null;
        OpenInstance(chosen, chosen.Selected ?? chosen.Names[0]);
    }

    private void Fill(ModCatalog? catalog)
    {
        Catalog = catalog;
        _choices = catalog is null ? [] : [.. catalog.Mods.Select(mod => new ModChoice(mod))];
        var settings = Settings.Load();
        var last = catalog is not null && settings.Profile == catalog.Profile && string.Equals(settings.Organizer, catalog.Instance.Root, StringComparison.OrdinalIgnoreCase) ? settings.Plugins?.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        var marked = last ?? _known;
        bool useful = _choices.Any(choice => marked.Contains(choice.Plugin));
        foreach (var choice in _choices)
        {
            // Sem nenhuma escolha anterior que sirva, vêm todos os mods.
            choice.IsChosen = useful ? marked.Contains(choice.Plugin) : !choice.Mod.IsGame;
            choice.PropertyChanged += (_, _) => Count();
        }
        _view = new ListCollectionView(_choices.ToList()) { Filter = item => item is ModChoice choice && Matches(choice) };
        Mods.ItemsSource = _view;
        Status.Text = catalog is { Mods.Count: 0 } ? L("Nenhum mod ligado nesse perfil tem roupa feminina.", "No mod enabled in that profile has female outfits.") : "";
        Count();
    }

    private bool Matches(ModChoice choice) => Search.Text.Trim() is var text && (text.Length == 0 || new[] { choice.Mod.Plugin, choice.Mod.Folder }.Any(value =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(value, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0));

    private void Count()
    {
        int garments = _choices.Where(choice => choice.IsChosen).Sum(choice => choice.Mod.Garments), mods = _choices.Count(choice => choice.IsChosen);
        OpenButton.IsEnabled = garments > 0;
        OpenButton.Content = garments == 1 ? L("Abrir 1 roupa", "Open 1 outfit") : garments > 1 ? L($"Abrir {garments} roupas", $"Open {garments} outfits") : L("Abrir", "Open");
        Outcome.Text = Catalog is null ? "" : L($"{mods} de {_choices.Count} mods marcados.", $"{mods} of {_choices.Count} mods selected.")
            + (Catalog.Accessories + Catalog.Unnamed > 0 ? L($" {Catalog.Accessories + Catalog.Unnamed} peças não aparecem, porque são acessórios ou não têm nome no jogo.", $" {Catalog.Accessories + Catalog.Unnamed} pieces are not listed because they are accessories or have no name in the game.") : "");
    }

    private void OnAll(object sender, RoutedEventArgs e) => Mark(choice => !choice.Mod.IsGame, true);
    private void OnNone(object sender, RoutedEventArgs e) => Mark(_ => true, false);

    private void Mark(Func<ModChoice, bool> which, bool chosen)
    {
        foreach (var choice in _view?.Cast<ModChoice>().Where(which).ToArray() ?? []) choice.IsChosen = chosen;
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _view?.Refresh();
    }

    /// Espaço marca o mod em que o teclado está, sem precisar chegar até a caixinha.
    private void OnModKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || Keyboard.FocusedElement is not ListBoxItem { DataContext: ModChoice choice }) return;
        choice.IsChosen = !choice.IsChosen;
        e.Handled = true;
    }

    private void OnOpen(object sender, RoutedEventArgs e) => DialogResult = true;
}
