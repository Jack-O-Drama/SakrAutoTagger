using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Anatomy.Contracts;
using Sakr.Classification;
using static Sakr.Words.Language;

namespace Sakr.Project;

/// <summary>O que veste uma das metades do corpo.</summary>
/// <param name="Main">A parte com mais tecido ali.</param>
/// <param name="All">Todas as partes que cobrem um pedaço considerável, em ordem. Cinto e zíper ficam de fora.</param>
/// <param name="Area">Tecido da parte principal naquela altura.</param>
/// <param name="Top">Até que altura a parte principal sobe, dentro da faixa.</param>
public sealed record PieceZone(string Main, string[] All, double Area, double Top)
{
    /// Busto abaixado e barra cortada continuam com a mesma malha. O corpo do BodySlide muda a forma só um pouco.
    public bool SameShape(PieceZone other) => Main == other.Main && Math.Abs(Area - other.Area) <= .1 * Math.Max(Area, other.Area) && Math.Abs(Top - other.Top) <= 2;
}

/// <summary>
/// As peças de uma roupa, reconhecidas pela malha, e não pelo nome: a mesma calça aparece sozinha, no conjunto e nas misturas.
/// Usa os triângulos e a posição na textura, que não mudam quando o BodySlide veste a peça em outro corpo.
/// </summary>
public sealed record GarmentPieces(PieceZone? Upper, PieceZone? Lower)
{
    public static GarmentPieces Of(GarmentModel model)
    {
        var parts = model.Parts.Where(part => part.Role is not (PartRole.Skin or PartRole.Accessory)).Select(part => Measure(part.Mesh)).ToArray();
        return new(Zone(parts.Select(p => (p.Id, p.Upper))), Zone(parts.Select(p => (p.Id, p.Lower))));
    }

    /// Alturas no corpo de referência: do alto da coxa à cintura, e da costela ao ombro, sem os braços.
    private static (Lazy<string> Id, (double Area, double Top) Upper, (double Area, double Top) Lower) Measure(TriangleMesh mesh)
    {
        var triangles = mesh.Triangles;
        (double Area, double Top) upper = (0, 0), lower = (0, 0);
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            Vec3 a = mesh.Vertex(triangles[i]), b = mesh.Vertex(triangles[i + 1]), c = mesh.Vertex(triangles[i + 2]);
            var middle = (a + b + c) * (1 / 3.0);
            double area = Vec3.Cross(b - a, c - a).Length / 2;
            if (middle.Z is >= 58 and < 82) lower = (lower.Area + area, Math.Max(lower.Top, middle.Z));
            else if (middle.Z is >= 84 and < 108 && Math.Abs(middle.X) < 18) upper = (upper.Area + area, Math.Max(upper.Top, middle.Z));
        }
        return (new(() => Id(mesh)), upper, lower);
    }

    private static PieceZone? Zone(IEnumerable<(Lazy<string> Id, (double Area, double Top) Size)> parts)
    {
        var here = parts.Where(part => part.Size.Area > 0).OrderByDescending(part => part.Size.Area).ToArray();
        double total = here.Sum(part => part.Size.Area);
        // Pouco tecido ou muitos retalhos: não há uma peça para comparar.
        if (total < 60 || here[0].Size.Area < .4 * total) return null;
        return new(here[0].Id.Value, [.. here.Where(part => part.Size.Area >= .1 * total).Select(part => part.Id.Value).Order(StringComparer.Ordinal)], Math.Round(here[0].Size.Area, 1), Math.Round(here[0].Size.Top, 1));
    }

    private static string Id(TriangleMesh mesh)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(MemoryMarshal.AsBytes<int>(mesh.Triangles.ToArray()));
        hash.AppendData(MemoryMarshal.AsBytes<float>(mesh.Uvs.ToArray()));
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }
}

/// <param name="Id">Muda quando a marcação muda: um "está certo assim" não esconde um engano novo.</param>
/// <param name="Text">Para a tela.</param>
public sealed record Contradiction(string Id, string Text);

/// <summary>Acha a mesma peça marcada de um jeito numa roupa e de outro jeito em outra.</summary>
public static class Contradictions
{
    /// <param name="Reference">Aprovada: serve de comparação para as outras.</param>
    public sealed record Marked(string Key, string Title, GarmentPieces Pieces, IReadOnlyCollection<SakrKeyword> Choice, bool Reference);

    private static readonly SakrGroup[] UpperGroups = [SakrGroup.Top, SakrGroup.Bra, SakrGroup.ArmorTop], LowerGroups = [SakrGroup.Skirt, SakrGroup.Pants, SakrGroup.Panty];

