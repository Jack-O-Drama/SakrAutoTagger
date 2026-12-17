using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Anatomy.Bodies;
using Anatomy.Contracts;
using Anatomy.Formats;
using Anatomy.GameData;
using Sakr.Project;
using static Sakr.Words.Language;

namespace Sakr.Mods;

/// <summary>
/// Roupas lidas direto dos mods, uma de cada vez e só quando alguém precisa. Nada é copiado para o disco. Cada roupa sai daqui
/// igual à que sairia do pacote de geometria, e a impressão digital das duas confirma isso.
/// </summary>
public sealed partial class ModGarments : IGarmentSource
{
    /// Muda quando a leitura passa a devolver outra coisa para os mesmos arquivos.
    private const string ReaderVersion = "leitor-2";
    /// O classificador foi avaliado com transparências deste tamanho.
    private const int AlphaLimit = 1024;

    public ModCatalog Catalog { get; }
    public IReadOnlyList<GarmentEntry> Garments { get; }

    private readonly ProfileSnapshot _files;
    private readonly Dictionary<string, EquippedArmor> _armor;
    private readonly FingerprintMemo? _memo;
    private readonly ConcurrentDictionary<string, string> _stamps = new(StringComparer.OrdinalIgnoreCase);

    internal ModGarments(ModCatalog catalog, ProfileSnapshot files, IReadOnlyList<EquippedArmor> armor, FingerprintMemo? memo)
    {
        (Catalog, _files, _memo) = (catalog, files, memo);
        var entries = armor.Select(item => (Armor: item, Entry: new GarmentEntry($"{item.Id.Plugin}|{item.Id.Local}", "", item.Name!.Trim(), item.EditorId ?? "", item.SourceLayer, item.Id.Plugin, "",
            (item.Slots & 1u << 3) != 0, item.Id.Local))).ToArray();
        _armor = entries.ToDictionary(pair => pair.Entry.Code, pair => pair.Armor);
        Garments = [.. entries.Select(pair => pair.Entry).OrderBy(g => g.Plugin, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.LocalId, StringComparer.Ordinal)];
    }

    public string? Recall(GarmentEntry garment) =>
        _memo?.Find(Key(_armor[garment.Code])) is { } known && State(known.Files) == known.FilesState ? known.Fingerprint : null;

    public LoadedGarment Load(GarmentEntry garment, SkinDetector skin)
    {
        var armor = _armor[garment.Code];
        var reading = new Reading(_files);
        var parts = new List<GarmentPart>();
        var display = new List<PartDisplay>();
        var heels = new HashSet<double>();
        foreach (var addon in ModCatalog.Worn(armor).Where(addon => !addon.FirstPersonOnly))
        {
            if (addon.Issue is not null) throw new InvalidDataException(L($"Falta uma parte desta roupa no mod ({addon.Id.Plugin} {addon.Id.Local}).", $"Part of this outfit is missing from the mod ({addon.Id.Plugin} {addon.Id.Local})."));
            if (addon.Mesh is not { } mesh) continue;
            var model = NifReader.Read(reading.Open(mesh) ?? throw new InvalidDataException(L($"Falta a malha {mesh}. Se a roupa é do BodySlide, gere as malhas dela e abra de novo.", $"Mesh {mesh} is missing. If the outfit comes from BodySlide, build its meshes and open it again.")));
            if (model.Shapes.Count == 0) throw new InvalidDataException(L($"A malha {mesh} está vazia.", $"Mesh {mesh} is empty."));
            if (Heel(reading, mesh) is { } height) heels.Add(height);
            foreach (var shape in model.Shapes) Add(shape, addon, armor, reading, skin, parts, display);
        }
        if (parts.Count == 0) throw new InvalidDataException(L("Esta peça não tem malha feminina.", "This piece has no female mesh."));
        // Duas alturas diferentes na mesma roupa não dizem qual vale.
        var asset = new GarmentAsset(new(garment.Code, parts), display, heels.Count == 1 ? heels.Single() : null);
        string fingerprint = GarmentFingerprint.Of(asset);
        string[] read = reading.Paths;
        _memo?.Store(Key(armor), fingerprint, read, State(read));
        return new(asset, fingerprint);
    }

