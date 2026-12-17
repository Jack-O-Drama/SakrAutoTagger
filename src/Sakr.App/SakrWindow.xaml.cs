using System.Windows;
using System.Windows.Interop;
using Sakr.Export;
using Sakr.Review;
using static Sakr.Words.Language;

namespace Sakr.App;

/// <summary>Escolhe para qual SAKR gerar os patches. Aparece sozinha só uma vez, e depois quando a pessoa clica em trocar.</summary>
public partial class SakrWindow : Window
{
    private bool _chosen;

    /// <param name="installed">As versões ligadas no Mod Organizer. Vazia quando ainda não se sabe.</param>
    /// <param name="current">A versão em uso. Nula na primeira vez.</param>
    internal SakrWindow(IReadOnlyList<SakrVersion> installed, SakrVersion? current = null)
    {
        InitializeComponent();
        Found.Text = installed switch
        {
            [var one] => L($"No seu Mod Organizer está ligado o {SakrEdition.Label(one)}.", $"Your Mod Organizer has {SakrEdition.Label(one)} enabled."),
            { Count: > 1 } => L("No seu Mod Organizer há perfis com cada um dos dois.", "Your Mod Organizer has profiles with each of the two."),
            _ => L("Escolha o que está instalado no seu Mod Organizer.", "Choose the one installed in your Mod Organizer."),
        };
        OriginalInUse.Visibility = current == SakrVersion.Original ? Visibility.Visible : Visibility.Collapsed;
        ReduxInUse.Visibility = current == SakrVersion.Redux ? Visibility.Visible : Visibility.Collapsed;
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => ((current ?? Likely(installed)) == SakrVersion.Redux ? Redux : Original).Focus();
    }

    /// <summary>Pergunta na primeira abertura. Fechar sem clicar também é resposta: fica o que está ligado no Mod Organizer.</summary>
    internal static void AskOnce(string? mods)
    {
        // Esta janela fecha antes de a principal existir, e isso não pode encerrar o programa.
        var mode = Application.Current.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var installed = ModsFolder.FindSakr(mods);
        var window = new SakrWindow(installed);
        window.ShowDialog();
        // Outra janela do programa pode ter respondido enquanto esta esperava.
        if (!window._chosen) SakrTheme.Choose(Settings.Load().Sakr ?? Likely(installed));
        Application.Current.ShutdownMode = mode;
    }

    private static SakrVersion Likely(IReadOnlyList<SakrVersion> installed) => installed is [SakrVersion.Redux] ? SakrVersion.Redux : SakrVersion.Original;

    private void OnOriginal(object sender, RoutedEventArgs e) => Choose(SakrVersion.Original);
    private void OnRedux(object sender, RoutedEventArgs e) => Choose(SakrVersion.Redux);

    private void Choose(SakrVersion version)
    {
        SakrTheme.Choose(version);
        _chosen = true;
        Close();
    }
}
