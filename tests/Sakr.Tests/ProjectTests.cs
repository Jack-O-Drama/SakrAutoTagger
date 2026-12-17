using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Anatomy.Contracts;
using Sakr.Classification;
using Sakr.Project;
using Sakr.Scene;

/// Pacote de mentira numa pasta temporária: um corpo em forma de tubo e as roupas que o teste pedir.
sealed class FakePackage : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "sakr-teste-" + Guid.NewGuid().ToString("N"));

    public FakePackage(params string[] garments)
    {
        Tube(Path.Combine("corpos", "CBBEBody"), 8, 0, 120, body: true);
        foreach (string garment in garments) Tube(garment, 8.4, 60, 100);
    }

    public string Folder(string name) => Path.Combine(Root, name);

    public void Tube(string name, double radius, double bottom, double top, bool body = false)
    {
        const int sides = 24, rows = 20;
        var (positions, normals, uvs, triangles) = (new List<float>(), new List<float>(), new List<float>(), new List<int>());
        for (int r = 0; r <= rows; r++)
            for (int s = 0; s < sides; s++)
            {
                double angle = 2 * Math.PI * s / sides;
                positions.AddRange([(float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle)), (float)(bottom + (top - bottom) * r / rows)]);
                normals.AddRange([(float)Math.Cos(angle), (float)Math.Sin(angle), 0]);
                uvs.AddRange([(float)s / sides, (float)r / rows]);
                if (r == rows) continue;
                int a = r * sides + s, b = r * sides + (s + 1) % sides;
                triangles.AddRange([a, b, b + sides, a, b + sides, a + sides]);
            }
        int count = positions.Count / 3;
        Directory.CreateDirectory(Folder(name));
        using (var file = File.Create(Path.Combine(Folder(name), "shape_0.bin")))
        {
            foreach (var floats in new[] { positions, normals, uvs }) file.Write(MemoryMarshal.AsBytes<float>(floats.ToArray()));
            file.Write(new byte[count * 24]);
            file.Write(MemoryMarshal.AsBytes<int>(triangles.ToArray()));
        }
        var shape = new
        {
            index = 0, name = "tubo", vertexCount = count, triangleCount = triangles.Count / 3, bindOffset = new[] { 0, 0, 0 }, alphaTest = false, alphaBlend = false,
            alphaThreshold = 128, materialAlpha = 1, uvOffset = new[] { 0, 0 }, uvScale = new[] { 1, 1 }, twoSided = true, material = "pano.bgsm", texturePath = "pano_d.dds",
        };
        object meta = body ? new { key = Path.GetFileName(name), shapes = new[] { shape }, regions = Enumerable.Repeat("cintura", count) } : new { key = name, shapes = new[] { shape }, heelHeight = (double?)null };
        File.WriteAllText(Path.Combine(Folder(name), "meta.json"), JsonSerializer.Serialize(meta));
    }

    public void Dispose() => Directory.Delete(Root, true);
}

public sealed class LibraryTests
{
    public void ReadsNamesAndSkipsWhatTheListsSay()
    {
        using var package = new FakePackage("aaa", "bbb", "ccc");
        File.WriteAllText(package.Folder("fora.json"), "[\"bbb\"]");
        File.WriteAllText(package.Folder("slot33.json"), "[\"ccc\"]");
        File.WriteAllText(package.Folder("chaves.csv"), "﻿code;mod_pasta;plugin;id_local;familia;editor_id;nome;autor\r\n\"ccc\";\"Mod; com \"\"aspas\"\"\";\"Z.esp\";1;f;Ed;\"Vestido\";\"Autora\"\r\n");
        var library = GarmentLibrary.Open(package.Root);
        Check.Equal("aaa,ccc", string.Join(',', library.Garments.Select(g => g.Code)), "peças");
        var dress = library.Garments[1];
        Check.Equal("Vestido|Mod; com \"aspas\"|Z.esp|Autora|True", $"{dress.Name}|{dress.Mod}|{dress.Plugin}|{dress.Author}|{dress.ReplacesBody}", "dados da peça");
        Check.Equal("aaa", library.Garments[0].Name, "sem nome, mostra o código");
    }

