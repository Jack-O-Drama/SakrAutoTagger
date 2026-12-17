using System.Globalization;
using System.Text.Json;
using Anatomy.Bodies;
using Anatomy.Engine;
using Sakr.Classification;
using Sakr.Project;

// Uso: Sakr.DevSet <pacote T6-R2> <rótulos> <chaves.csv> [--detalhe]
//      Sakr.DevSet <pacote T6-R2> <rótulos da reserva> <chaves.csv> --reserva <arquivo de resultado>
// A reserva é medida uma vez por versão congelada. O resultado vai inteiro para o arquivo, que não pode existir antes, e
// a tela mostra só os totais, para as peças não virarem ajuste de regra.
if (args.Length < 3) { Console.Error.WriteLine("Uso: Sakr.DevSet <pacote> <rótulos> <chaves.csv> [--detalhe | --reserva <resultado.json>]"); return 2; }
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string package = args[0];
using var labels = JsonDocument.Parse(File.ReadAllBytes(args[1]));
string? division = labels.RootElement.TryGetProperty("divisao", out var value) ? value.GetString() : null;
int flag = Array.IndexOf(args, "--reserva");
string? result = flag > 0 && flag + 1 < args.Length ? args[flag + 1] : null;
if (division != (flag > 0 ? "reserva" : "desenvolvimento")) { Console.Error.WriteLine($"O arquivo é de '{division}'. A reserva só é medida com --reserva."); return 1; }
if (flag > 0 && (result is null || File.Exists(result))) { Console.Error.WriteLine("A reserva exige um arquivo de resultado novo. Esta versão já foi medida?"); return 1; }
var authors = File.ReadAllLines(args[2]).Select(line => line.Trim('\uFEFF').Split(';').Select(cell => cell.Trim('"')).ToArray())
    .Where(cells => cells.Length >= 8).ToDictionary(cells => cells[0], cells => cells[7]);

var bodies = GeometryPackage.Bodies(package);
var prepared = bodies.Select(body => new PreparedBody(body)).ToArray();
var fitter = new BodyFitter(bodies);
var skin = new SkinDetector(bodies[0].Mesh);
var items = labels.RootElement.GetProperty("respostas").EnumerateObject().ToArray();
var rows = items.AsParallel().AsOrdered().Select(item =>
{
    string folder = Path.Combine(package, item.Name);
    using var meta = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "meta.json")));
    double? heel = meta.RootElement.GetProperty("heelHeight") is { ValueKind: JsonValueKind.Number } h ? h.GetDouble() : null;
    var garment = GeometryPackage.Garment(folder, skin);
    var report = AnatomyAnalyzer.Analyze(prepared[fitter.Best(garment).Index], garment).Report;
    HashSet<string> Read(string field) => [.. item.Value.GetProperty(field).EnumerateArray().Select(k => k.GetString()!)];
    return new Row(item.Name, item.Value.GetProperty("posicao").GetInt32(), Read("v1"), Read("sim"),
        [.. GarmentClassifier.Classify(report, new() { HeelHeight = heel }).Suggestions.Select(s => s.Keyword.Name)], authors[item.Name]);
}).ToArray();

Console.WriteLine($"{GarmentClassifier.Version}, {AnatomyAnalyzer.Version}, {rows.Length} peças de {division}, sem usar nomes");
Print("contra v1, só Jack      ", r => r.V1, rows);
Print("com a revisão de Jack   ", r => r.V2, rows);
foreach (var group in rows.GroupBy(r => r.Author).OrderByDescending(g => g.Count())) Print($"  {group.Key,-22}", r => r.V2, [.. group]);
Console.WriteLine("\nkeyword                 rótulos   TP  FP  FN   ");
foreach (var keyword in SakrCatalog.All)
{
    var (tp, fp, fn) = Count(r => r.V2, keyword.Name);
    if (tp + fp + fn > 0) Console.WriteLine($"{keyword.Name,-24}{tp + fn,7} {tp,4} {fp,3} {fn,3}");
}
if (result is not null)
    File.WriteAllText(result, JsonSerializer.Serialize(new { classificador = GarmentClassifier.Version, motor = AnatomyAnalyzer.Version, divisao = division,
        pecas = rows.Select(r => new { codigo = r.Key, r.Position, autor = r.Author, rotulos = r.V2.Order(), sugeridas = r.Got.Order() }) }, new JsonSerializerOptions { WriteIndented = true }));
else if (args.Contains("--detalhe"))
    foreach (var r in rows.Where(r => !r.V2.SetEquals(r.Got)).OrderBy(r => r.Position))
        Console.WriteLine($"{r.Position,4} {r.Key} a mais: {string.Join(", ", r.Got.Except(r.V2).DefaultIfEmpty("-"))} | faltou: {string.Join(", ", r.V2.Except(r.Got).DefaultIfEmpty("-"))}");
return 0;

(int TP, int FP, int FN) Count(Func<Row, HashSet<string>> gold, string? only = null, Row[]? among = null)
{
    int tp = 0, fp = 0, fn = 0;
    foreach (var row in among ?? rows)
    {
        var want = gold(row).Where(k => only is null || k == only).ToHashSet();
        var got = row.Got.Where(k => only is null || k == only).ToHashSet();
        tp += got.Count(want.Contains); fp += got.Count(k => !want.Contains(k)); fn += want.Count(k => !got.Contains(k));
    }
    return (tp, fp, fn);
}

void Print(string title, Func<Row, HashSet<string>> gold, Row[] rows)
{
    var (tp, fp, fn) = Count(gold, null, rows);
    static bool IsBase(string name) => SakrCatalog.Named(name).IsBase;
    int bases = rows.Count(r => r.Got.Where(IsBase).ToHashSet().SetEquals(gold(r).Where(IsBase)));
    double error = rows.Average(r =>
    {
        SakrScore a = SakrRating.Of(gold(r)), b = SakrRating.Of(r.Got);
        return (Math.Abs(a.Upper - b.Upper) + Math.Abs(a.Lower - b.Lower)) / 2.0;
    });
    Console.WriteLine($"{title} precisão {100.0 * tp / (tp + fp):0.0}%  recall {100.0 * tp / (tp + fn):0.0}%  F1 {200.0 * tp / (2 * tp + fp + fn):0.0}%  bases certas {bases}/{rows.Length}  exatas {rows.Count(r => gold(r).SetEquals(r.Got))}/{rows.Length}  erro de nota {error:0.0}");
}

sealed record Row(string Key, int Position, HashSet<string> V1, HashSet<string> V2, HashSet<string> Got, string Author);
