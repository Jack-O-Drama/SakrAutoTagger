using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sakr.Scene;

namespace Sakr.App;

/// <summary>
/// Abre a janela de verdade, passa por roupas escolhidas e grava imagens e medidas de velocidade. Serve para conferir o
/// programa num computador sem ninguém clicando. Só escreve na pasta de saída: as decisões e os resultados de verdade não são tocados.
/// </summary>
internal static class SelfTest
{
    private const int TargetTriangles = 230_000;

    public static void Run(string output, string package, string? mods, string[] codes) => Guard(output, log => Steps(output, package, mods, codes, log));

    /// <summary>Abre as roupas direto do Mod Organizer e compara com as do pacote.</summary>
    public static void RunMods(string output, string organizer, string profile, string package) => Guard(output, log => ModSteps(output, organizer, profile, package, log));

    /// <summary>Como no computador de quem nunca usou o programa: sem preferências, sem pacote e sem corpos guardados.</summary>
    public static void RunFirst(string output, string[] plugins) => Guard(output, log => FirstSteps(output, plugins, log));

    internal static async void Guard(string output, Func<Dictionary<string, object?>, Task> steps)
    {
        int exit = 1;
        var log = new Dictionary<string, object?> { ["inicio"] = DateTime.Now.ToString("u") };
        try
        {
            Directory.CreateDirectory(output);
            // Uma pasta nova a cada vez, para uma rodada não aproveitar nada da anterior.
            Settings.Home = Path.GetFullPath(Path.Combine(output, "dados-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            await steps(log);
            exit = 0;
        }
        catch (Exception e) { log["erro"] = e.ToString(); }
        File.WriteAllText(Path.Combine(output, "teste.json"), JsonSerializer.Serialize(log, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Application.Current.Shutdown(exit);
    }

    private static async Task Steps(string output, string package, string? mods, string[] codes, Dictionary<string, object?> log)
    {
        if (codes.Length == 0) throw new ArgumentException("Diga o código de pelo menos uma roupa do pacote, no fim do comando.");
        var window = new MainWindow(null);
        string? failure = null;
        window.Viewport.Failed += message => failure = message;
        window.Show();
        await Idle();
        if (window.Viewport.Renderer is null) throw new InvalidOperationException(failure ?? "O 3D não abriu.");
        log["placa"] = window.Viewport.Renderer.AdapterName;
        log["placaWpf"] = System.Windows.Media.RenderCapability.Tier >> 16;
        log["fotoInicio"] = Photograph(window, output, "00-inicio");

        // Enquanto analisa, a janela precisa continuar respondendo.
        var worst = TimeSpan.Zero;
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;
        var pulse = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        pulse.Tick += (_, _) => { var now = clock.Elapsed; if (now - last > worst) worst = now - last; last = now; };
        pulse.Start();

        await window.OpenAsync(package);
        if (window.Rows.Count == 0) throw new InvalidOperationException("A pasta não abriu: " + window.WelcomeNotice.Text);
        log["roupas"] = window.Rows.Count;
        var chosen = codes.Select(code => window.Rows.FirstOrDefault(row => row.Garment.Code == code) ?? throw new ArgumentException($"Roupa fora do pacote: {code}.")).ToList();

        window.ShowOnly(chosen.ToHashSet());

        // Antes de qualquer foto, porque fotografar também gasta a placa.
        if (chosen.Count > 0) { await Display(window, chosen[0]); log["ritmo"] = await Rhythm(window); }

        var shown = new List<object>();
        foreach (var row in chosen)
        {
            var start = clock.Elapsed;
            await Display(window, row);
            double seconds = (clock.Elapsed - start).TotalSeconds;
            foreach (var (name, yaw) in new[] { ("frente", 0.0), ("costas", 180.0) })
            {
                window.Viewport.Look(yaw, 0);
                window.Viewport.Draw();
                ImageReader.Save(window.Viewport.Renderer!.Capture(), Path.Combine(output, $"{row.Garment.Code}-{name}.png"));
            }
            window.Viewport.Look(0, 0);
            await Idle();
            var photo = Photograph(window, output, $"{row.Garment.Code}-janela");
            shown.Add(new { codigo = row.Garment.Code, segundos = Math.Round(seconds, 2), triangulos = window.Viewport.Shown!.Scene.TriangleCount, corpo = row.Analysis!.Body, sugestoes = row.Summary, foto = photo });
        }
        log["mostradas"] = shown;

        while (window.Done < window.Rows.Count) await Task.Delay(200);
        pulse.Stop();
        log["analiseSegundos"] = Math.Round(clock.Elapsed.TotalSeconds, 1);
        log["maiorTravadaMs"] = Math.Round(worst.TotalMilliseconds);
        log["comProblema"] = window.Rows.Where(row => row.Failure is not null).Select(row => new { row.Garment.Code, row.Failure });

        log["ritmoDepoisDasFotos"] = await Rhythm(window);
        log["esforco"] = Stress(window);
        log["revisao"] = await Review(window, output, chosen);

        if (mods is not null) log["patch"] = await Export(output, mods, chosen);

        // A janela muda de cor e de nome com o SAKR em uso.
        SakrTheme.Choose(Sakr.Review.SakrVersion.Redux);
        window.ShowSakr();
        await Task.Delay(1500);
        Photograph(window, output, "86-janela-redux");
        var change = new SakrWindow([Sakr.Review.SakrVersion.Original], Sakr.Review.SakrVersion.Redux);
        change.Show();
        await Idle();
        Photograph(change, output, "87-trocar-sakr");
        change.Close();
        SakrTheme.Choose(Sakr.Review.SakrVersion.Original);
        window.ShowSakr();
        await Task.Delay(1500);
        Photograph(window, output, "88-janela-original");
        log["sakr"] = new { titulo = window.Title, lembrado = Settings.Load().Sakr?.ToString() };

        // Tamanho, minimizar e voltar.
        (window.Width, window.Height) = (1080, 640);
        await Idle();
        log["fotoPequena"] = Photograph(window, output, "90-pequena");
        window.WindowState = WindowState.Minimized;
        await Task.Delay(500);
        window.WindowState = WindowState.Normal;
        await Task.Delay(500);
        log["fotoRestaurada"] = Photograph(window, output, "91-restaurada");

        using var process = Process.GetCurrentProcess();
        log["memoriaMb"] = process.PrivateMemorySize64 / 1048576;
        window.Close();

        // As decisões precisam continuar no arquivo depois de fechar.
        using var journal = new Sakr.Review.ReviewJournal(Path.Combine(Settings.Home, "decisoes.jsonl"));
        log["decisoesGuardadas"] = new { valendo = journal.Current.Count, ilegiveis = journal.Unreadable };
        log["cacheGuardado"] = File.Exists(Path.Combine(Settings.Home, "analises.json"));
    }

    private static async Task FirstSteps(string output, string[] plugins, Dictionary<string, object?> log)
    {
        // 1. O Mod Organizer é achado sem ninguém apontar.
        log["instancias"] = Anatomy.GameData.Mo2Instance.Installed().Select(instance => $"{instance.Title} em {instance.Base}");
        var window = new MainWindow(null);
        window.Show();
        await Idle();
        Photograph(window, output, "p0-inicio");
        var clock = Stopwatch.StartNew();
        var choosing = new ModsWindow([], null);
        choosing.Show();
        while (choosing.Catalog is null && clock.Elapsed < TimeSpan.FromMinutes(3)) await Task.Delay(200);
        if (choosing.Catalog is not { } catalog) throw new InvalidOperationException("O Mod Organizer não foi lido: " + choosing.Explanation.Text + " " + choosing.Status.Text);
        await Idle();
        Photograph(choosing, output, "p1-mods");
        choosing.Close();
        string[] chosen = plugins.Length > 0 ? plugins : [.. catalog.Mods.Select(mod => mod.Plugin)];

        // 2. Os corpos são montados do CBBE antes da primeira roupa.
        log["cbbe"] = Sakr.Mods.ReferenceBodies.Find(catalog.Instance, catalog.Profile).Select(source => source.Folder);
        clock.Restart();
        await window.OpenModsAsync(catalog, chosen);
        if (window.Rows.Count == 0) throw new InvalidOperationException("As roupas não abriram: " + window.WelcomeNotice.Text);
        log["abrirSegundos"] = Math.Round(clock.Elapsed.TotalSeconds, 1);
        log["corpos"] = Directory.GetDirectories(Path.Combine(Settings.Home, "referencia", "corpos")).ToDictionary(folder => Path.GetFileName(folder),
            folder => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(folder, "shape_0.bin")))));
        while (window.Done < window.Rows.Count && clock.Elapsed < TimeSpan.FromMinutes(25)) await Task.Delay(300);
        log["analise"] = new { roupas = window.Rows.Count, prontas = window.Done, comProblema = window.Rows.Count(row => row.Failure is not null), segundos = Math.Round(clock.Elapsed.TotalSeconds, 1) };
        if (window.Rows.FirstOrDefault(row => row.Analysis is not null) is { } first) await Display(window, first);
        Photograph(window, output, "p2-aberto");
        File.WriteAllText(Path.Combine(output, "sugestoes.json"), JsonSerializer.Serialize(window.Rows.Where(row => row.Analysis is not null).DistinctBy(row => row.Garment.Key)
            .ToDictionary(row => row.Garment.Key, row => string.Join(' ', row.Suggested.Names))));
        window.Close();

        // 3. As mesmas telas nas duas línguas, para ver se algum texto não cabe. As análises já estão guardadas.
        bool before = Words.Language.English;
        foreach (string language in new[] { "pt", "en" })
        {
            Words.Language.English = language == "en";
            clock.Restart();
            var main = new MainWindow(null);
            main.Show();
            while ((main.Rows.Count == 0 || main.Done < main.Rows.Count) && clock.Elapsed < TimeSpan.FromMinutes(5)) await Task.Delay(200);
            var row = main.Rows.Where(row => row.Analysis is not null).MaxBy(row => row.Suggested.Keywords.Count + 3 * row.Analysis!.Suggestions.Doubts.Count)!;
            await Display(main, row);
            Photograph(main, output, $"q1-{language}-principal");
            var list = new ModsWindow([], catalog);
            list.Show();
            await Idle();
            Photograph(list, output, $"q2-{language}-mods");
            list.Close();
            var export = new ExportWindow([.. main.Rows.Where(row => row.Suggested.Keywords.Count > 0).Take(30).Select(row => new Sakr.Export.PatchGarment(row.Garment.Plugin, row.Garment.LocalId, row.Garment.Name, row.Suggested))], 5);
            export.Show();
            await export.ScanAsync(catalog.Instance.Mods);
            await Idle();
            Photograph(export, output, $"q3-{language}-patch");
            export.Close();
            var question = new SakrWindow(Sakr.Export.ModsFolder.FindSakr(catalog.Instance.Mods), Sakr.Review.SakrVersion.Original);
            question.Show();
            await Idle();
            Photograph(question, output, $"q4-{language}-sakr");
            question.Close();
            main.Close();
        }
        Words.Language.English = before;
    }

    private static async Task ModSteps(string output, string organizer, string profile, string package, Dictionary<string, object?> log)
    {
        // 1. O catálogo do perfil inteiro.
        var clock = Stopwatch.StartNew();
        var instance = Anatomy.GameData.Mo2Instance.Open(organizer);
        // Um traço pede o perfil que está aberto no Mod Organizer.
        if (profile == "-") profile = instance.Selected ?? instance.Names[0];
        log["perfil"] = profile;
        var phases = new List<string>();
        var catalog = await Task.Run(() => Sakr.Mods.ModCatalog.Read(instance, profile, text => phases.Add($"{clock.Elapsed.TotalSeconds:0.0} s: {text}")));
        using var process = Process.GetCurrentProcess();
        log["catalogo"] = new { segundos = Math.Round(clock.Elapsed.TotalSeconds, 1), perfilAberto = instance.Selected, perfis = instance.Names.Count, mods = catalog.Mods.Count, roupas = catalog.Mods.Sum(mod => mod.Garments),
            roupasDeMods = catalog.Mods.Where(mod => !mod.IsGame).Sum(mod => mod.Garments), semNome = catalog.Unnamed, acessorios = catalog.Accessories, avisos = catalog.Warnings.Count, primeirosAvisos = catalog.Warnings.Take(25),
            memoriaMb = process.PrivateMemorySize64 / 1048576, etapas = phases.Where((_, i) => i % 5 == 0 || i == phases.Count - 1), lista = catalog.Mods.Select(mod => $"{mod.Plugin}: {mod.Garments}") };

        // 2. A mesma roupa, lida do mod e do pacote, tem de ser igual para o motor.
        var memo = new Sakr.Project.FingerprintMemo(Path.Combine(Settings.Home, "comparacao.json"));
        var library = Sakr.Project.GarmentLibrary.Open(package, memo);
        var analyzer = await Task.Run(() => new Sakr.Project.Analyzer(library.Root));
        string[] plugins = [.. library.Garments.Select(garment => garment.Plugin).Distinct(StringComparer.OrdinalIgnoreCase)];
        var source = catalog.Choose(plugins, memo);
        var fromMods = source.Garments.ToDictionary(garment => garment.Key);
        var compared = await Task.Run(() => library.Garments.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount / 2)).Select(garment =>
        {
            if (!fromMods.TryGetValue(garment.Key, out var other)) return (garment.Key, garment.Name, Result: "fora do perfil ou da lista", Suggested: "");
            try
            {
                var (a, b) = (library.Load(garment, analyzer.Skin), source.Load(other, analyzer.Skin));
                                static string Seen(Sakr.Project.GarmentAnalysis analysis) => string.Join(',', analysis.Suggestions.Suggestions.Select(s => s.Keyword.Name).Order(StringComparer.Ordinal));
                string before = Seen(analyzer.Analyze(a.Asset));
                if (a.Fingerprint == b.Fingerprint && garment.ReplacesBody == other.ReplacesBody) return (garment.Key, garment.Name, Result: "igual", Suggested: before);
                string now = Seen(analyzer.Analyze(b.Asset));
                return (garment.Key, garment.Name, Result: $"[{(before == now ? "mesma sugestão" : $"sugeria {before}, sugere {now}")}] " + Difference(a.Asset, b.Asset) + (garment.ReplacesBody != other.ReplacesBody ? " slot 33" : ""), Suggested: before);
            }
            catch (Exception e) when (e is not OutOfMemoryException) { return (garment.Key, garment.Name, Result: "erro: " + e.Message, Suggested: ""); }
        }).ToArray());
        log["comparacao"] = new { pacote = compared.Length, iguais = compared.Count(item => item.Result == "igual"), outras = compared.Where(item => item.Result != "igual").Select(item => $"{item.Key} {item.Name}: {item.Result}"),
            mesmaForma = compared.Count(item => item.Result.Contains("só a transparência")), mesmaSugestao = compared.Count(item => item.Result.StartsWith("[mesma")), lembradas = compared.Count(item => item.Result == "igual" && source.Recall(fromMods[item.Key]) is not null) };