    public void WrongFoldersAreExplained()
    {
        using var package = new FakePackage();
        Check.Throws<InvalidDataException>(() => GarmentLibrary.Open(package.Root), "sem roupas");
        Check.Throws<InvalidDataException>(() => GarmentLibrary.Open(package.Folder("corpos")), "sem corpo de referência");
        Check.Throws<InvalidDataException>(() => GarmentLibrary.Open(package.Folder("nada")), "pasta que não existe");
    }

    /// As decisões antigas guardam a impressão dos arquivos do pacote. Depois de aberto uma vez, a roupa aprovada continua aprovada.
    public void OldApprovalsSurviveTheNewFingerprint()
    {
        using var package = new FakePackage("aaa", "bbb");
        string file = Path.Combine(package.Root, "guardado", "impressoes.json"), decided = GarmentLibrary.Fingerprint(package.Folder("aaa"));
        var memo = new FingerprintMemo(file);
        var library = GarmentLibrary.Open(package.Root, memo);
        var skin = new Analyzer(package.Root).Skin;
        Check.True(library.Recall(library.Garments[0]) is null, "ninguém leu ainda");
        string fingerprint = library.Load(library.Garments[0], skin).Fingerprint;
        Check.True(GarmentFingerprint.IsCurrent(fingerprint) && !GarmentFingerprint.IsCurrent(decided), "dá para distinguir as duas");
        Check.Equal(fingerprint, library.Load(library.Garments[1], skin).Fingerprint, "duas roupas iguais com nomes diferentes");
        memo.Save();
        var again = new FingerprintMemo(file);
        Check.Equal(fingerprint, GarmentLibrary.Open(package.Root, again).Recall(library.Garments[0]), "lembra sem ler de novo");
        Check.True(again.Compare(decided, fingerprint) == SameGarment.Yes, "a decisão antiga vale");
        package.Tube("aaa", 9, 60, 100);
        Check.True(library.Recall(library.Garments[0]) is null, "arquivo mudado obriga a ler");
        Check.True(again.Compare(decided, library.Load(library.Garments[0], skin).Fingerprint) == SameGarment.No, "roupa mudada pede conferência");
        File.WriteAllText(file, "{ estragado");
        Check.True(new FingerprintMemo(file).Find(decided) is null, "arquivo estragado só lê de novo");
    }

    /// Na T13, 28 roupas aprovadas pediram nova conferência porque outro perfil tinha texturas do jogo diferentes.
    public void FingerprintTellsShapeFromTransparency()
    {
        static string Of(byte alpha, float width, PartRole role = PartRole.Unknown) => GarmentFingerprint.Of(new(new("x", [new(new("pano", [0, 0, 0, width, 0, 0, 0, 1, 0], [0, 1, 2], [0, 0, 1, 0, 0, 1]),
            new() { AlphaTest = true, AlphaMap = new(1, 1, [alpha]) }, role)]), [], null));
        string a = Of(10, 1);
        Check.Equal(SameGarment.Yes, GarmentFingerprint.Compare(a, Of(10, 1)), "igual");
        Check.Equal(SameGarment.SameShape, GarmentFingerprint.Compare(a, Of(11, 1)), "outra transparência");
        Check.Equal(SameGarment.No, GarmentFingerprint.Compare(a, Of(10, 2)), "outra malha");
        Check.Equal(SameGarment.Yes, GarmentFingerprint.Compare(Of(10, 1, PartRole.Skin), Of(99, 1, PartRole.Skin)), "outra textura de pele");
        Check.Equal(SameGarment.Yes, GarmentFingerprint.Compare(GarmentFingerprint.Exact(a), a), "impressão da versão anterior");
        Check.Equal(SameGarment.No, GarmentFingerprint.Compare(GarmentFingerprint.Exact(a), Of(11, 1)), "a anterior não sabe comparar só a forma");
    }

