using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Anatomy.GameData;
using Sakr.Mods;
using Sakr.Project;

namespace Sakr.App;

/// <summary>Passa pela conferência em lote com as roupas de um perfil de verdade, num caderno de decisões só do teste.</summary>
internal static class BatchTest
{
    public static void Run(string output, string organizer, string profile, string package) => SelfTest.Guard(output, log => Steps(output, organizer, profile, package, log));

    /// <summary>Grava todas as páginas como imagem, sem aprovar nada, para avaliar o gerador em mods que ele nunca viu.</summary>
    /// <param name="hidden">Plugins que não podem aparecer, porque vão servir de prova para a próxima versão do gerador.</param>
    public static void Sheets(string output, string organizer, string profile, string package, string[] hidden) => SelfTest.Guard(output, async log =>
    {
        var window = await OpenAsync(organizer, profile, package, log, hidden);
        using var studio = new PhotoStudio(window.Source!, window.Analyzer!, Path.Combine(Settings.Home, "fotos"));
        var batch = window.BatchWith(studio);
        batch.Show();
        var list = new List<string> { "parte;pagina;posicao;plugin;id;nome;sugestao;avisos" };
        var pages = new Dictionary<string, int>();
        foreach (var part in new[] { Trust.Likely, Trust.Nothing, Trust.Doubtful, Trust.Unknown })
        {
            batch.Open(part);
            pages[part.ToString()] = batch.PageCount;
            for (int page = 1; page <= batch.PageCount; page++)
            {
                for (var wait = Stopwatch.StartNew(); !batch.Shown.All(tile => tile.IsReady) && wait.Elapsed < TimeSpan.FromSeconds(40);) await Task.Delay(15);
                await SelfTest.Idle();
                var content = (System.Windows.FrameworkElement)batch.Content;
                var image = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                image.Render(content);
                var encoder = new JpegBitmapEncoder { QualityLevel = 82 };
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var file = File.Create(Path.Combine(output, $"{part}-{page:000}.jpg"))) encoder.Save(file);
                for (int i = 0; i < batch.Shown.Count; i++)
                {
                    var row = batch.Shown[i].Row;
                    list.Add(string.Join(';', new[] { part.ToString(), page.ToString(), (i + 1).ToString(), row.Plugin, row.Garment.LocalId, row.Title, string.Join(' ', row.Suggested.Names), string.Join(" / ", row.Analysis!.Suggestions.Doubts) }.Select(cell => '"' + cell.Replace("\"", "\"\"") + '"')));
                }
                batch.Skip();
            }
        }
        File.WriteAllLines(Path.Combine(output, "lista.csv"), list, new System.Text.UTF8Encoding(true));
        log["paginas"] = pages;
        log["naLista"] = list.Count - 1;
        batch.Close();
        window.Close();
    });

    private static async Task<MainWindow> OpenAsync(string organizer, string profile, string package, Dictionary<string, object?> log, params string[] hidden)
    {
        (Settings.Load() with { LastFolder = Path.GetFullPath(package) }).Save();
        var window = new MainWindow(null);
        // Com a última pasta preenchida, só o Mod Organizer é aberto: nada é reaberto sozinho sem OpensMods.
        window.Show();
        await SelfTest.Idle();
        var catalog = await Task.Run(() => ModCatalog.Read(Mo2Instance.Open(organizer), profile));
        var unknown = hidden.Except(catalog.Mods.Select(mod => mod.Plugin), StringComparer.OrdinalIgnoreCase).ToArray();
        // Um nome escrito errado mostraria justamente o que não pode ser visto.
        if (unknown.Length > 0) throw new ArgumentException("Não achei no perfil: " + string.Join(", ", unknown));
        log["escondidos"] = hidden;
        await window.OpenModsAsync(catalog, [.. catalog.Mods.Where(mod => !mod.IsGame).Select(mod => mod.Plugin).Except(hidden, StringComparer.OrdinalIgnoreCase)]);
        if (window.Rows.Count == 0) throw new InvalidOperationException("Os mods não abriram: " + window.WelcomeNotice.Text);
        var clock = Stopwatch.StartNew();
        while (window.Done < window.Rows.Count && clock.Elapsed < TimeSpan.FromMinutes(10)) await Task.Delay(200);
        log["roupas"] = window.Rows.Count;
        log["partes"] = window.Rows.Where(row => row.Analysis is not null).GroupBy(row => ReviewBatch.Of(row.Analysis!)).ToDictionary(group => group.Key.ToString(), group => group.Count());

        return window;
    }

    private static async Task Steps(string output, string organizer, string profile, string package, Dictionary<string, object?> log)
    {
        var window = await OpenAsync(organizer, profile, package, log);
        var clock = Stopwatch.StartNew();
        using var studio = new PhotoStudio(window.Source!, window.Analyzer!, Path.Combine(Settings.Home, "fotos"));
        var batch = window.BatchWith(studio);
        var worst = TimeSpan.Zero;
        var last = clock.Elapsed;
        var pulse = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        pulse.Tick += (_, _) => { var now = clock.Elapsed; if (now - last > worst) worst = now - last; last = now; };
        pulse.Start();
        batch.Show();
        var parts = new Dictionary<string, object>();
        log["conferencia"] = parts;
        foreach (var part in new[] { Trust.Likely, Trust.Nothing, Trust.Doubtful })
        {
            batch.Open(part);
            int pages = batch.PageCount, failed = 0;
            var waits = new List<double>();
            for (int page = 0; page < Math.Min(pages, 4); page++)
            {
                var wait = Stopwatch.StartNew();
                while (!batch.Shown.All(tile => tile.IsReady) && wait.Elapsed < TimeSpan.FromSeconds(40)) await Task.Delay(20);
                waits.Add(Math.Round(wait.Elapsed.TotalSeconds, 2));
                failed += batch.Shown.Count(tile => tile.IsReady && tile.Photo is null);
                if (page == 1) batch.Shown[0].IsIn = false;
                await SelfTest.Idle();
                // Gravar a imagem é do teste, e não conta como travada da janela.
                pulse.Stop();
                if (page < 2) SelfTest.Photograph(batch, output, $"lote-{part}-{page + 1}");
                last = clock.Elapsed;
                pulse.Start();
                // O tempo que alguém levaria olhando, para as próximas páginas se adiantarem.
                await Task.Delay(1500);
                batch.Approve();
            }
            parts[part.ToString()] = new { paginas = pages, esperaPorPaginaSegundos = waits, semFoto = failed };
        }

        // Aprovar, desfazer e tirar uma da página, pelos mesmos caminhos dos botões.
        batch.Open(Trust.Likely);
        while (!batch.Shown.All(tile => tile.IsReady)) await Task.Delay(20);
        var rows = batch.Shown.Select(tile => tile.Row).ToArray();
        batch.Shown[^1].IsIn = false;
        batch.Approve();
        bool approved = rows[..^1].All(row => row.State == RowState.Approved && row.Choice.Equals(row.Suggested)) && rows[^1].State == RowState.Pending;
        batch.Undo();
        bool undone = rows.All(row => row.State == RowState.Pending) && batch.Shown.Select(tile => tile.Row).SequenceEqual(rows);
        log["aprovarEDesfazer"] = approved && undone ? "certo" : $"errado: aprovou {approved}, desfez {undone}";
        pulse.Stop();
        log["maiorTravadaMs"] = Math.Round(worst.TotalMilliseconds);
        string photos = Path.Combine(Settings.Home, "fotos");
        log["fotos"] = new { quantas = Directory.GetFiles(photos).Length, mb = Math.Round(Directory.GetFiles(photos).Sum(file => new FileInfo(file).Length) / 1048576.0, 1) };
        foreach (string file in Directory.GetFiles(photos).Take(3)) File.Copy(file, Path.Combine(output, "exemplo-" + Path.GetFileName(file)), true);
        batch.Close();
        await SelfTest.Idle();
        log["fotoPrincipal"] = SelfTest.Photograph(window, output, "lote-principal");
        window.Close();
    }
}
