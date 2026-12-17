using System.Text.Json;
using Anatomy.Contracts;
using Anatomy.Formats;
using Anatomy.GameData;
using Sakr.Project;
using static Sakr.Words.Language;

namespace Sakr.Mods;

/// <param name="Folder">Onde estão as malhas do CBBE sem nenhum slider e os sliders delas, dos arquivos do BodySlide.</param>
public sealed record BodySource(string Folder);

/// <summary>
/// Monta os corpos em que as roupas são medidas a partir do CBBE da própria pessoa. São três formas do mesmo corpo, cada uma
/// com os seus sliders. As malhas são de outro autor, por isso não vêm com o programa: vêm só os números dos sliders.
/// </summary>
public static class ReferenceBodies
{
    private const string Place = "Tools/BodySlide/ShapeData/CBBE";

    /// <param name="File">Nome do NIF e do OSD, sem a extensão.</param>
    /// <param name="Prefix">O que o OSD põe antes do nome de cada slider.</param>
    private sealed record Template(string File, string Prefix);

    private static readonly Template Full = new("CBBEBody", "CBBE"), Reduced = new("CBBEBodyReduced", "BaseFemaleBody:0");

    /// <param name="Cut">Altura, em unidades do jogo, abaixo da qual a malha é cortada. Zero deixa inteira.</param>
    private sealed record Recipe(string Id, Template Mesh, double Cut, Dictionary<string, double> Sliders);

    /// Faces que ficam no corpo sem pé, em pares de começo e fim. Valem só para a malha que o programa conhece, e dão o mesmo
    /// recorte da calibração. Em outra versão do CBBE vale a altura, que muda poucas faces no tornozelo.
    private const string KnownFull = "ea418a7e5d8d48807bf4f9128cc3c3110adaa45427c01ef08061abf5a554f3f6";
    private static readonly int[] WithoutFeet =
    [
        0, 26144, 26284, 26296, 26320, 26326, 26470, 26476, 26494, 26500, 26604, 26612, 26654, 26655, 27456, 27458, 27462, 27464, 27482, 27486, 27576, 27583,
        27612, 27614, 27640, 27647, 27950, 27954, 28240, 28242, 28246, 28248, 28356, 28364, 28428, 28436, 28772, 28780, 28906, 28914, 29554, 29562, 30264, 30268,
        31728, 31732, 31734, 31747, 31917, 31925, 32171, 32172, 33859, 33867, 34471, 34493, 34747, 34759, 34783, 34789, 34933, 34939, 34957, 34963, 35067, 35075,
        35122, 35123, 35919, 35923, 35947, 35951, 36039, 36041, 36042, 36047, 36075, 36077, 36103, 36105, 36106, 36111, 36415, 36419, 36703, 36707, 36819, 36827,
        36891, 36899, 37235, 37243, 37369, 37377, 38017, 38025, 38729, 38733, 40193, 40210, 40380, 40388, 40639, 40640, 42322, 42330, 42934, 42956, 43070, 43150,
    ];