    public void FingerprintFollowsWhatTheEngineReads()
    {
        using var package = new FakePackage("aaa");
        string folder = package.Folder("aaa"), before = GarmentLibrary.Fingerprint(folder);
        File.WriteAllText(Path.Combine(folder, "color_0.jpg"), "cor");
        Check.Equal(before, GarmentLibrary.Fingerprint(folder), "textura de cor não muda a medida");
        File.WriteAllText(Path.Combine(folder, "alpha_0.png"), "alfa");
        Check.True(before != GarmentLibrary.Fingerprint(folder), "a transparência muda");
    }
}

public sealed class AnalysisTests
{
    private static GarmentAnalysis Sample() => new("CBBEBody", .02, .8, new()
    {
        ClassifierVersion = "c", EngineVersion = "m", Outcome = Outcome.Suggested, Doubts = ["uma dúvida"],
        Suggestions = [new(SakrCatalog.Named("topFull"), EvidenceLevel.Moderate, [new("cobre", (.9, .8)), new("sem medida")])],
    }, new(new("a", ["a", "b"], 900, 101.5), null));

    public void CacheSurvivesReopeningAndDamage()
    {
        using var package = new FakePackage();
        string file = Path.Combine(package.Root, "guardado", "analises.json");
        var cache = new AnalysisCache(file);
        Check.True(cache.Find("v1", "x") is null, "vazio");
        cache.Store("v1", "x", Sample());
        cache.Save();
        var again = new AnalysisCache(file).Find("v1", "x")!;
        Check.Equal("CBBEBody|0.8|topFull|2|(0.9, 0.8)|uma dúvida", string.Join('|', again.Body, again.Recess, again.Suggestions.Suggestions[0].Keyword.Name,
            again.Suggestions.Suggestions[0].For.Count, again.Suggestions.Suggestions[0].For[0].Measured, again.Suggestions.Doubts[0]), "ida e volta");
        Check.Equal("a|a,b|900|101.5|True", string.Join('|', again.Pieces!.Upper!.Main, string.Join(',', again.Pieces.Upper.All), again.Pieces.Upper.Area, again.Pieces.Upper.Top, again.Pieces.Lower is null), "as peças também");
        Check.True(new AnalysisCache(file).Find("v2", "x") is null, "outra versão não reaproveita");
        File.WriteAllText(file, "{ estragado");
        Check.True(new AnalysisCache(file).Find("v1", "x") is null, "arquivo estragado só analisa de novo");
    }

    /// Na T8, uma pasta bloqueada fez seis roupas boas aparecerem como defeituosas.
    public void BlockedCacheFolderDoesNotFailTheGarment()
    {
        using var package = new FakePackage("aaa");
        // Um arquivo no lugar da pasta: nem o administrador consegue gravar dentro dele.
        File.WriteAllText(package.Folder("bloqueado"), "");
        var cache = new AnalysisCache(Path.Combine(package.Folder("bloqueado"), "analises.json"));
        for (int i = 0; i < 60; i++) cache.Store("v1", i.ToString(), Sample());
        cache.Save();
        Check.True(cache.Problem is not null, "registra o motivo");
        Check.True(cache.Find("v1", "59") is not null, "o resultado continua valendo nesta sessão");
    }

