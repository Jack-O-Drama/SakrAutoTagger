using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Sakr.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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

    /// Erro que ninguém previu: registra, avisa e mantém o programa aberto.
    private static void OnFailure(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        string log = Path.Combine(Settings.Home, "erros.log");
        try
        {
            Directory.CreateDirectory(Settings.Home);
            File.AppendAllText(log, $"{DateTime.Now:u}\n{e.Exception}\n\n");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        MessageBox.Show($"Algo deu errado: {e.Exception.Message}\n\nO programa continua aberto. Os detalhes estão em {log}.", "SAKR Auto Tagger", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