    private static readonly Recipe[] Recipes =
    [
        // Sem nenhum slider. É o preferido do motor, e as regiões do corpo foram definidas nele.
        new("CBBEBody", Full, 0, []),
        // A forma em que a ASA foi feita, reconhecida pelos sliders: muita roupa justa assenta nela. O pé ficou de fora na calibração.
        new("CorpoASA", Full, 8.5, new()
        {
            ["Ankles"] = .55, ["AppleCheeks"] = .15, ["ArmpitHeight"] = .58, ["Arms"] = .93, ["Belly"] = .15, ["BigButt"] = .2, ["BreastCenterBig"] = .41, ["BreastGravity2"] = .31,
            ["BreastHeight"] = .38, ["BreastPerkiness"] = .51, ["BreastTopSlope"] = .93, ["BreastWidth"] = .06, ["Breasts"] = .47, ["BreastsCleavage"] = .26, ["BreastsTogether"] = .54,
            ["Butt"] = -.1, ["ButtNew"] = .5, ["ButtShape2"] = -.15, ["ButtSmall"] = .2, ["CalfSize"] = 1.5, ["ChestDepth"] = -.1, ["ChestWidth"] = -.15, ["CrotchBack"] = .55,
            ["ForearmSize"] = .14, ["HipBack"] = .5, ["HipBone"] = -.25, ["HipUpperWidth"] = .45, ["Hips"] = .1, ["LegShape"] = 1, ["LegsThin"] = .7, ["NippleDown"] = .24,
            ["NippleLength"] = -.05, ["NipplePerk2"] = .62, ["NipplePerkiness"] = .66, ["NippleSize"] = .3, ["NippleTip"] = .15, ["PushUp"] = .05, ["ShoulderTweak"] = .19,
            ["ShoulderWidth"] = 1, ["SlimThighs"] = .4, ["SternumDepth"] = .1, ["Thighs"] = .1, ["TummyTuck"] = .1, ["Waist"] = 1, ["WideWaistLine"] = -.75,
        }),
        // O preset CBBE Curvy na malha reduzida, que é o corpo que o CBBE instala.
        new("FemaleBody_CBBE", Reduced, 0, new()
        {
            ["Ankles"] = .25, ["AppleCheeks"] = .2, ["Arms"] = .25, ["BackArch"] = .25, ["Belly"] = .15, ["BreastCenter"] = .75, ["BreastCenterBig"] = .25, ["BreastGravity2"] = .1,
            ["BreastHeight"] = .2, ["BreastTopSlope"] = .6, ["Breasts"] = .3, ["BreastsTogether"] = .4, ["Butt"] = .6, ["ButtNew"] = 1, ["CalfSize"] = .35, ["ChubbyWaist"] = .25,
            ["CrotchBack"] = .5, ["HipBack"] = .2, ["LegShape"] = 1, ["NippleDown"] = .3, ["NipplePerkiness"] = .1, ["ShoulderTweak"] = 1, ["ShoulderWidth"] = .8, ["Thighs"] = .25,
            ["Waist"] = .75, ["WaistHeight"] = .1,
        }),
    ];