    public void QueueAnalyzesTheGarmentOnScreenFirstAndSurvivesBrokenOnes()
    {
        using var package = new FakePackage("aaa", "bbb", "ccc", "ddd");
        File.WriteAllText(Path.Combine(package.Folder("bbb"), "shape_0.bin"), "curto");
        var library = GarmentLibrary.Open(package.Root);
        var cache = new AnalysisCache(Path.Combine(package.Root, "guardado", "analises.json"));
        var analyzer = new Analyzer(package.Root);
        List<AnalysisQueue.Finished> Run(GarmentEntry? first)
        {
            var done = new List<AnalysisQueue.Finished>();
            using var finished = new CountdownEvent(library.Garments.Count);
            using var queue = new AnalysisQueue(analyzer, library, cache, 1, 2);
            queue.Completed += item => { done.Add(item); finished.Signal(); };
            if (first is not null) queue.Prioritize(first);
            queue.Start();
            Check.True(finished.Wait(60000), "a fila termina");
            return done;
        }
        var results = Run(library.Garments[3]);
        Check.Equal("ddd,aaa,bbb,ccc", string.Join(',', results.Select(r => r.Garment.Code)), "ordem");
        Check.Equal("bbb", string.Join(',', results.Where(r => r.Failure is not null).Select(r => r.Garment.Code)), "só a estragada falha");
        Check.True(results.Where(r => r.Failure is null).All(r => r.Analysis!.Body == "CBBEBody"), "as outras têm resultado");
        Check.True(File.Exists(Path.Combine(package.Root, "guardado", "analises.json")), "guarda ao fechar");
    }
}

public sealed class ContradictionTests
{
    private static PieceZone Zone(string main, double area = 900, double top = 80, params string[] with) => new(main, [main, .. with], area, top);

    private static Contradictions.Marked Pants(string key, string[] choice, PieceZone? zone = null, bool approved = true) =>
        new(key, key, new(null, zone ?? Zone("calca")), [.. choice.Select(SakrCatalog.Named)], approved);

    private static string Found(params Contradictions.Marked[] garments) => string.Join(" / ", Contradictions.Find(garments).OrderBy(p => p.Key).SelectMany(p => p.Value.Select(c => $"{p.Key}: {c.Text}")));

    private static readonly string[] Loose = ["pantsLong"], Tight = ["pantsLong", "pantsTagTight"];

    public void TheOddOneOutIsPointedAt()
    {
        Check.Equal("c: Calça Tight: você marcou na mesma peça em a e b, e aqui não.", Found(Pants("a", Tight), Pants("b", Tight), Pants("c", Loose)), "esqueceu numa");
        Check.Equal("c: Calça Tight: você não marcou na mesma peça em a e b.", Found(Pants("a", Loose), Pants("b", Loose), Pants("c", Tight)), "marcou só numa");
        Check.Equal("b: Calça Tight: você marcou na mesma peça em a, e aqui não.", Found(Pants("a", Tight), Pants("b", Loose)), "no empate, avisa quem está sem");
        Check.Equal("", Found(Pants("a", Tight), Pants("b", Tight)), "iguais");
        Check.Equal("", Found(Pants("a", Tight), Pants("b", Loose, Zone("outra"))), "outra peça");
    }

    public void OnlyApprovedGarmentsServeAsReference()
    {
        Check.Equal("", Found(Pants("a", Tight, approved: false), Pants("b", Loose)), "ninguém confirmou a");
        Check.Equal("b: Calça Tight: você marcou na mesma peça em a, e aqui não.", Found(Pants("a", Tight), Pants("b", Loose, approved: false)), "a por conferir já recebe o aviso");
    }

    /// O cinto não muda a calça, mas outra camada pode mudar o tipo. A mesma malha abaixada ou cortada não é a mesma peça.
    public void TypesAreComparedOnlyBetweenTheSameSetOfPieces()
    {
        string[] mini = ["skirtMini"], small = ["skirtShort"];
        Check.Equal("a: Saia Short: foi assim que você deixou as mesmas peças em b e c. Aqui está Saia Mini.", Found(Pants("a", mini), Pants("b", small), Pants("c", small)), "tipo diferente");
        Check.Equal("a: Saia Mini: foi assim que você deixou as mesmas peças em b. Aqui está sem nada.", string.Join("", Found(Pants("a", []), Pants("b", mini)).Split(" / ")[0]), "faltou marcar");
        Check.Equal("", Found(Pants("a", mini), Pants("b", small, Zone("calca", 900, 80, "outra"))), "outra camada");
        Check.Equal("", Found(Pants("a", mini), Pants("b", small, Zone("calca", 900, 70))), "barra mais baixa");
        Check.Equal("b: Calça Tight: você marcou na mesma peça em a, e aqui não.", Found(Pants("a", Tight), Pants("b", Loose, Zone("calca", 880, 80.5, "cinto"))), "com cinto, o Tight continua valendo");
    }

