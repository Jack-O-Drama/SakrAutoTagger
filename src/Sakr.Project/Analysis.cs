using System.Collections.Concurrent;
using System.Text.Json;
using Anatomy.Bodies;
using Anatomy.Contracts;
using Anatomy.Engine;
using Anatomy.Geometry;
using Sakr.Classification;

namespace Sakr.Project;

/// <param name="Body">Corpo em que a roupa aparece na tela: o que veste melhor.</param>
/// <param name="Inside">Parte do tecido que fica dentro do corpo em que ela foi medida, de 0 a 1.</param>
/// <param name="Recess">Quanto a tela afasta a pele para ela não furar o tecido, em unidades do jogo.</param>
/// <param name="Pieces">As peças que a formam, para achar a mesma peça em outra roupa.</param>
public sealed record GarmentAnalysis(string Body, double Inside, double Recess, SuggestionSet Suggestions, GarmentPieces? Pieces = null);

/// <summary>Os corpos do pacote, prontos para medir. Criar demora; depois pode ser usado por várias threads.</summary>
public sealed class Analyzer
{
    public IReadOnlyList<BodyModel> Bodies { get; }
    public IReadOnlyList<PartDisplay> BodyDisplay { get; }
    /// <summary>Entra na chave dos resultados guardados: com outro corpo ou outra versão, o resultado não vale.</summary>
    public string Version { get; }

    private readonly PreparedBody[] _prepared;
    private readonly Bvh[] _trees;
    private readonly BodyFitter _fitter;
    public SkinDetector Skin { get; }

    public Analyzer(string root)
    {
        Bodies = GeometryPackage.Bodies(root);
        BodyDisplay = [.. Bodies.Select(body => GeometryPackage.Asset(Path.Combine(root, "corpos", body.Id)).Display[0])];
        _prepared = [.. Bodies.Select(body => new PreparedBody(body))];
        _trees = [.. Bodies.Select(body => new Bvh([body.Mesh]))];
        _fitter = new(Bodies);
        Skin = new(Bodies[0].Mesh);
        Version = string.Join('|', [AnatomyAnalyzer.Version, GarmentClassifier.Version, "tela-2", "pecas-1",
            .. Bodies.Select(body => GarmentLibrary.Fingerprint(Path.Combine(root, "corpos", body.Id))[..16])]);
    }

    /// <summary>Não usa o nome da roupa: é assim que o classificador foi avaliado.</summary>
    public GarmentAnalysis Analyze(GarmentAsset asset)
    {
        var fit = _fitter.Best(asset.Model);
        var report = AnatomyAnalyzer.Analyze(_prepared[fit.Index], asset.Model).Report;
        int shown = _fitter.Closest(asset.Model);
        return new(Bodies[shown].Id, fit.Inside, Recess(asset, _trees[shown]), GarmentClassifier.Classify(report, new() { HeelHeight = asset.HeelHeight }), GarmentPieces.Of(asset.Model));
    }

    /// Cobre 98% do tecido que afunda no corpo, entre 0,6 e 3 unidades.
    private static double Recess(GarmentAsset asset, Bvh body)
    {
        var fabric = asset.Model.Parts.Zip(asset.Display).Where(pair => !pair.Second.IsSkin).Select(pair => pair.First.Mesh).ToArray();
        int step = Math.Max(1, fabric.Sum(mesh => mesh.VertexCount) / 4000);
        var depths = new List<double>();
        foreach (var mesh in fabric)
            for (int i = 0; i < mesh.VertexCount; i += step)
            {
                var point = mesh.Vertex(i);
                if (body.Nearest(point, 3) is not { } hit) continue;
                double depth = -Vec3.Dot(point - hit.Point, body.NormalOf(hit.Triangle));
                if (depth > .05) depths.Add(depth);
            }
        depths.Sort();
        return Math.Clamp((depths.Count == 0 ? 0 : depths[(int)(depths.Count * .98)]) + .25, .6, 3);
    }
}

/// <summary>Resultados guardados entre uma abertura e outra. Um arquivo ilegível só faz analisar de novo.</summary>
public sealed class AnalysisCache(string file)
{
    private sealed record Entry(string Body, double Inside, double Recess, string Classifier, string Engine, Outcome Outcome, Item[] Suggestions, string[] Doubts, GarmentPieces? Pieces = null);
    private sealed record Item(string Keyword, EvidenceLevel Level, Line[] For);
    private sealed record Line(string Text, double? Value, double? Limit);

    private readonly ConcurrentDictionary<string, Entry> _entries = Read(file);
    private readonly Lock _writing = new();
    private int _unsaved;

    /// <summary>Por que a última gravação falhou. Sem gravar, o programa funciona igual e só analisa de novo na próxima abertura.</summary>
    public string? Problem { get; private set; }

    private static string Key(string version, string fingerprint) => $"{version}|{GarmentFingerprint.Exact(fingerprint)}";