        // 3. Decisões antigas, gravadas com a impressão dos arquivos do pacote, continuam valendo.
        var known = compared.Where(item => item.Result == "igual" || item.Result.StartsWith('[')).ToDictionary(item => item.Key);
        // Outra malha, ou outra sugestão, tem de pedir nova conferência. Só a transparência diferente, não.
        var expected = known.Values.Where(item => item.Result == "igual" || item.Result.StartsWith("[mesma sugestão] só a transparência")).Select(item => item.Key).ToHashSet();
        using (var journal = new Sakr.Review.ReviewJournal(Path.Combine(Settings.Home, "decisoes.jsonl")))
            journal.Record([.. library.Garments.Where(garment => known.ContainsKey(garment.Key)).Select(garment => new Sakr.Review.Decision(garment.Key, Sakr.Review.ReviewStatus.Approved, Sakr.Review.KeywordChoice.None,
                Sakr.Project.GarmentLibrary.Fingerprint(garment.Folder), known[garment.Key].Suggested.Split(',', StringSplitOptions.RemoveEmptyEntries), DateTimeOffset.Now, "teste"))]);
        (Settings.Load() with { LastFolder = library.Root, Organizer = instance.Root, Profile = catalog.Profile, ModsFolder = instance.Mods }).Save();

        var choosing = new ModsWindow([.. plugins], catalog);
        choosing.Show();
        await Idle();
        log["fotoEscolha"] = Photograph(choosing, output, "m0-escolha");
        log["marcados"] = choosing.Chosen.Count;
        choosing.Close();