    public void AcceptedOnesStayQuietUntilTheChoiceChanges()
    {
        using var package = new FakePackage();
        string file = Path.Combine(package.Root, "guardado", "contradicoes.json");
        Contradiction Of(params Contradictions.Marked[] garments) => Contradictions.Find(garments)["b"][0];
        var first = Of(Pants("a", Tight), Pants("b", Loose));
        new AcceptedContradictions(file).Accept([first]);
        var again = new AcceptedContradictions(file);
        Check.True(again.Has(first), "lembra depois de reabrir");
        Check.True(!again.Has(Of(Pants("a", Loose), Pants("c", Loose), Pants("b", Tight))), "marcação nova avisa de novo");
        File.WriteAllText(file, "{ estragado");
        Check.True(!new AcceptedContradictions(file).Has(first), "arquivo estragado só faz avisar de novo");
    }

    /// A mesma malha, esticada pelo BodySlide, continua sendo a mesma peça.
    public void PiecesAreKnownByTheMeshAndNotByTheShape()
    {
        using var package = new FakePackage();
        package.Tube("justa", 8.4, 60, 100);
        package.Tube("maior", 8.7, 60, 100);
        package.Tube("curta", 8.4, 60, 80);
        var library = GarmentLibrary.Open(package.Root);
        var skin = new Analyzer(package.Root).Skin;
        var pieces = library.Garments.ToDictionary(g => g.Code, g => GarmentPieces.Of(library.Load(g, skin).Asset.Model));
        Check.Equal(pieces["justa"].Lower!.Main, pieces["maior"].Lower!.Main, "mesma malha");
        Check.True(pieces["justa"].Lower!.SameShape(pieces["maior"].Lower!), "corpo um pouco maior");
        Check.True(pieces["curta"].Upper is null, "não chega ao busto");
    }
}

public sealed class ReviewBatchTests
{
    private static GarmentAnalysis Analysis(Outcome outcome, EvidenceLevel level = EvidenceLevel.Moderate, string keyword = "topFull", string? doubt = null, double inside = 0) => new("CBBE", inside, 1, new()
    {
        ClassifierVersion = "", EngineVersion = "", Outcome = outcome, Doubts = doubt is null ? [] : [doubt],
        Suggestions = outcome == Outcome.Suggested ? [new(SakrCatalog.Named("topFull"), EvidenceLevel.Moderate, []), .. keyword == "topFull" ? Array.Empty<Suggestion>() : [new(SakrCatalog.Named(keyword), level, [])]] : [],
    });

    public void OnlyUndisputedSuggestionsAreLikely()
    {
        Check.Equal(Trust.Likely, ReviewBatch.Of(Analysis(Outcome.Suggested)), "sem palpite nem dúvida");
        Check.Equal(Trust.Likely, ReviewBatch.Of(Analysis(Outcome.Suggested, keyword: "pantsLong")), "duas partes");
        Check.Equal(Trust.Doubtful, ReviewBatch.Of(Analysis(Outcome.Suggested, EvidenceLevel.Weak, "pantsLong")), "um palpite basta");
        Check.Equal(Trust.Doubtful, ReviewBatch.Of(Analysis(Outcome.Suggested, keyword: "braBikini")), "keyword que erra muito em mods novos");
        Check.Equal(Trust.Doubtful, ReviewBatch.Of(Analysis(Outcome.Suggested, keyword: "topTagTight", doubt: "x")), "dúvida");
        Check.Equal(Trust.Doubtful, ReviewBatch.Of(Analysis(Outcome.Suggested, inside: .2)), "corpo diferente");
        Check.Equal(Trust.Nothing, ReviewBatch.Of(Analysis(Outcome.NotApplicable)), "nada para marcar");
        Check.Equal(Trust.Doubtful, ReviewBatch.Of(Analysis(Outcome.NotApplicable, doubt: "x")), "nada, com dúvida");
        Check.Equal(Trust.Unknown, ReviewBatch.Of(Analysis(Outcome.Undetermined, doubt: "x")), "sem resposta");
    }

