using System.IO;
using System.Windows;
using System.Windows.Threading;
using static Sakr.Words.Language;

namespace Sakr.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        English = Settings.Load().English ?? PrefersEnglish(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        DispatcherUnhandledException += OnFailure;
        // Uso: SakrAutoTagger [pasta]   ou   SakrAutoTagger --teste <saída> <pasta> [--mods <pasta de mods>] <código da roupa>...
        if (e.Args is ["--teste", var output, var package, .. var rest])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (rest is ["--mods", var mods, .. var codes]) SelfTest.Run(output, package, mods, codes);
            else SelfTest.Run(output, package, null, rest);
            return;
        }
        // Uso: SakrAutoTagger --teste-mods <saída> <Mod Organizer> <perfil> <pacote>
        if (e.Args is ["--teste-mods", var target, var organizer, var profile, var known])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            SelfTest.RunMods(target, organizer, profile, known);
            return;
        }
        // Uso: SakrAutoTagger --primeira-vez <saída> [mods...]
        if (e.Args is ["--primeira-vez", var fresh, .. var wanted])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            SelfTest.RunFirst(fresh, wanted);
            return;
        }
        // Uso: SakrAutoTagger --teste-lote <saída> <Mod Organizer> <perfil> <pacote>
        if (e.Args is ["--teste-lote", var sheet, var mo2, var which, var bodies])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            BatchTest.Run(sheet, mo2, which, bodies);
            return;
        }
        // Uso: SakrAutoTagger --folhas <saída> <Mod Organizer> <perfil> <pacote> [plugins escondidos]
        if (e.Args is ["--folhas", var sheets, var origin, var chosen, var reference, .. var hidden])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            BatchTest.Sheets(sheets, origin, chosen, reference, hidden);
            return;
        }
        // Uso: SakrAutoTagger --teste-ritmo <saída> <pacote>
        if (e.Args is ["--teste-ritmo", var rhythm, var load])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RhythmTest.Run(rhythm, load);
            return;
        }
        if (e.Args is ["--carga", var busy])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RhythmTest.Burden(busy);
            return;
        }
        // Sem pasta na linha de comando, reabre o que estava aberto: os mods ou a última pasta.
        var settings = Settings.Load();
        if (settings.Sakr is { } sakr) SakrTheme.Apply(sakr); else SakrWindow.AskOnce(settings.ModsFolder);
        MainWindow = new MainWindow(e.Args.FirstOrDefault() ?? (settings.OpensMods ? null : settings.LastFolder));
        MainWindow.Show();
    }

    /// <summary>Troca o idioma e abre a janela principal de novo, com as mesmas roupas.</summary>
    internal static void SwitchLanguage(MainWindow open, string? folder)
    {
        English = !English;
        (Settings.Load() with { English = English }).Save();
        // A antiga fecha primeiro, para soltar o caderno de decisões. Isso não pode encerrar o programa.
        var mode = Current.ShutdownMode;
        Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var (state, bounds) = (open.WindowState, open.RestoreBounds);
        open.Close();
        var window = new MainWindow(folder) { WindowStartupLocation = WindowStartupLocation.Manual, Left = bounds.Left, Top = bounds.Top, Width = bounds.Width, Height = bounds.Height };
        Current.MainWindow = window;
        window.Show();
        window.WindowState = state;
        Current.ShutdownMode = mode;
    }

    /// Erro que ninguém previu: registra, avisa e mantém o programa aberto.
    private static void OnFailure(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        string log = Path.Combine(Settings.Home, "erros.log");
        try
        {
            Directory.CreateDirectory(Settings.Home);
            File.AppendAllText(log, $"{DateTime.Now:u} {typeof(App).Assembly.GetName().Version}\n{e.Exception}\n\n");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        MessageBox.Show(L($"Algo deu errado: {e.Exception.Message}\n\nO programa continua aberto. Os detalhes estão em {log}.", $"Something went wrong: {e.Exception.Message}\n\nThe program is still open. The details are in {log}."), "SAKR Auto Tagger", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
