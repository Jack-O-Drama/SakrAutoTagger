using Anatomy.Bodies;
using Anatomy.GameData;
using Sakr.Mods;
using Sakr.Project;

// Uso: Sakr.Bundle <pasta nova> <Mod Organizer> <perfil> <pacote com corpos> <plugin> [plugin…]
// Resume as roupas desses plugins ao que o motor lê, para estudar as regras. Só lê os mods.
if (args.Length < 5) { Console.Error.WriteLine("Uso: Sakr.Bundle <pasta nova> <Mod Organizer> <perfil> <pacote> <plugin> [plugin…]"); return 2; }
string output = args[0];
string[] plugins = args[4..];
if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) { Console.Error.WriteLine("A pasta de saída precisa estar vazia."); return 1; }

var catalog = ModCatalog.Read(Mo2Instance.Open(args[1]), args[2]);
if (plugins.Except(catalog.Mods.Select(mod => mod.Plugin), StringComparer.OrdinalIgnoreCase).ToArray() is { Length: > 0 } unknown) { Console.Error.WriteLine("Não achei no perfil: " + string.Join(", ", unknown)); return 1; }
var skin = new SkinDetector(GeometryPackage.Bodies(args[3])[0].Mesh);
var source = catalog.Choose(plugins, null);
var failures = GarmentBundle.Write(output, source, source.Garments, skin);

using var bundle = new GarmentBundle(output);
int different = bundle.Garments.AsParallel().Count(garment => bundle.Load(garment, skin).Fingerprint != bundle.Recall(garment));
foreach (var group in bundle.Garments.GroupBy(garment => garment.Plugin)) Console.WriteLine($"{group.Key}: {group.Count()} roupas");
foreach (var (garment, reason) in failures) Console.WriteLine($"não abriu: {garment.Name} [{garment.Plugin}]: {reason}");
foreach (string file in Directory.GetFiles(output, "*.zip").Order()) Console.WriteLine($"{Path.GetFileName(file)}: {new FileInfo(file).Length / 1048576.0:0.0} MB");
Console.WriteLine($"{bundle.Garments.Count} roupas, {different} diferentes depois de ler de volta");
return different == 0 ? 0 : 1;