    public void PagesGroupEqualSuggestionsAndPackTheRareOnes()
    {
        string[] items = [.. Enumerable.Range(0, 23).Select(i => $"B{i}"), .. Enumerable.Range(0, 5).Select(i => $"A{i}"), "D1", "C1", "C2"];
        var pages = ReviewBatch.Pages(items, item => item[..1]);
        Check.Equal("B:10 B:10 B:3 A:5 ?:3", string.Join(' ', pages.Select(page => $"{page.Suggestion ?? "?"}:{page.Items.Count}")), "as maiores primeiro, as raras juntas no fim");
        Check.Equal("C1 C2 D1", string.Join(' ', pages[^1].Items), "parecidas lado a lado");
        Check.Equal("B0 B1", string.Join(' ', pages[0].Items.Take(2)), "ordem da lista mantida");
        Check.Equal(items.Length, pages.SelectMany(page => page.Items).Distinct().Count(), "ninguém some nem repete");
        Check.Equal(0, ReviewBatch.Pages(Array.Empty<string>(), item => item).Count, "nada para conferir");
    }
}

public sealed class QuietSchedulerTests
{
    public void SplitsWorkAmongItsOwnLowPriorityThreads()
    {
        using var scheduler = new QuietScheduler(3);
        var places = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        long total = 0;
        int caller = Environment.CurrentManagedThreadId;
        int answer = scheduler.Run(() =>
        {
            Check.Equal(caller, Environment.CurrentManagedThreadId, "fica na thread de quem chamou");
            Parallel.For(0, 200, new ParallelOptions { TaskScheduler = TaskScheduler.Current }, i => { places[Thread.CurrentThread.IsThreadPoolThread ? "grupo comum" : "próprias"] = true; Interlocked.Add(ref total, i); Thread.SpinWait(20000); });
            return 7;
        });
        Check.Equal("7|19900|próprias", $"{answer}|{total}|{string.Join(',', places.Keys)}", "resultado e threads");
        Check.Throws<InvalidDataException>(() => scheduler.Run<int>(() => throw new InvalidDataException()), "o erro chega a quem chamou");
        using var alone = new QuietScheduler(0);
        Check.Equal(3, alone.Run(() => { int n = 0; Parallel.For(0, 3, new ParallelOptions { TaskScheduler = TaskScheduler.Current }, _ => Interlocked.Increment(ref n)); return n; }), "sem threads a mais");
    }
}

public sealed class SceneTests
{
    private static Vector3 Project(OrbitCamera camera, Vector3 point, int width = 800, int height = 600)
    {
        var f = camera.Frame(width, height);
        var q = point - f.Center;
        return new(Vector3.Dot(q, f.Right) * f.Scale.X + f.Shift.X, Vector3.Dot(q, f.Up) * f.Scale.Y + f.Shift.Y, Vector3.Dot(q, f.Forward));
    }

    private static OrbitCamera Fitted()
    {
        var camera = new OrbitCamera();
        camera.Fit(new(-20, -10, 0), new(20, 10, 120), true);
        return camera;
    }

