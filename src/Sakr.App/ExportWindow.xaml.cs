using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;
using Sakr.Export;
using Sakr.Review;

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
        Headline.Text = $"{garments.Count} {(garments.Count == 1 ? "roupa aprovada" : "roupas aprovadas")}";
        Outcome.Text = notApproved > 0 ? $"{notApproved} ainda por conferir não entram." : "";
        Explanation.Text = "Escolha a pasta “mods” do seu Mod Organizer 2. O programa só lê: confere se cada roupa existe mesmo no mod e se já há um patch para ela.";
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += async (_, _) => { if ((mods ?? Settings.Load().ModsFolder) is { } folder && Directory.Exists(folder)) await ScanAsync(folder); };
    }

    private async void OnChooseMods(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Escolha a pasta “mods” do Mod Organizer 2", InitialDirectory = _mods?.Root ?? "" };
        if (dialog.ShowDialog(this) == true) await ScanAsync(dialog.FolderName);
    }

    internal async Task ScanAsync(string folder)
    {
        ChooseMods.IsEnabled = false;
        Explanation.Text = "Conferindo os mods…";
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
            Explanation.Text = $"Conferido com os mods ligados em {folder}. Nada foi alterado ali.";
            Show(PatchPlan.Build(_garments, _mods, Version, IncludePatched.IsChecked == true));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Explanation.Text = e is InvalidDataException ? e.Message : "Não consegui ler essa pasta. " + e.Message;
        }
        finally { ChooseMods.IsEnabled = true; }
    }

    private void Show(PatchPlan plan)
    {
        Plan = plan;
        string files = plan.Files.Count == 1 ? "1 arquivo" : $"{plan.Files.Count} arquivos";
        Headline.Text = plan.RuleCount == 0 ? "Nenhuma roupa entrou no patch" : $"{plan.RuleCount} {(plan.RuleCount == 1 ? "roupa" : "roupas")} em {files}";
        Warnings.ItemsSource = plan.Warnings;
        Files.ItemsSource = plan.Files;
        Files.SelectedIndex = plan.Files.Count > 0 ? 0 : -1;
        if (plan.Files.Count == 0) Text.Text = "";
        LeftOutTitle.Text = plan.LeftOut.Count == 0 ? "Nenhuma ficou de fora" : $"{plan.LeftOut.Count} de fora";
        Skipped.ItemsSource = plan.LeftOut;
        SaveButton.Content = plan.IsDraft ? "Gravar rascunho" : "Gravar numa pasta nova";
        SaveButton.IsEnabled = plan.RuleCount > 0;
        Body.Visibility = Visibility.Visible;
    }

    private void OnInclude(object sender, RoutedEventArgs e)
    {
        if (_mods is not null) Show(PatchPlan.Build(_garments, _mods, Version, IncludePatched.IsChecked == true));
    }

    private void OnVersion(object sender, RoutedEventArgs e)
    {
        (Settings.Load() with { Sakr = Version }).Save();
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
        var dialog = new OpenFolderDialog { Title = "Onde criar a pasta do patch? Fora do jogo e dos mods" };
        if (Plan is null || dialog.ShowDialog(this) != true) return;
        try
        {
            string folder = Plan.Save(dialog.FolderName, DateTime.Now);
            Outcome.Text = $"Gravado e conferido em {folder}. Nada foi instalado.";
            SaveButton.IsEnabled = false;
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, failure.Message, Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