    /// <summary>
    /// Onde está o CBBE: nos mods, ligados ou não, na pasta overwrite ou na do jogo. Os ligados vêm primeiro. Mods do mesmo
    /// Mod Organizer podem ter mais de uma cópia, e nem toda serve.
    /// </summary>
    public static IReadOnlyList<BodySource> Find(Mo2Instance instance, string? profile)
    {
        string list = profile is null ? "" : Path.Combine(instance.ProfilePath(profile), "modlist.txt");
        var enabled = File.Exists(list) ? File.ReadAllLines(list).Where(line => line.StartsWith('+')).Select(line => line[1..].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        return [.. Directory.GetDirectories(instance.Mods).OrderByDescending(folder => enabled.Contains(Path.GetFileName(folder)))
            .Append(instance.Overwrite).Append(instance.GameData).Select(At).OfType<BodySource>()];
    }

    /// <summary>Numa pasta escolhida pela pessoa: a do mod, a de um zip extraído ou qualquer uma até a do próprio corpo.</summary>
    public static IReadOnlyList<BodySource> Find(string folder)
    {
        if (At(folder) is { } whole) return [whole];
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 8, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        return [.. Directory.EnumerateFiles(folder, Full.File + ".nif", options).Select(nif => Pair(Path.GetDirectoryName(nif)!)).OfType<BodySource>()];
    }

    private static BodySource? At(string folder) => Pair(Path.Combine([folder, .. Place.Split('/')]));

    private static BodySource? Pair(string folder) =>
        Recipes.Select(recipe => recipe.Mesh).Distinct().All(mesh => File.Exists(Path.Combine(folder, mesh.File + ".nif")) && File.Exists(Path.Combine(folder, mesh.File + ".osd"))) ? new(folder) : null;

    /// <summary>Monta os corpos com a primeira cópia que servir e guarda no formato que o <see cref="Analyzer"/> abre.</summary>
    /// <param name="destination">Pasta do programa. Só é trocada depois de tudo pronto.</param>
    /// <exception cref="InvalidDataException">Nenhuma cópia serve. A mensagem está pronta para a tela.</exception>
    public static void Build(IReadOnlyList<BodySource> sources, string destination)
    {
        string? problem = null;
        foreach (var source in sources)
        {
            try { Build(source, destination); return; }
            catch (InvalidDataException e) { problem ??= L($"O CBBE em {source.Folder} não serve. {Engine(e.Message)}", $"The CBBE in {source.Folder} can't be used. {Engine(e.Message)}"); }
        }
        throw new InvalidDataException(problem ?? L("Não achei o CBBE (Caliente's Beautiful Bodies Enhancer).", "I couldn't find CBBE (Caliente's Beautiful Bodies Enhancer)."));
    }

    private static void Build(BodySource source, string destination)
    {
        var meshes = Recipes.GroupBy(recipe => recipe.Mesh).ToDictionary(group => group.Key, group => Open(source.Folder, group.Key, group.SelectMany(recipe => recipe.Sliders.Keys)));

        string temporary = destination + ".tmp";
        if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
        foreach (var recipe in Recipes) Write(Path.Combine(temporary, "corpos", recipe.Id), recipe, meshes[recipe.Mesh]);
        // Só vale inteira: metade dos corpos mudaria as medidas.
        if (Directory.Exists(destination)) Directory.Delete(destination, true);
        Directory.Move(temporary, destination);
    }

    private sealed record Opened(string Sha256, NifShape Shape, IReadOnlyDictionary<string, SliderShape> Sliders);

    /// <param name="needed">Sliders que as receitas usam nesta malha.</param>
    private static Opened Open(string folder, Template mesh, IEnumerable<string> needed)
    {
        NifModel file;
        byte[] nif = File.ReadAllBytes(Path.Combine(folder, mesh.File + ".nif"));
        // A biblioteca reclama de um arquivo estragado de vários jeitos. Para a pessoa, é um só.
        try { file = NifReader.Read(nif); } catch (Exception e) when (e is not OutOfMemoryException) { throw new InvalidDataException(L($"A malha {mesh.File} não abre.", $"Mesh {mesh.File} does not open."), e); }
        var sliders = OsdReader.Read(File.ReadAllBytes(Path.Combine(folder, mesh.File + ".osd")));
        var shape = file.Shapes.MaxBy(s => s.Mesh.VertexCount);
        if (shape?.Skin is null || shape.Bind.Warning is not null || !shape.Mesh.HasUvs) throw new InvalidDataException(L($"A malha {mesh.File} está incompleta.", $"Mesh {mesh.File} is incomplete."));
        // Os limites das regiões são alturas deste corpo: outro corpo com o mesmo nome daria medidas erradas.
        double low = double.MaxValue, high = double.MinValue;
        for (int v = 0; v < shape.Mesh.VertexCount; v++) (low, high) = (Math.Min(low, shape.Mesh.Vertex(v).Z), Math.Max(high, shape.Mesh.Vertex(v).Z));
        if (Math.Abs(low - .6) > 1 || Math.Abs(high - 114.1) > 1) throw new InvalidDataException(L("Ele tem outra altura, então parece ser outro corpo com o mesmo nome.", "It has a different height, so it looks like another body with the same name."));
        if (sliders.Values.Any(slider => slider.Vertices.Any(v => v >= shape.Mesh.VertexCount))) throw new InvalidDataException(L("Os sliders são de outra malha.", "The sliders belong to another mesh."));
        if (needed.FirstOrDefault(name => !sliders.ContainsKey(mesh.Prefix + name)) is { } missing) throw new InvalidDataException(L($"Falta o slider {missing}. Atualize o CBBE.", $"Slider {missing} is missing. Update CBBE."));
        return new(file.Sha256, shape, sliders);
    }

    private static void Write(string folder, Recipe recipe, Opened mesh)
    {
        var shape = mesh.Shape;
        int count = shape.Mesh.VertexCount;
        var moved = new Vec3[count];
        foreach (var (name, amount) in recipe.Sliders)
        {
            var slider = mesh.Sliders[recipe.Mesh.Prefix + name];
            for (int i = 0; i < slider.Vertices.Length; i++) moved[slider.Vertices[i]] += slider.Moves[i] * amount;
        }
        // O BodySlide grava as posições em meia precisão. Com o mesmo arredondamento, a malha sai igual à que ele gera.
        var positions = shape.LocalPositions.Select((value, i) => (float)(Half)(value + (i % 3 == 0 ? moved[i / 3].X : i % 3 == 1 ? moved[i / 3].Y : moved[i / 3].Z))).ToArray();
        var triangles = shape.Mesh.Triangles.ToArray();
        // As normais do arquivo são da forma sem slider.
        float[] normals = recipe.Sliders.Count == 0 ? shape.Normals : Normals(shape.LocalPositions, positions, triangles);
        if (recipe.Cut > 0)
            triangles = mesh.Sha256 == KnownFull ? [.. WithoutFeet.Chunk(2).SelectMany(range => triangles[(3 * range[0])..(3 * range[1])])]
                : [.. triangles.Chunk(3).Where(face => face.All(v => shape.Mesh.Vertex(v).Z >= recipe.Cut)).SelectMany(face => face)];

        int[] kept = [.. triangles.Distinct().Order()];
        var place = new int[count];
        for (int i = 0; i < kept.Length; i++) place[kept[i]] = i;
        Directory.CreateDirectory(folder);
        using (var writer = new BinaryWriter(File.Create(Path.Combine(folder, "shape_0.bin"))))
        {
            foreach (int v in kept) for (int k = 0; k < 3; k++) writer.Write(positions[3 * v + k]);
            foreach (int v in kept) for (int k = 0; k < 3; k++) writer.Write(normals[3 * v + k]);
            foreach (int v in kept) for (int k = 0; k < 2; k++) writer.Write(shape.Mesh.Uvs[2 * v + k]);
            foreach (int v in kept) for (int k = 0; k < 4; k++) writer.Write(shape.BoneIndices[4 * v + k]);
            foreach (int v in kept) for (int k = 0; k < 4; k++) writer.Write(shape.Weights[4 * v + k]);
            foreach (int v in triangles) writer.Write(place[v]);
        }
        var offset = shape.Bind.Offset;
        File.WriteAllBytes(Path.Combine(folder, "meta.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            key = recipe.Id, sourceSha256 = mesh.Sha256, sliders = recipe.Sliders,
            shapes = new[] { new { index = 0, name = shape.Mesh.Name, material = shape.Material, vertexCount = kept.Length, triangleCount = triangles.Length / 3,
                bindOffset = new[] { offset.X, offset.Y, offset.Z }, bones = shape.Skin!.Bones } },
        }));
    }

    /// Média das faces em volta. Vértices no mesmo ponto, separados só pela costura da textura, ficam com a mesma normal.
    private static float[] Normals(float[] original, float[] positions, int[] triangles)
    {
        Vec3 At(float[] from, int v) => new(from[3 * v], from[3 * v + 1], from[3 * v + 2]);
        var together = new Dictionary<Vec3, Vec3>();
        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vec3 a = At(positions, triangles[t]), normal = Vec3.Cross(At(positions, triangles[t + 1]) - a, At(positions, triangles[t + 2]) - a);
            for (int k = 0; k < 3; k++)
            {
                var point = At(original, triangles[t + k]);
                together[point] = together.GetValueOrDefault(point) + normal;
            }
        }
        var normals = new float[positions.Length];
        for (int v = 0; v < positions.Length / 3; v++)
        {
            var sum = together.GetValueOrDefault(At(original, v));
            var unit = sum.Length > 0 ? sum.Normalized() : new Vec3(0, 0, 1);
            (normals[3 * v], normals[3 * v + 1], normals[3 * v + 2]) = ((float)unit.X, (float)unit.Y, (float)unit.Z);
        }
        return normals;
    }
}
