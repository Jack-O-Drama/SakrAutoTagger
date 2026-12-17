using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using Sakr.Export;
using Sakr.Review;
using static Sakr.Words.Language;

namespace Sakr.App;

/// <summary>Mostra o patch inteiro antes de gravar: o que entra, o que fica de fora e por quê.</summary>
public partial class ExportWindow : Window
{
    private readonly IReadOnlyList<PatchGarment> _garments;
    private ModsFolder? _mods;

    internal PatchPlan? Plan { get; private set; }
    private SakrVersion Version => ForRedux.IsChecked == true ? SakrVersion.Redux : SakrVersion.Original;

    /// <param name="notApproved">Quantas roupas da pasta ainda não foram aprovadas. Elas nunca entram.</param>
    /// <param name="mods">Pasta de mods de onde as roupas vieram. Nula quando vieram de um pacote.</param>
    public ExportWindow(IReadOnlyList<PatchGarment> garments, int notApproved, string? mods = null)
    {
        _garments = garments;
        InitializeComponent();
        bool redux = Settings.Load().Sakr == SakrVersion.Redux;
        (ForOriginal.IsChecked, ForRedux.IsChecked) = (!redux, redux);
        Headline.Text = L($"{garments.Count} {(garments.Count == 1 ? "roupa aprovada" : "roupas aprovadas")}", $"{garments.Count} approved {(garments.Count == 1 ? "outfit" : "outfits")}");
        Outcome.Text = notApproved > 0 ? L($"{notApproved} ainda por conferir não entram.", $"{notApproved} still to review are not included.") : "";
        Explanation.Text = L("Escolha a pasta “mods” do seu Mod Organizer 2. O programa só lê: confere se cada roupa existe mesmo no mod e se já há um patch para ela.", "Choose the “mods” folder of your Mod Organizer 2. The program only reads it, to check that each outfit exists in its mod and whether it already has a patch.");
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += async (_, _) => { if ((mods ?? Settings.Load().ModsFolder) is { } folder && Directory.Exists(folder)) await ScanAsync(folder); };
    }

    private async void OnChooseMods(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("Escolha a pasta “mods” do Mod Organizer 2", "Choose the “mods” folder of Mod Organizer 2"), InitialDirectory = _mods?.Root ?? "" };
        if (dialog.ShowDialog(this) == true) await ScanAsync(dialog.FolderName);
    }

    internal async Task ScanAsync(string folder)
    {
        ChooseMods.IsEnabled = false;
        Explanation.Text = L("Conferindo os mods…", "Checking the mods…");
        try
        {
            string[] plugins = [.. _garments.Select(garment => garment.Plugin).Where(plugin => plugin.Length > 0)];
            _mods = await Task.Run(() =>
            {
                string? data = null;
                // Sem o Mod Organizer dá para seguir: só não se olha a pasta do jogo.
                try { data = Anatomy.GameData.Mo2Instance.Open(folder).GameData; } catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { }
                return ModsFolder.Scan(folder, plugins, data);
            });
            (Settings.Load() with { ModsFolder = folder }).Save();
            Explanation.Text = L($"Conferido com os mods ligados em {folder}. Nada foi alterado ali.", $"Checked against the mods enabled in {folder}. Nothing was changed there.");
            Show(PatchPlan.Build(_garments, _mods, Version, IncludePatched.IsChecked == true));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Explanation.Text = e is InvalidDataException ? Engine(e.Message) : L("Não consegui ler essa pasta. ", "I couldn't read that folder. ") + e.Message;
        }
        finally { ChooseMods.IsEnabled = true; }
    }

    private void Show(PatchPlan plan)
    {
        Plan = plan;
        string files = plan.Files.Count == 1 ? L("1 arquivo", "1 file") : L($"{plan.Files.Count} arquivos", $"{plan.Files.Count} files");
        Headline.Text = plan.RuleCount == 0 ? L("Nenhuma roupa entrou no patch", "No outfit made it into the patch") : L($"{plan.RuleCount} {(plan.RuleCount == 1 ? "roupa" : "roupas")} em {files}", $"{plan.RuleCount} {(plan.RuleCount == 1 ? "outfit" : "outfits")} in {files}");
        Warnings.ItemsSource = plan.Warnings;
        Files.ItemsSource = plan.Files;
        Files.SelectedIndex = plan.Files.Count > 0 ? 0 : -1;
        if (plan.Files.Count == 0) Text.Text = "";
        LeftOutTitle.Text = plan.LeftOut.Count == 0 ? L("Nenhuma ficou de fora", "None left out") : L($"{plan.LeftOut.Count} de fora", $"{plan.LeftOut.Count} left out");
        Skipped.ItemsSource = plan.LeftOut;
        SaveButton.Content = plan.IsDraft ? L("Gravar rascunho", "Save draft") : L("Gravar numa pasta nova", "Save to a new folder");
        SaveButton.IsEnabled = plan.RuleCount > 0;
        Body.Visibility = Visibility.Visible;
    }

    private void OnInclude(object sender, RoutedEventArgs e)
    {
        if (_mods is not null) Show(PatchPlan.Build(_garments, _mods, Version, IncludePatched.IsChecked == true));
    }

    private void OnVersion(object sender, RoutedEventArgs e)
    {
        SakrTheme.Choose(Version);
        OnInclude(sender, e);
    }

    private void OnFile(object sender, SelectionChangedEventArgs e)
    {
        if (Files.SelectedItem is not PatchFile file) return;
        Text.Text = file.Text;
        Text.ScrollToHome();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("Onde criar a pasta do patch? Fora do jogo e dos mods", "Where should the patch folder go? Outside the game and the mods") };
        if (Plan is null || dialog.ShowDialog(this) != true) return;
        try
        {
            string folder = Plan.Save(dialog.FolderName, DateTime.Now);
            Outcome.Text = L($"Gravado e conferido em {folder}. Nada foi instalado.", $"Saved and checked in {folder}. Nothing was installed.");
            SaveButton.IsEnabled = false;
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, failure.Message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
