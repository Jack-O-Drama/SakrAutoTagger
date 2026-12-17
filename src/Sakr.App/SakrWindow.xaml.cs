using System.Windows;
using System.Windows.Interop;
using Sakr.Export;
using Sakr.Review;

namespace Sakr.App;

/// <summary>Pergunta uma vez para qual SAKR gerar os patches. Fechar sem escolher deixa o original e pergunta de novo na próxima abertura.</summary>
public partial class SakrWindow : Window
{
    private SakrVersion? _choice;

    /// <param name="installed">As versões ligadas no Mod Organizer. Vazia quando ainda não se sabe.</param>
    internal SakrWindow(IReadOnlyList<SakrVersion> installed)
    {
        InitializeComponent();
        Found.Text = installed switch
        {
            [var one] => $"No seu Mod Organizer está ligado o {SakrEdition.Label(one)}.",
            { Count: > 1 } => "No seu Mod Organizer há perfis com cada um dos dois.",
            _ => "Escolha o que está instalado no seu Mod Organizer.",
        };
        SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => (installed is [SakrVersion.Redux] ? Redux : Original).Focus();
    }

    internal static void Ask(Settings settings)
    {
        // Esta janela fecha antes de a principal existir, e isso não pode encerrar o programa.
        var mode = Application.Current.ShutdownMode;
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new SakrWindow(ModsFolder.FindSakr(settings.ModsFolder));
        window.ShowDialog();
        if (window._choice is { } choice) (settings with { Sakr = choice }).Save();
        Application.Current.ShutdownMode = mode;
    }

    private void OnOriginal(object sender, RoutedEventArgs e) => Choose(SakrVersion.Original);
    private void OnRedux(object sender, RoutedEventArgs e) => Choose(SakrVersion.Redux);

    private void Choose(SakrVersion version)
    {
        _choice = version;
        Close();
    }
}