    private static void Add(NifShape shape, FemaleAddon addon, EquippedArmor armor, Reading reading, SkinDetector skin, List<GarmentPart> parts, List<PartDisplay> display)
    {
        var effective = MaterialSwaps.Resolve(shape.Material, addon, armor.DefaultSwaps);
        var read = reading.Material(effective.Path, shape.Embedded);
        var surface = read.Surface;
        // Só os campos que o motor usa, na mesma forma em que o pacote os guarda.
        var material = surface.UnknownReason is { } reason ? SurfaceMaterial.Unknown(reason) : surface with { AlphaMap = surface.AlphaMap is { } alpha ? Reduce(alpha) : null };
        var mesh = shape.Mesh.HasUvs ? shape.Mesh : new TriangleMesh(shape.Mesh.Name, [.. shape.Mesh.Positions], [.. shape.Mesh.Triangles], Enumerable.Repeat(float.NaN, shape.Mesh.VertexCount * 2).ToArray());
        var role = SkinRules.IsBody(mesh, effective.Path, skin) ? PartRole.Skin : PartRole.Unknown;
        parts.Add(new(mesh, material, role));
        var palette = effective.PaletteIndex ?? shape.PaletteScale;
        // Sem a transparência inteira, que só ocuparia memória enquanto a roupa está na tela.
        var color = read with { Surface = SurfaceMaterial.Opaque };
        display.Add(new(SkinRules.Normals(shape.Normals, mesh), null, SkinRules.LooksLikeSkin(role, effective.Path, read.Texture), () => reading.Color(color, palette)));
    }

    /// Ponto mais próximo, como o pacote sempre fez.
    internal static AlphaMap Reduce(AlphaMap alpha)
    {
        double scale = Math.Min(1, AlphaLimit / (double)Math.Max(alpha.Width, alpha.Height));
        if (scale == 1) return alpha;
        int w = Math.Max(1, (int)Math.Round(alpha.Width * scale, MidpointRounding.AwayFromZero)), h = Math.Max(1, (int)Math.Round(alpha.Height * scale, MidpointRounding.AwayFromZero));
        var pixels = new byte[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) pixels[y * w + x] = alpha[(int)((x + .5) * alpha.Width / w), (int)((y + .5) * alpha.Height / h)];
        return new(w, h, pixels);
    }