    /// <summary>
    /// Só aponta quem está em desvantagem: se a peça é Tight em sete roupas e não é em uma, o aviso fica nessa uma. No empate, fica em
    /// quem está sem o Tight, porque esquecer é bem mais comum do que marcar sem querer. No empate de tipo, fica nas duas.
    /// Transparência fica de fora, porque depende do material e a mesma malha existe opaca e transparente.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<Contradiction>> Find(IEnumerable<Marked> garments)
    {
        var all = garments.ToArray();
        var found = new Dictionary<string, List<Contradiction>>();
        foreach (var (zone, groups) in new (Func<GarmentPieces, PieceZone?>, SakrGroup[])[] { (p => p.Upper, UpperGroups), (p => p.Lower, LowerGroups) })
            foreach (var same in all.Where(g => zone(g.Pieces) is not null).GroupBy(g => zone(g.Pieces)!.Main).Where(group => group.Skip(1).Any()))
            {
                var members = same.ToArray();
                foreach (var one in members)
                {
                    var here = zone(one.Pieces)!;
                    var others = members.Where(other => other.Reference && other.Key != one.Key && here.SameShape(zone(other.Pieces)!)).ToArray();
                    if (others.Length == 0) continue;
                    var texts = Tight(one, others, groups).Concat(Bases(one, [.. others.Where(other => here.All.SequenceEqual(zone(other.Pieces)!.All))], groups));
                    foreach (var contradiction in texts)
                    {
                        if (!found.TryGetValue(one.Key, out var list)) found[one.Key] = list = [];
                        list.Add(contradiction);
                    }
                }
            }
        return found.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<Contradiction>)pair.Value);
    }

    /// Justa é da peça, mesmo com cinto ou jaqueta por cima.
    private static IEnumerable<Contradiction> Tight(Marked one, Marked[] others, SakrGroup[] groups)
    {
        foreach (var group in groups)
        {
            if (SakrCatalog.All.FirstOrDefault(k => k.Group == group && k.Name.EndsWith("TagTight", StringComparison.Ordinal)) is not { } tight || Base(one, group) is null) continue;
            bool has = one.Choice.Contains(tight);
            var worn = others.Where(other => Base(other, group) is not null).ToLookup(other => other.Choice.Contains(tight));
            Marked[] against = [.. worn[!has]];
            if (against.Length <= worn[has].Count() + (has ? 1 : 0)) continue;
            string title = KeywordText.Group(group);
            yield return new($"{one.Key}|{tight.Name}|{has}", has ? L($"{title} Tight: você não marcou na mesma peça em {Names(against)}.", $"{title} Tight: you did not tag it on the same piece in {Names(against)}.") : L($"{title} Tight: você marcou na mesma peça em {Names(against)}, e aqui não.", $"{title} Tight: you tagged it on the same piece in {Names(against)}, but not here."));
        }
    }

    /// Com exatamente as mesmas peças, o tipo também tem de bater.
    private static IEnumerable<Contradiction> Bases(Marked one, Marked[] others, SakrGroup[] groups)
    {
        string mine = Types(one, groups);
        int agree = others.Count(other => Types(other, groups) == mine);
        var against = others.Where(other => Types(other, groups) != mine).GroupBy(other => Types(other, groups)).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).FirstOrDefault();
        if (against is null || against.Count() <= agree) yield break;
        yield return new($"{one.Key}|{groups[0]}|{mine}|{against.Key}", L($"{(against.Key.Length == 0 ? "Nada marcado" : against.Key)}: foi assim que você deixou as mesmas peças em {Names([.. against])}. Aqui está {(mine.Length == 0 ? "sem nada" : mine)}.",
            $"{(against.Key.Length == 0 ? "Nothing tagged" : Shown(against.First(), groups))}: that is how you left the same pieces in {Names([.. against])}. Here it is {(mine.Length == 0 ? "empty" : Shown(one, groups))}."));
    }

    private static SakrKeyword? Base(Marked garment, SakrGroup group) => garment.Choice.FirstOrDefault(k => k.Group == group && k.IsBase);

    /// Faz parte do que fica gravado quando a pessoa aceita uma contradição: não muda com o idioma.
    private static string Types(Marked garment, SakrGroup[] groups) => string.Join(" e ", groups.Select(group => Base(garment, group)).OfType<SakrKeyword>().Select(k => $"{KeywordText.Portuguese(k.Group)} {KeywordText.Name(k)}"));

    private static string Shown(Marked garment, SakrGroup[] groups) => string.Join(L(" e ", " and "), groups.Select(group => Base(garment, group)).OfType<SakrKeyword>().Select(k => $"{KeywordText.Group(k.Group)} {KeywordText.Name(k)}"));

    private static string Names(Marked[] garments) => garments.Length switch
    {
        1 => garments[0].Title,
        2 => L($"{garments[0].Title} e {garments[1].Title}", $"{garments[0].Title} and {garments[1].Title}"),
        var count => L($"{garments[0].Title} e mais {count - 1}", $"{garments[0].Title} and {count - 1} more"),
    };
}

/// <summary>Contradições que a pessoa olhou e disse que estão certas. Perder o arquivo só faz os avisos voltarem.</summary>
public sealed class AcceptedContradictions(string file)
{
    private readonly HashSet<string> _ids = Read(file);

    public bool Has(Contradiction contradiction) => _ids.Contains(contradiction.Id);

    /// <exception cref="IOException">Não deu para gravar. Nada muda.</exception>
    public void Accept(IEnumerable<Contradiction> contradictions)
    {
        string[] added = [.. contradictions.Select(c => c.Id).Where(id => !_ids.Contains(id))];
        if (added.Length == 0) return;
        SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(_ids.Concat(added).Order(StringComparer.Ordinal)));
        _ids.UnionWith(added);
    }

    private static HashSet<string> Read(string file)
    {
        try { if (File.Exists(file) && JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(file)) is { } saved) return [.. saved]; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return [];
    }
}