    public GarmentAnalysis? Find(string version, string fingerprint)
    {
        if (!_entries.TryGetValue(Key(version, fingerprint), out var e)) return null;
        return new(e.Body, e.Inside, e.Recess, new()
        {
            ClassifierVersion = e.Classifier, EngineVersion = e.Engine, Outcome = e.Outcome, Doubts = e.Doubts,
            Suggestions = [.. e.Suggestions.Select(s => new Suggestion(SakrCatalog.Named(s.Keyword), s.Level,
                [.. s.For.Select(line => new Evidence(line.Text, line is { Value: { } value, Limit: { } limit } ? (value, limit) : null))]))],
        }, e.Pieces);
    }

    public void Store(string version, string fingerprint, GarmentAnalysis analysis)
    {
        var set = analysis.Suggestions;
        _entries[Key(version, fingerprint)] = new(analysis.Body, analysis.Inside, analysis.Recess, set.ClassifierVersion, set.EngineVersion, set.Outcome,
            [.. set.Suggestions.Select(s => new Item(s.Keyword.Name, s.Level, [.. s.For.Select(e => new Line(e.Text, e.Measured?.Value, e.Measured?.Limit))]))], [.. set.Doubts], analysis.Pieces);
        if (Interlocked.Increment(ref _unsaved) >= 25) Save();
    }

    /// <summary>Não lança erro de disco: uma pasta bloqueada não pode derrubar a análise de uma roupa.</summary>
    public void Save()
    {
        lock (_writing)
        {
            if (Interlocked.Exchange(ref _unsaved, 0) is var pending && pending == 0) return;
            try
            {
                SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(_entries.ToDictionary()));
                Problem = null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Problem = e.Message;
                // Conta de novo do zero para tentar mais adiante, mas lembra que falta gravar.
                Interlocked.CompareExchange(ref _unsaved, 1, 0);
            }
        }
    }

    private static ConcurrentDictionary<string, Entry> Read(string file)
    {
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllBytes(file)) is { } saved)
                return new(saved.Where(pair => pair.Value is { Suggestions: not null, Doubts: not null }));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return new();
    }
}

/// <summary>
/// Analisa a biblioteca em segundo plano, com a roupa que está na tela sempre na frente da fila.
/// Os avisos chegam nas threads de trabalho: quem mostra na tela precisa trocar de thread.
/// </summary>
public sealed class AnalysisQueue : IDisposable
{
    /// <param name="Failure">Motivo, quando a roupa não pôde ser analisada.</param>
    /// <param name="Fingerprint">Vazio quando a roupa não pôde ser lida.</param>
    public sealed record Finished(GarmentEntry Garment, GarmentAnalysis? Analysis, string? Failure, string Fingerprint);

    public event Action<Finished>? Completed;

    private readonly Analyzer _analyzer;
    private readonly IGarmentSource _source;
    private readonly AnalysisCache _cache;
    private readonly QuietScheduler _scheduler;
    private readonly LinkedList<GarmentEntry> _waiting;
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread[] _workers;

    /// <param name="workers">Roupas ao mesmo tempo.</param>
    /// <param name="helpers">Threads a mais para dividir a medição de cada roupa. Somadas às roupas, é quanto do processador a análise ocupa.</param>
    public AnalysisQueue(Analyzer analyzer, IGarmentSource source, AnalysisCache cache, int workers, int helpers = 0)
    {
        (_analyzer, _source, _cache, _waiting, _scheduler) = (analyzer, source, cache, new(source.Garments), new(helpers));
        _workers = [.. Enumerable.Range(0, Math.Max(1, workers)).Select(i =>
            new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = $"Análise {i + 1}" })];
    }

    public void Start() { foreach (var worker in _workers) worker.Start(); }

    /// <summary>Passa a roupa para a frente, se ela ainda estiver esperando.</summary>
    public void Prioritize(GarmentEntry garment)
    {
        lock (_gate) if (_waiting.Remove(garment)) _waiting.AddFirst(garment);
    }

    private void Work()
    {
        while (!_stop.IsCancellationRequested)
        {
            GarmentEntry garment;
            lock (_gate)
            {
                if (_waiting.First is not { } first) return;
                garment = first.Value;
                _waiting.RemoveFirst();
            }
            Finished finished;
            string fingerprint = "";
            try
            {
                fingerprint = _source.Recall(garment) ?? "";
                var analysis = fingerprint.Length > 0 ? _cache.Find(_analyzer.Version, fingerprint) : null;
                if (analysis is null)
                {
                    var loaded = _source.Load(garment, _analyzer.Skin);
                    fingerprint = loaded.Fingerprint;
                    // Outra cor da mesma roupa já pode ter sido medida.
                    analysis = _cache.Find(_analyzer.Version, fingerprint);
                    if (analysis is null)
                    {
                        analysis = _scheduler.Run(() => _analyzer.Analyze(loaded.Asset));
                        _cache.Store(_analyzer.Version, fingerprint, analysis);
                    }
                }
                finished = new(garment, analysis, null, fingerprint);
            }
            // Uma roupa com defeito não pode parar as outras.
            catch (Exception e) { finished = new(garment, null, e.Message, fingerprint); }
            if (!_stop.IsCancellationRequested) Completed?.Invoke(finished);
        }
    }

    /// <summary>Espera as roupas em andamento e guarda o que já terminou.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        foreach (var worker in _workers) if (worker.IsAlive) worker.Join();
        _scheduler.Dispose();
        _cache.Save();
    }
}