    private static double? Heel(Reading reading, string mesh)
    {
        if (reading.Open(Path.ChangeExtension(mesh, ".txt")) is not { } bytes) return null;
        var match = HeightLine().Match(Encoding.UTF8.GetString(bytes).Trim().TrimStart('﻿'));
        return match.Success && double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double height) && double.IsFinite(height) ? height : null;
    }

    [GeneratedRegex(@"(?:^|\r?\n)\s*Height\s*=\s*([+-]?[0-9]+(?:[.,][0-9]+)?)\s*(?=$|\r?\n)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeightLine();

    /// Tudo o que os plugins dizem sobre a roupa. O conteúdo dos arquivos entra pelo estado deles.
    private static string Key(EquippedArmor armor)
    {
        var text = new StringBuilder($"{ReaderVersion}\n{armor.Id.Plugin}|{armor.Id.Local}\n").AppendLine(string.Join(';', armor.DefaultSwaps.Select(Swap)));
        foreach (var addon in ModCatalog.Worn(armor).Where(addon => !addon.FirstPersonOnly))
            text.AppendLine(CultureInfo.InvariantCulture, $"{addon.Id}|{addon.Mesh}|{addon.Issue}|{addon.PaletteIndex}|{(addon.ModelSwap is { } swap ? Swap(swap) : "")}");
        return "mod|" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));

        static string Swap(MaterialSwap swap) => $"{swap.Id}:{string.Join(',', swap.Replacements.Select(r => $"{r.Original}>{r.Replacement}"))}";
    }

    /// De onde vem cada arquivo e se ele mudou: pasta, tamanho e data. Um mod novo que passa na frente também muda isto.
    private string State(IEnumerable<string> paths)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in paths)
        {
            var origin = _files.Resolve(path)?.Winner;
            hash.AppendData(Encoding.UTF8.GetBytes($"{path}|{origin?.Entry}|{(origin is null ? "" : _stamps.GetOrAdd(origin.File, Stamp))}\n"));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());

        static string Stamp(string file)
        {
            var info = new FileInfo(file);
            return info.Exists ? $"{file}|{info.Length}|{info.LastWriteTimeUtc.Ticks}" : file + "|sumiu";
        }
    }

    /// <summary>Uma leitura de roupa. Lembra cada arquivo pedido, achado ou não.</summary>
    private sealed class Reading(ProfileSnapshot files)
    {
        private readonly SortedSet<string> _paths = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MaterialRead> _materials = new(StringComparer.OrdinalIgnoreCase);

        public string[] Paths => [.. _paths];

        public byte[]? Open(string path)
        {
            _paths.Add(VirtualPath.Normalize(path).ToLowerInvariant());
            return files.Resolve(path)?.Winner.Read();
        }

        public MaterialRead Material(string? path, EmbeddedMaterial? embedded)
        {
            if (path is null) return embedded is null ? new(SurfaceMaterial.Unknown("NIF sem caminho de material."), null, null, null) : Embedded(embedded);
            string key;
            try { key = VirtualPath.Under("materials", path); }
            catch (InvalidDataException e) { return new(SurfaceMaterial.Unknown(e.Message), null, null, null); }
            if (_materials.TryGetValue(key, out var known)) return known;
            MaterialRead material;
            try
            {
                bool Exists(string texture) => files.Resolve(texture) is not null;
                material = Open(key) is not { } bytes ? new(SurfaceMaterial.Unknown($"Material ausente: {key}."), null, null, null)
                    : key.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) ? MaterialReader.ReadPbr(bytes, Open, Exists) : MaterialReader.Read(bytes, Open, Exists);
            }
            catch (Exception e) when (e is IOException or ArgumentException or InvalidDataException or OverflowException) { material = new(SurfaceMaterial.Unknown(e.Message), null, null, null); }
            return _materials[key] = material;
        }

        private MaterialRead Embedded(EmbeddedMaterial embedded)
        {
            string? texture = null;
            try
            {
                texture = VirtualPath.Under("textures", embedded.Texture!);
                var surface = embedded.Surface;
                if (surface.AlphaBlend || surface.AlphaTest)
                    surface = surface with { AlphaMap = DdsAlphaReader.Read(Open(texture) ?? throw new FileNotFoundException($"DDS embutido ausente: {texture}.")) };
                return new(surface, null, texture, files.Resolve(texture) is not null, false);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or OverflowException) { return new(SurfaceMaterial.Unknown(e.Message), null, texture, null, false); }
        }

        /// <summary>Nulo quando não dá para saber a cor: a parte aparece lisa.</summary>
        public PartColor? Color(MaterialRead material, float? paletteIndex)
        {
            try
            {
                if (material.Texture is null || files.Resolve(material.Texture)?.Winner.Read() is not { } dds) return null;
                var image = DdsColorReader.Read(dds);
                if (material.PaletteColor == true)
                {
                    if (material.PaletteTexture is null || paletteIndex is not >= 0 or not <= 1 || files.Resolve(material.PaletteTexture)?.Winner.Read() is not { } ramp) return null;
                    image = DdsColorReader.Palette(image, DdsColorReader.Read(ramp), paletteIndex.Value);
                }
                return new(image.Width, image.Height, image.Bgra);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException or UnauthorizedAccessException) { return null; }
        }
    }
}