        // 4. Todas as roupas de mods do perfil, na janela de verdade.
        var window = new MainWindow(null);
        string? failure = null;
        window.Viewport.Failed += message => failure = message;
        window.Show();
        await Idle();
        if (window.Viewport.Renderer is null) throw new InvalidOperationException(failure ?? "O 3D não abriu.");
        log["fotoInicio"] = Photograph(window, output, "m1-inicio");
        clock.Restart();
        await window.OpenModsAsync(catalog, [.. catalog.Mods.Where(mod => !mod.IsGame).Select(mod => mod.Plugin)]);
        if (window.Rows.Count == 0) throw new InvalidOperationException("Os mods não abriram: " + window.WelcomeNotice.Text);
        log["abrirSegundos"] = Math.Round(clock.Elapsed.TotalSeconds, 1);

        var worst = TimeSpan.Zero;
        var last = clock.Elapsed;
        var pulse = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        pulse.Tick += (_, _) => { var now = clock.Elapsed; if (now - last > worst) worst = now - last; last = now; };
        pulse.Start();
        var rows = window.Rows.Where(row => known.ContainsKey(row.Garment.Key)).OrderBy(row => row.Garment.Key, StringComparer.Ordinal).ToArray();
        var shown = rows.Where((_, i) => i % Math.Max(1, rows.Length / 6) == 0).Take(6).ToArray();
        if (shown.Length > 0) { await Display(window, shown[0]); log["ritmoNaAnalise"] = await Rhythm(window); }
        foreach (var row in shown)
        {
            await Display(window, row);
            window.Viewport.Draw();
            ImageReader.Save(window.Viewport.Renderer!.Capture(), Path.Combine(output, $"m-{row.Garment.LocalId}-mod.png"));
        }
        var limit = TimeSpan.FromMinutes(25);
        while (window.Done < window.Rows.Count && clock.Elapsed < limit) await Task.Delay(300);
        pulse.Stop();
        process.Refresh();
        log["analise"] = new { roupas = window.Rows.Count, prontas = window.Done, segundos = Math.Round(clock.Elapsed.TotalSeconds, 1), maiorTravadaMs = Math.Round(worst.TotalMilliseconds), memoriaMb = process.PrivateMemorySize64 / 1048576,
            impressoesDiferentes = window.Rows.Where(row => row.Analysis is not null).Select(row => row.Fingerprint).Distinct().Count(),
            semSugestao = window.Rows.Count(row => row.Analysis is not null && row.Suggested.Keywords.Count == 0),
            comProblema = window.Rows.Count(row => row.Failure is not null),
            problemas = window.Rows.Where(row => row.Failure is not null).GroupBy(row => $"{row.Garment.Plugin}: {System.Text.RegularExpressions.Regex.Replace(row.Failure!, "meshes/[^ ]+( [^ ]+)*?[.]nif", "X.nif")}").OrderByDescending(group => group.Count()).Take(30).Select(group => $"{group.Count()}x {group.Key}") };
        log["aprovadasReconhecidas"] = new { decididas = known.Count, esperadas = expected.Count, reconhecidas = rows.Count(row => row.State == RowState.Approved),
            trocadas = rows.Where(row => row.State == RowState.Approved != expected.Contains(row.Garment.Key)).Select(row => $"{row.Garment.Key} {row.State}") };
        log["ritmoDepois"] = await Rhythm(window);
        await Idle();
        log["fotoMods"] = Photograph(window, output, "m2-mods");
        window.Close();