    public void ViewsShowTheSideTheyName()
    {
        var camera = Fitted();
        Check.True(Project(camera, new(0, 5, 60)).Z < Project(camera, new(0, -5, 60)).Z, "de frente, +Y fica mais perto");
        Check.True(Project(camera, new(0, 0, 100)).Y > Project(camera, new(0, 0, 20)).Y, "cabeça em cima");
        camera.Look(180, 0);
        Check.True(Project(camera, new(0, -5, 60)).Z < Project(camera, new(0, 5, 60)).Z, "de costas, -Y fica mais perto");
        camera.Look(0, 55);
        Check.True(Project(camera, new(0, 0, 0)).Z < Project(camera, new(0, 0, 100)).Z, "de baixo, os pés ficam mais perto");
        foreach (var corner in new Vector3[] { new(-20, -10, 0), new(20, 10, 120) })
            Check.True(Math.Abs(Project(Fitted(), corner).Y) < 1, "a roupa inteira cabe na tela");
    }

    public void ZoomKeepsThePointUnderTheCursor()
    {
        var camera = Fitted();
        camera.Pan(30, -12);
        // Cursor a 100 px à direita e 80 px acima do centro de uma tela de 800 por 600.
        Vector3 Under() { var f = camera.Frame(800, 600); return f.Center + f.Right * ((.25f - f.Shift.X) / f.Scale.X) + f.Up * ((80f / 300 - f.Shift.Y) / f.Scale.Y); }
        var before = Under();
        camera.ZoomAt(3, 100, -80);
        Check.True((Under() - before).Length() < .001, "o ponto não anda");
        camera.ZoomAt(1000, 0, 0);
        Check.Near(14, camera.Zoom, 0, "limite");
    }

    public void ImageLevelsEndInOnePixelAndKeepTheAverage()
    {
        var levels = new PixelImage(4, 2, 1, [0, 100, 200, 200, 0, 100, 200, 200]).Levels();
        Check.Equal("4x2,2x1,1x1", string.Join(',', levels.Select(level => $"{level.Width}x{level.Height}")), "tamanhos");
        Check.Equal("50,200", string.Join(',', levels[1].Data), "média de cada quadra");
        Check.Equal(125, levels[2].Data[0], "média geral");
        Check.Equal(9, new PixelImage(300, 7, 4, new byte[8400]).Levels().Count, "tamanho que não é potência de dois");
    }

    public void SceneKeepsTheBodyOnlyWhenTheGarmentDoesNotBringIt()
    {
        using var package = new FakePackage("aaa", "bbb");
        File.WriteAllText(package.Folder("slot33.json"), "[\"bbb\"]");
        var library = GarmentLibrary.Open(package.Root);
        var analyzer = new Analyzer(package.Root);
        GarmentScene Scene(int i) { var asset = library.Load(library.Garments[i], analyzer.Skin).Asset; return GarmentScene.Build(library.Garments[i], asset, analyzer.Analyze(asset), analyzer); }
        var (plain, replacing) = (Scene(0), Scene(1));
        Check.Equal("2,1", $"{plain.Visible(true).Count()},{plain.Visible(false).Count()}", "com e sem corpo");
        Check.Equal(1, replacing.Visible(true).Count(), "slot 33 não mostra o corpo de referência");
        Check.True(plain.FullBounds.Maximum.Z > 119 && plain.GarmentBounds.Maximum.Z < 101, "limites da roupa e do conjunto");
        Check.True(plain.SkinRecess is >= .6f and <= 3, "recuo da pele");
    }
}

public sealed class KeywordTextTests
{
    public void EveryKeywordHasANameAndAMeaning()
    {
        foreach (var keyword in SakrCatalog.All)
            Check.True(KeywordText.Name(keyword).Length > 0 && KeywordText.Meaning(keyword).EndsWith('.') && KeywordText.Group(keyword.Group).Length > 0 && KeywordText.Order(keyword.Group) >= 0, keyword.Name);
    }

    public void TightPantsAreAlwaysAGuess()
    {
        Check.True(KeywordText.IsGuess(new(SakrCatalog.Named("pantsTagTight"), EvidenceLevel.Moderate, [])), "calça justa");
        Check.True(!KeywordText.IsGuess(new(SakrCatalog.Named("pantsLong"), EvidenceLevel.Moderate, [])), "calça longa");
    }
}
