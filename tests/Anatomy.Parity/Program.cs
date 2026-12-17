using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Anatomy.Contracts;
using Anatomy.Engine;
using Anatomy.Geometry;
using Sakr.Project;

// Uso: Anatomy.Parity <pacote> [medidas.json]
// Compara o porte com as medidas ponto a ponto da Phase3 e, se pedido, grava as medidas do motor novo.
if (args.Length is < 1 or > 2) { Console.Error.WriteLine("Uso: Anatomy.Parity <pacote> [medidas.json]"); return 2; }
string root = args[0], references = Path.Combine(root, "referencia");
var body = GeometryPackage.Body(Path.Combine(root, "corpos", "CBBEBody"));
var values = MemoryMarshal.Cast<byte, double>(File.ReadAllBytes(Path.Combine(references, "amostras.bin"))).ToArray();
var names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(references, "regioes.json")))!;
var samples = names.Select((name, i) => new SurfaceSample(new(values[6 * i], values[6 * i + 1], values[6 * i + 2]),
    new(values[6 * i + 3], values[6 * i + 4], values[6 * i + 5]), BodyRegions.ParsePhase3(name), 1)).ToArray();

bool ok = true;
void Check(string what, bool passed, string detail) { ok &= passed; Console.WriteLine($"{(passed ? "ok   " : "FALHA")} {what}: {detail}"); }

var own = SurfaceSampler.ByTotalArea(body, samples.Length);
int moved = Enumerable.Range(0, own.Length).Count(i => (own[i].Position - samples[i].Position).Length > 1e-4 || own[i].Region != samples[i].Region);
// A malha do pacote tem precisão simples e a da Phase3, dupla. Pontos na divisa entre dois triângulos podem trocar de lado.
Check("amostragem", moved <= own.Length / 1000, $"{own.Length} pontos, {moved} em outro triângulo (limite 0,1%)");

var folders = Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "meta.json"))).Order(StringComparer.Ordinal).ToArray();
long points = 0, coverage = 0, clip = 0, uncertain = 0, oblique = 0, clean = 0, distance = 0, opacityKnown = 0, opacityFar = 0;
double worstDistance = 0, worstRegion = 0, worstOpacity = 0;
foreach (var folder in folders)
{
    var mine = Phase3Probe.Measure(GeometryPackage.Garment(folder), samples);
    using var reference = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(references, Path.GetFileName(folder) + ".json")));
    var regions = new Dictionary<BodyRegion, (int N, int A, int B)>();
    double opacityA = 0, opacityB = 0;
    int i = 0;
    foreach (var row in reference.RootElement.EnumerateArray())
    {
        // [coberto, opacidade, distância, clipping, incerto, oblíquo, limpo]
        var point = mine[i];
        bool covered = row[0].GetInt32() == 1;
        double? opacity = row[1].ValueKind == JsonValueKind.Null ? null : row[1].GetDouble();
        double? near = row[2].ValueKind == JsonValueKind.Null ? null : row[2].GetDouble();
        points++;
        if (covered != point.Covered) coverage++;
        if (near.HasValue != point.Distance.HasValue) distance++;
        else if (near is { } d) { double error = Math.Abs(d - point.Distance!.Value); worstDistance = Math.Max(worstDistance, error); if (error > .01) distance++; }
        if ((row[3].GetInt32() == 1) != point.Clip) clip++;
        if ((row[4].GetInt32() == 1) != point.Uncertain) uncertain++;
        if (row[5].GetDouble() != point.Oblique) oblique++;
        if ((row[6].GetInt32() == 1) != point.Clean) clean++;
        if (opacity is { } o && point.Opacity is { } q) { opacityKnown++; opacityA += o; opacityB += q; if (Math.Abs(o - q) > .1) opacityFar++; }
        var r = regions.GetValueOrDefault(samples[i].Region);
        regions[samples[i].Region] = (r.N + 1, r.A + (covered ? 1 : 0), r.B + (point.Covered ? 1 : 0));
        i++;
    }
    worstRegion = Math.Max(worstRegion, regions.Values.Max(r => Math.Abs(r.A - r.B) / (double)r.N));
    worstOpacity = Math.Max(worstOpacity, Math.Abs(opacityA - opacityB) / samples.Length);
}
string Share(long n) => $"{n} de {points:N0}";
Check("cobertura por região", worstRegion <= .005, $"pior diferença {100 * worstRegion:0.000} ponto percentual (limite 0,5). Pontos diferentes: {Share(coverage)}");
Check("distância", distance <= points / 100000, $"fora de 0,01 unidade: {Share(distance)}. Pior {worstDistance:0.000000}");
Check("clipping", clip <= points / 10000, Share(clip));
Check("raios oblíquos", oblique <= points / 10000, Share(oblique));
Check("sem acessórios", clean <= points / 10000, Share(clean));
Console.WriteLine($"info  incerteza: {Share(uncertain)} pontos diferentes");
Console.WriteLine($"info  opacidade (textura reduzida, sem critério): diferença acima de 0,1 em {opacityFar} de {opacityKnown:N0}. Pior média por peça {worstOpacity:0.0000}");

if (args.Length == 2)
{
    var clock = Stopwatch.StartNew();
    var prepared = new PreparedBody(body);
    Console.WriteLine($"\ncorpo preparado em {clock.ElapsedMilliseconds} ms, {prepared.Samples.Count} amostras");
    var garments = folders.Select(folder => GeometryPackage.Garment(folder)).ToArray();
    clock.Restart();
    var reports = garments.Select(garment => AnatomyAnalyzer.Analyze(prepared, garment).Report).ToArray();
    Console.WriteLine($"{garments.Length} peças em {clock.Elapsed.TotalSeconds:0.0} s com {Environment.ProcessorCount} núcleos, pico de {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MB");
    var again = AnatomyAnalyzer.Analyze(prepared, garments[0]).Report;
    var options = new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    Check("repetição idêntica", JsonSerializer.Serialize(again, options) == JsonSerializer.Serialize(reports[0], options), garments[0].Id);
    File.WriteAllText(args[1], JsonSerializer.Serialize(reports, options));
}
return ok ? 0 : 1;
