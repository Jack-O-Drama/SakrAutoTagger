using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sakr.Project;

namespace Sakr.App;

/// <summary>
/// Procura o que deixa o 3D lento durante a análise, ligando um suspeito por vez com a mesma roupa girando. A análise de
/// carga repete as roupas do pacote sem entregar nada à tela.
/// </summary>
internal static class RhythmTest
{
    public static void Run(string output, string package) => SelfTest.Guard(output, log => Steps(output, package, log));

    /// <summary>Só analisa, sem janela, até alguém encerrar ou passar um minuto. Serve de carga num processo à parte.</summary>
    public static void Burden(string package)
    {
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
        Task.Run(() =>
        {
            Settings.Home = Path.Combine(Path.GetTempPath(), "sakr-carga-" + Environment.ProcessId);
            var library = GarmentLibrary.Open(package);
            using (new AnalysisLoad(new Analyzer(library.Root), library, 4, 4, Settings.Home)) Thread.Sleep(60_000);
        }).ContinueWith(_ => Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown(0)));
    }

    private static async Task Steps(string output, string package, Dictionary<string, object?> log)
    {
        var window = new MainWindow(null);
        window.Show();
        await SelfTest.Idle();
        if (window.Viewport.Renderer is null) throw new InvalidOperationException("O 3D não abriu.");
        log["placa"] = window.Viewport.Renderer.AdapterName;
        log["nucleos"] = Environment.ProcessorCount;
        var results = new Dictionary<string, object>();
        log["casos"] = results;
        var viewport = window.Viewport;

        // Cada medida vai para o disco na hora. Se a janela travar, uma thread à parte diz em que caso foi e encerra.
        string partial = Path.Combine(output, "parcial.json"), current = "";
        var alive = Stopwatch.StartNew();
        void Record(string name, object result)
        {
            results[name] = result;
            File.WriteAllText(partial, System.Text.Json.JsonSerializer.Serialize(results, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
        async Task Case(string name)
        {
            current = name;
            alive.Restart();
            Record(name, await Measure(window));
        }
        new Thread(() =>
        {
            while (alive.Elapsed < TimeSpan.FromSeconds(60)) Thread.Sleep(500);
            File.WriteAllText(Path.Combine(output, "travou.txt"), $"Sem resposta por 60 s depois de começar: {current}");
            Environment.Exit(3);
        }) { IsBackground = true, Name = "Vigia" }.Start();

        // O uso normal, com a lista recebendo resultados.
        viewport.OwnClock = false;
        await window.OpenAsync(package);
        var row = window.Rows.First();
        await SelfTest.Display(window, row);
        await Case("1 abertura real, relógio do WPF");
        viewport.OwnClock = true;
        await Case("2 abertura real, relógio próprio");
        while (window.Done < window.Rows.Count) await Task.Delay(200);
        await Task.Delay(1000);

        var (analyzer, source) = (window.Analyzer!, window.Source!);
        viewport.OwnClock = false;
        await Case("3 parado, relógio do WPF");
        viewport.OwnClock = true;
        await Case("4 parado, relógio próprio");
        viewport.OwnClock = false;

        // Cada parte da tela que só se mexe durante a análise.
        var host = (Panel)window.Progress.Parent;
        var usual = new ProgressBar { Width = 60, Height = 6, Value = 50, Style = null };
        DockPanel.SetDock(usual, Dock.Right);
        host.Children.Insert(0, usual);
        await Case("5 barra padrão do WPF");
        host.Children.Remove(usual);
        string text = window.ProgressText.Text;
        window.Progress.Visibility = Visibility.Visible;
        var typing = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        int n = 0;
        typing.Tick += (_, _) => { window.ProgressText.Text = $"{++n} de 999 roupas analisadas, 0 aprovadas"; window.Progress.Value = n; };
        typing.Start();
        await Case("6 barra nova e texto mudando");
        typing.Stop();
        (window.ProgressText.Text, window.Progress.Visibility) = (text, Visibility.Collapsed);

        // Só a análise, sem nada chegando na tela.
        foreach (var (name, workers, helpers) in new[] { ("7 análise 4+4", 4, 4), ("8 análise 1+0", 1, 0), ("9 análise 2+2", 2, 2) })
        {
            // Encerrar a carga espera as threads dela, e quem espera não pode ser a janela.
            var load = await Task.Run(() => new AnalysisLoad(analyzer, source, workers, helpers, Settings.Home));
            try
            {
                await Task.Delay(700);
                await Case(name + ", relógio do WPF");
                viewport.OwnClock = true;
                await Case(name + ", relógio próprio");
                viewport.OwnClock = false;
                if (workers < 4) continue;

                // Com a mesma carga, o que mais poderia segurar o WPF.
                Native.timeBeginPeriod(1);
                await Case(name + ", relógio do WPF, temporizador do Windows em 1 ms");
                Native.timeEndPeriod(1);
                Thread.CurrentThread.Priority = ThreadPriority.Highest;
                await Case(name + ", relógio do WPF, janela em prioridade máxima");
                Thread.CurrentThread.Priority = ThreadPriority.Normal;
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                await Case(name + ", relógio do WPF, desenhando sem a placa de vídeo");
                RenderOptions.ProcessRenderMode = RenderMode.Default;
            }
            finally { await Task.Run(load.Dispose); }
        }

        using var other = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "--carga", package }, UseShellExecute = false })!;
        try
        {
            await Task.Delay(5000);
            await Case("10 análise em outro processo, relógio do WPF");
            viewport.OwnClock = true;
            await Case("11 análise em outro processo, relógio próprio");
        }
        finally { if (!other.HasExited) { other.Kill(); other.WaitForExit(5000); } }
        window.Close();
    }

    private static async Task<object> Measure(MainWindow window)
    {
        var viewport = window.Viewport;
        viewport.AutoTurn = true;
        await Task.Delay(400);

        // A janela responde? Um pedido leve a cada 5 ms.
        var clock = Stopwatch.StartNew();
        var (pulses, last, worstPulse) = (0, clock.Elapsed, TimeSpan.Zero);
        var pulse = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
        pulse.Tick += (_, _) => { pulses++; var now = clock.Elapsed; if (now - last > worstPulse) worstPulse = now - last; last = now; };

        // No que a thread da janela gasta o tempo, por prioridade.
        var spent = new Dictionary<DispatcherPriority, (double Total, double Worst, int Count)>();
        var started = new Stack<long>();
        DispatcherHookEventHandler began = (_, _) => started.Push(Stopwatch.GetTimestamp()), ended = (_, e) =>
        {
            if (!started.TryPop(out long start)) return;
            double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var old = spent.GetValueOrDefault(e.Operation.Priority);
            spent[e.Operation.Priority] = (old.Total + time, Math.Max(old.Worst, time), old.Count + 1);
        };
        window.Dispatcher.Hooks.OperationStarted += began;
        window.Dispatcher.Hooks.OperationCompleted += ended;

        // E uma thread comum, fora da janela, consegue acordar na hora?
        bool running = true;
        double worstSleep = 0;
        var sleeper = new Thread(() =>
        {
            long before = Stopwatch.GetTimestamp();
            while (Volatile.Read(ref running)) { Thread.Sleep(5); worstSleep = Math.Max(worstSleep, Stopwatch.GetElapsedTime(before).TotalMilliseconds); before = Stopwatch.GetTimestamp(); }
        }) { IsBackground = true };
        sleeper.Start();
        pulse.Start();

        using var process = Process.GetCurrentProcess();
        var (processor, pause, collections, frames) = (process.TotalProcessorTime, GC.GetTotalPauseDuration(), GC.CollectionCount(0), viewport.FramesDrawn);
        (viewport.WorstInterval, viewport.WorstDraw) = (TimeSpan.Zero, TimeSpan.Zero);
        double begin = clock.Elapsed.TotalSeconds;
        await Task.Delay(4000);
        double seconds = clock.Elapsed.TotalSeconds - begin;
        process.Refresh();
        var result = new
        {
            quadrosPorSegundo = Math.Round((viewport.FramesDrawn - frames) / seconds, 1), piorIntervaloMs = Math.Round(viewport.WorstInterval.TotalMilliseconds), piorDesenhoMs = Math.Round(viewport.WorstDraw.TotalMilliseconds, 1),
            pedidosPorSegundo = Math.Round(pulses / seconds), piorPedidoMs = Math.Round(worstPulse.TotalMilliseconds), piorThreadComumMs = Math.Round(worstSleep),
            pausaDaMemoriaMs = Math.Round((GC.GetTotalPauseDuration() - pause).TotalMilliseconds), coletas = GC.CollectionCount(0) - collections,
            nucleosOcupados = Math.Round((process.TotalProcessorTime - processor).TotalSeconds / seconds, 1),
            janela = spent.OrderByDescending(pair => pair.Value.Total).Take(5).ToDictionary(pair => pair.Key.ToString(), pair => $"{pair.Value.Count} vezes, {pair.Value.Total:0} ms ao todo, pior {pair.Value.Worst:0.0} ms"),
        };
        pulse.Stop();
        Volatile.Write(ref running, false);
        sleeper.Join();
        window.Dispatcher.Hooks.OperationStarted -= began;
        window.Dispatcher.Hooks.OperationCompleted -= ended;
        viewport.AutoTurn = false;
        return result;
    }
}
