using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anatomy.Bodies;
using Anatomy.Engine;
using Sakr.Classification;
using Sakr.Project;

// Uso: Sakr.Evaluation <pacote> <SKIMPY> [--detalhe]
// Compara o classificador com os rótulos aprovados. Nunca altera os rótulos e nunca lê a partição de teste por conta própria:
// avalia exatamente as peças que estiverem no pacote.
if (args.Length < 2) { Console.Error.WriteLine("Uso: Sakr.Evaluation <pacote> <SKIMPY> [--detalhe]"); return 2; }
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string package = args[0], phase = Path.Combine(args[1], "Phase3");
bool detail = args.Contains("--detalhe");
JsonElement Json(string file) => JsonDocument.Parse(File.ReadAllText(Path.Combine(phase, file)).TrimStart('﻿')).RootElement;
var labels = Json("SAKR_Phase3_revisao_Jack_aprovada.json").GetProperty("items").EnumerateArray()
    .ToDictionary(item => item.GetProperty("key").GetString()!, item => item.GetProperty("keywords").EnumerateArray().Select(k => SakrCatalog.FromId(k.GetString()!).Name).ToHashSet());
var dataset = Json("dataset.json").EnumerateArray().ToDictionary(item => item.GetProperty("key").GetString()!);
var old = Json("calibration/predictions.json").EnumerateArray().ToDictionary(item => item.GetProperty("plugin").GetString() + item.GetProperty("local").GetString());
var heels = Json("features.json").EnumerateArray().Where(item => item.GetProperty("height").ValueKind == JsonValueKind.String)
    .ToDictionary(item => item.GetProperty("plugin").GetString() + item.GetProperty("local").GetString(),
        item => Regex.Match(item.GetProperty("height").GetString()!, @"Height\s*=\s*([\d.]+)") is { Success: true } m ? double.Parse(m.Groups[1].Value) : (double?)null);

var bodies = GeometryPackage.Bodies(package);
var prepared = bodies.Select(body => new PreparedBody(body)).ToArray();
var fitter = new BodyFitter(bodies);
var skin = new SkinDetector(bodies[0].Mesh);
var rows = new List<Row>();
foreach (string folder in Directory.GetDirectories(package).Where(d => File.Exists(Path.Combine(d, "meta.json"))).Order(StringComparer.Ordinal))
{
    string key = Path.GetFileName(folder);
    var item = dataset[key];
    string id = item.GetProperty("plugin").GetString()! + item.GetProperty("local").GetString();
    var garment = GeometryPackage.Garment(folder, skin);
    var report = AnatomyAnalyzer.Analyze(prepared[fitter.Best(garment).Index], garment).Report;
    var set = GarmentClassifier.Classify(report, new() { Name = item.GetProperty("ed").GetString(), HeelHeight = heels.GetValueOrDefault(id) });
    var blind = GarmentClassifier.Classify(report);
    var previous = old[id].GetProperty("methods").GetProperty("hybrid").EnumerateArray().Select(k => SakrCatalog.FromId(k.GetString()!).Name).ToHashSet();
    rows.Add(new(key, item.GetProperty("family").GetString()!, labels[key], Names(set), Names(blind), previous, set));
}

Console.WriteLine($"{rows.Count} peças, {rows.Select(r => r.Family).Distinct().Count()} famílias\n");
Print("3.1 (anterior)", r => r.Old);
Print(GarmentClassifier.Version, r => r.New);
Print(GarmentClassifier.Version + " sem nome nem altura de salto", r => r.Blind);
foreach (var level in new[] { EvidenceLevel.Moderate, EvidenceLevel.Weak })
{
    var all = rows.SelectMany(r => r.Set.Suggestions.Where(s => s.Level == level).Select(s => r.Gold.Contains(s.Keyword.Name))).ToArray();
    Console.WriteLine($"nível {level}: {all.Count(hit => hit)} certas de {all.Length}");
}
Console.WriteLine("\nkeyword                 rótulos |  3.1 TP FP FN |  novo TP FP FN");
foreach (var keyword in SakrCatalog.All)
{
    var (a, b) = (Count(r => r.Old, keyword.Name), Count(r => r.New, keyword.Name));
    if (a.TP + a.FP + a.FN + b.FP == 0) continue;
    Console.WriteLine($"{keyword.Name,-24}{a.TP + a.FN,7} |    {a.TP,4} {a.FP,2} {a.FN,2} |    {b.TP,4} {b.FP,2} {b.FN,2}");
}
if (detail)
{
    Console.WriteLine();
    foreach (var row in rows.Where(r => !r.Gold.SetEquals(r.New)))
        Console.WriteLine($"{row.Key,-26} a mais: {string.Join(", ", row.New.Except(row.Gold).DefaultIfEmpty("-"))} | faltou: {string.Join(", ", row.Gold.Except(row.New).DefaultIfEmpty("-"))}");
}
return 0;

static HashSet<string> Names(SuggestionSet set) => [.. set.Suggestions.Select(s => s.Keyword.Name)];

(int TP, int FP, int FN) Count(Func<Row, HashSet<string>> pick, string? only = null)
{
    int tp = 0, fp = 0, fn = 0;
    foreach (var row in rows)
    {
        var predicted = pick(row).Where(k => only is null || k == only).ToArray();
        int hit = predicted.Count(row.Gold.Contains);
        tp += hit; fp += predicted.Length - hit; fn += row.Gold.Count(k => only is null || k == only) - hit;
    }
    return (tp, fp, fn);
}

void Print(string title, Func<Row, HashSet<string>> pick)
{
    var (tp, fp, fn) = Count(pick);
    int exact = rows.Count(r => r.Gold.SetEquals(pick(r)));
    int Bases(Func<Row, HashSet<string>> side) => rows.Count(r => side(r).Where(IsBase).ToHashSet().SetEquals(r.Gold.Where(IsBase)));
    double error = rows.Average(r =>
    {
        SakrScore a = SakrRating.Of(r.Gold), b = SakrRating.Of(pick(r));
        return (Math.Abs(a.Upper - b.Upper) + Math.Abs(a.Lower - b.Lower)) / 2.0;
    });
    Console.WriteLine($"{title}\n  precisão {Ratio(tp, tp + fp)}  recall {Ratio(tp, tp + fn)}  F1 {Ratio(2 * tp, 2 * tp + fp + fn)}  | bases certas {Bases(pick)}/{rows.Count}  conjunto exato {exact}/{rows.Count}  erro médio de nota {error:0.0}");
}

static bool IsBase(string name) => SakrCatalog.Named(name).IsBase;
static string Ratio(double a, double b) => b == 0 ? "—" : $"{100 * a / b:0.0}%";

sealed record Row(string Key, string Family, HashSet<string> Gold, HashSet<string> New, HashSet<string> Blind, HashSet<string> Old, SuggestionSet Set);