        // 5. Segunda abertura: nada mudou, então nada precisa ser lido nem medido de novo.
        clock.Restart();
        var again = new MainWindow(null);
        again.Show();
        while ((again.Rows.Count == 0 || again.Done < again.Rows.Count) && clock.Elapsed < TimeSpan.FromMinutes(5)) await Task.Delay(200);
        log["segundaAbertura"] = new { segundos = Math.Round(clock.Elapsed.TotalSeconds, 1), prontas = again.Done, de = again.Rows.Count, aviso = again.WelcomeNotice.Text };
        again.Close();
    }

    private static string Difference(Sakr.Project.GarmentAsset a, Sakr.Project.GarmentAsset b)
    {
        var (x, y) = (a.Model.Parts, b.Model.Parts);
        if (x.Count != y.Count) return $"{x.Count} partes no pacote e {y.Count} no mod";
        var found = new List<string>();
        if (a.HeelHeight != b.HeelHeight) found.Add($"salto {a.HeelHeight} e {b.HeelHeight}");
        for (int i = 0; i < x.Count; i++)
        {
            string Part(string what) => $"{x[i].Mesh.Name}: {what}";
            if (!x[i].Mesh.Positions.SequenceEqual(y[i].Mesh.Positions) || !x[i].Mesh.Triangles.SequenceEqual(y[i].Mesh.Triangles)) found.Add(Part("malha"));
            else if (!x[i].Mesh.Uvs.SequenceEqual(y[i].Mesh.Uvs)) found.Add(Part("uv"));
            if (x[i].Role != y[i].Role) found.Add(Part($"papel {x[i].Role} e {y[i].Role}"));
            var (m, n) = (x[i].Material with { AlphaMap = null }, y[i].Material with { AlphaMap = null });
            if (x[i].Role != Anatomy.Contracts.PartRole.Skin && m != n) found.Add(Part($"material {m} e {n}"));
        }
        if (found.Count > 0) return string.Join("; ", found);
        return "só a transparência difere: " + string.Join("; ", x.Zip(y).Where(pair => pair.First.Role != Anatomy.Contracts.PartRole.Skin && pair.First.Material.AlphaMap is not null && pair.Second.Material.AlphaMap is not null).Select(pair =>
        {
            var (m, n) = (pair.First.Material.AlphaMap!, pair.Second.Material.AlphaMap!);
            long total = 0, crossed = 0, count = 0;
            for (int v = 0; v < 256; v++)
                for (int u = 0; u < 256; u++)
                {
                    int p = m[(u * 2 + 1) * m.Width / 512, (v * 2 + 1) * m.Height / 512], q = n[(u * 2 + 1) * n.Width / 512, (v * 2 + 1) * n.Height / 512], limit = pair.First.Material.AlphaThreshold;
                    (total, count) = (total + Math.Abs(p - q), count + 1);
                    if (p >= limit != q >= limit) crossed++;
                }
            return (Text: $"{pair.First.Mesh.Name} {m.Width}x{m.Height} e {n.Width}x{n.Height}, diferença média {total / (double)count:0.0} de 255, {100.0 * crossed / count:0.0}% dos pontos mudam de lado", Any: total > 0 || m.Width != n.Width);
        }).Where(item => item.Any).Select(item => item.Text));
    }

    /// Passa pela revisão com os mesmos cliques de uma pessoa. Lança um erro no primeiro resultado diferente do esperado.
    private static async Task<object> Review(MainWindow window, string output, IReadOnlyList<GarmentRow> rows)
    {
        if (rows.Count < 3) return "precisa de pelo menos três roupas";
        void Expect(bool condition, string what) { if (!condition) throw new InvalidOperationException("Revisão: " + what); }
        static void Click(System.Windows.Controls.Primitives.ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, button));
        async Task Chip(string name)
        {
            await Idle();
            Click(Find(window.Groups, name) ?? throw new InvalidOperationException($"Revisão: não achei o botão {name}."));
            await Idle();
        }

        var first = window.Garments.Items.Cast<GarmentRow>().First();
        await Display(window, first);
        var suggested = first.Choice;
        Expect(first.State == RowState.Pending, "começa por conferir");
        string chosen = suggested.Names.First(name => Sakr.Classification.SakrCatalog.Named(name).IsBase);
        string other = Sakr.Classification.SakrCatalog.All.First(k => k.IsBase && k.Name != chosen && k.Group == Sakr.Classification.SakrCatalog.Named(chosen).Group).Name;
        await Chip(other);
        Expect(first.Choice.Names.Contains(other) && !first.Choice.Names.Contains(chosen) && first.State == RowState.Edited, "trocar a base");
        Expect(Find(window.Groups, other)!.IsChecked == true && Find(window.Groups, chosen)!.IsChecked == false, "os botões mostram a troca");
        Photograph(window, output, "80-mudada");
        Click(window.UndoButton);
        Expect(first.Choice.Equals(suggested) && first.State == RowState.Pending, "desfazer a troca");
        await Chip(other);
        Click(window.Restore);
        Expect(first.Choice.Equals(suggested) && first.State == RowState.Pending, "voltar para a sugestão");

        Click(window.Approve);
        await Idle();
        Expect(first.State == RowState.Approved && !ReferenceEquals(window.Garments.SelectedItem, first), "aprovar e ir para a próxima");
        window.FilterPending.IsChecked = true;
        await Idle();
        Expect(!window.Garments.Items.Contains(first), "o filtro esconde a aprovada");
        Click(window.Approve);
        await Idle();
        Expect(window.Garments.Items.Count == rows.Count - 2, "aprovar tira da lista por conferir");
        Photograph(window, output, "81-por-conferir");
        Click(window.UndoButton);
        await Idle();
        Expect(window.Garments.Items.Count == rows.Count - 1, "desfazer devolve para a lista");
        window.FilterAll.IsChecked = true;
        await Display(window, first);
        Photograph(window, output, "82-aprovada");
        return "certa";
    }

    /// Monta o patch das roupas pedidas, como se estivessem aprovadas, e grava na pasta de dados do teste. Só lê os mods.
    private static async Task<object> Export(string output, string mods, IReadOnlyList<GarmentRow> rows)
    {
        var window = new ExportWindow([.. rows.Select(row => new Sakr.Export.PatchGarment(row.Garment.Plugin, row.Garment.LocalId, row.Garment.Name, row.Suggested))], 0);
        window.Show();
        var clock = Stopwatch.StartNew();
        await window.ScanAsync(mods);
        double seconds = clock.Elapsed.TotalSeconds;
        if (window.Plan is not { } plan) throw new InvalidOperationException("Patch: " + window.Explanation.Text);
        await Idle();
        Photograph(window, output, "83-patch");
        // O mesmo patch para o outro SAKR: as roupas são as mesmas, só mudam os códigos.
        window.ForRedux.IsChecked = true;
        window.ForRedux.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, window.ForRedux));
        await Idle();
        Photograph(window, output, "84-patch-redux");
        var redux = new { entraram = window.Plan!.RuleCount, avisos = window.Plan.Warnings, lembrado = Settings.Load().Sakr?.ToString() };
        window.ForOriginal.IsChecked = true;
        window.ForOriginal.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, window.ForOriginal));
        var question = new SakrWindow(Sakr.Export.ModsFolder.FindSakr(mods));
        question.Show();
        await Idle();
        Photograph(question, output, "85-qual-sakr");
        question.Close();
        // Todas, mesmo as que já têm patch: aqui interessa o arquivo, e ele não será instalado.
        window.IncludePatched.IsChecked = true;
        window.IncludePatched.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, window.IncludePatched));
        string folder = window.Plan!.RuleCount > 0 ? window.Plan.Save(Settings.Home, DateTime.Now) : "";
        var result = new { segundos = Math.Round(seconds, 1), entraram = plan.RuleCount, arquivos = plan.Files.Count, rascunho = plan.IsDraft, avisos = plan.Warnings,
            deFora = plan.LeftOut.Select(item => $"{item.Garment.Name}: {item.Reason}"), comAsQueJaTem = window.Plan.RuleCount, gravadoEm = folder, redux };
        window.Close();
        return result;
    }

    private static System.Windows.Controls.Primitives.ToggleButton? Find(DependencyObject parent, string keyword)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is System.Windows.Controls.Primitives.ToggleButton { DataContext: ChipView chip } button && chip.Keyword.Name == keyword) return button;
            if (Find(child, keyword) is { } found) return found;
        }
        return null;
    }

    internal static async Task Display(MainWindow window, GarmentRow row)
    {
        var done = new TaskCompletionSource();
        void Finish(GarmentRow displayed) { if (ReferenceEquals(displayed, row)) done.TrySetResult(); }
        window.Displayed += Finish;
        try
        {
            // Escolher a que já está escolhida não avisaria de novo.
            window.Garments.SelectedItem = null;
            window.Select(row);
            if (await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(60))) != done.Task)
                throw new TimeoutException($"A roupa {row.Garment.Code} não apareceu em 60 s. {row.Failure}");
        }
        finally { window.Displayed -= Finish; }
    }

    /// Como no uso normal: um quadro por atualização do monitor, girando sozinha.
    private static async Task<object> Rhythm(MainWindow window)
    {
        window.Viewport.AutoTurn = true;
        await Task.Delay(500);
        long before = window.Viewport.FramesDrawn;
        (window.Viewport.WorstInterval, window.Viewport.WorstDraw) = (TimeSpan.Zero, TimeSpan.Zero);
        var processor = Process.GetCurrentProcess().TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        await Task.Delay(4000);
        double seconds = clock.Elapsed.TotalSeconds;
        long frames = window.Viewport.FramesDrawn - before;
        window.Viewport.AutoTurn = false;
        return new { quadrosPorSegundo = Math.Round(frames / seconds, 1), piorIntervaloMs = Math.Round(window.Viewport.WorstInterval.TotalMilliseconds, 1),
            piorDesenhoMs = Math.Round(window.Viewport.WorstDraw.TotalMilliseconds, 1), piorEntregaMs = Math.Round(window.WorstDelivery.TotalMilliseconds, 1),
            nucleosOcupados = Math.Round((Process.GetCurrentProcess().TotalProcessorTime - processor).TotalSeconds / seconds, 1), nucleos = Environment.ProcessorCount };
    }

    /// Cena repetida até passar de 230 mil triângulos, em 1920 × 1080, sem esperar o monitor.
    private static object Stress(MainWindow window)
    {
        var (viewport, renderer) = (window.Viewport, window.Viewport.Renderer!);
        var scene = viewport.Shown?.Scene ?? throw new InvalidOperationException("Escolha pelo menos uma roupa para o teste de esforço.");
        var parts = scene.Garment.Where(part => part.Indices.Length > 0).ToList();
        int copy = 0;
        while (parts.Sum(part => part.Indices.Length / 3) < TargetTriangles)
        {
            copy++;
            parts.AddRange(scene.Garment.Where(part => part.Indices.Length > 0).Select(part => part with
                { Vertices = [.. part.Vertices.Select(v => v with { Position = v.Position + new Vector3(copy * 3, 0, 0) })] }));
        }
        var heavy = scene with { Garment = parts };
        var (width, height) = (renderer.Width, renderer.Height);
        using var gpu = renderer.Upload(heavy, ImageReader.Read);
        renderer.Resize(1920, 1080);
        const int frames = 600;
        void Frame(int i) { viewport.Camera.Look(i * .6, 10); renderer.Render(gpu, viewport.Camera, new(.49f, .53f, .55f), true, true); }
        for (int i = 0; i < 30; i++) Frame(i);
        renderer.Capture();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < frames; i++) Frame(i);
        // Ler a imagem obriga a placa a terminar o que está na fila.
        renderer.Capture();
        double seconds = clock.Elapsed.TotalSeconds;
        viewport.Camera.Look(0, 0);
        renderer.Resize(width, height);
        viewport.Draw();
        return new { triangulos = heavy.TriangleCount, resolucao = "1920x1080", quadrosPorSegundo = Math.Round(frames / seconds) };
    }

    internal static async Task Idle()
    {
        await Task.Delay(250);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// Duas fotos. "tela" copia o que está no monitor, que é a prova. "desenho" pede ao WPF para desenhar a janela à parte e
    /// encaixa o 3D, o que mostra o leiaute mesmo quando a tela não pode ser copiada.
    /// </summary>
    internal static object Photograph(Window window, string output, string name)
    {
        var content = (FrameworkElement)window.Content;
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        var target = new RenderTargetBitmap((int)(content.ActualWidth * scale.DpiScaleX), (int)(content.ActualHeight * scale.DpiScaleY), 96 * scale.DpiScaleX, 96 * scale.DpiScaleY,
            System.Windows.Media.PixelFormats.Pbgra32);
        void Add(Action<System.Windows.Media.DrawingContext> draw)
        {
            var layer = new System.Windows.Media.DrawingVisual();
            using (var context = layer.RenderOpen()) draw(context);
            target.Render(layer);
        }
        Add(context => context.DrawRectangle(window.Background, null, new(0, 0, content.ActualWidth, content.ActualHeight)));
        target.Render(content);
        if (window is MainWindow { Viewport: { IsVisible: true, Renderer: { } renderer, Shown: not null } viewport })
        {
            viewport.Draw();
            var image = renderer.Capture();
            var corner = viewport.TransformToAncestor(content).Transform(new System.Windows.Point());
            Add(context => context.DrawImage(BitmapSource.Create(image.Width, image.Height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, image.Data, image.Width * 4),
                new System.Windows.Rect(corner, viewport.RenderSize)));
        }
        ImageReader.Save(target, Path.Combine(output, name + "-desenho.png"));

        try
        {
            // Canto de baixo à esquerda: barra de andamento ou tela de início. Os dois são escuros no tema.
            var (screen, pixel) = CopyScreen(window, content);
            ImageReader.Save(screen, Path.Combine(output, name + "-tela.png"));
            return new { copiada = true, cantoInferior = $"#{pixel:X6}", painelEscuro = (pixel >> 16 & 255) < 100 && (pixel >> 8 & 255) < 100 && (pixel & 255) < 100 };
        }
        catch (Exception e) { return new { copiada = false, motivo = e.Message }; }
    }

    private static (BitmapSource Image, int Pixel) CopyScreen(Window window, FrameworkElement content)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        window.Topmost = true;
        window.Activate();
        // O monitor só mostra o quadro novo depois que o Windows compõe a tela.
        Native.DwmFlush();
        Native.DwmFlush();
        if (!Native.GetWindowRect(handle, out var area)) throw new System.ComponentModel.Win32Exception();
        int width = area.Right - area.Left, height = area.Bottom - area.Top;
        nint screen = Native.GetDC(0), memory = Native.CreateCompatibleDC(screen), bitmap = Native.CreateCompatibleBitmap(screen, width, height);
        nint previous = Native.SelectObject(memory, bitmap);
        try
        {
            bool copied = Native.BitBlt(memory, 0, 0, width, height, screen, area.Left, area.Top, 0x40CC0020);
            int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            Native.SelectObject(memory, previous);
            if (!copied) throw new System.ComponentModel.Win32Exception(error);
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var corner = content.PointToScreen(new System.Windows.Point(4, content.ActualHeight - 4));
            var pixel = new byte[4];
            new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgr32, null, 0)
                .CopyPixels(new Int32Rect((int)corner.X - area.Left, (int)corner.Y - area.Top, 1, 1), pixel, 4, 0);
            return (image, pixel[2] << 16 | pixel[1] << 8 | pixel[0]);
        }
        finally
        {
            Native.DeleteObject(bitmap);
            Native.DeleteDC(memory);
            _ = Native.ReleaseDC(0, screen);
            window.Topmost = false;
        }
    }
}
