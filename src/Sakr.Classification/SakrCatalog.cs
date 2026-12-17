namespace Sakr.Classification;

public enum SakrGroup { ArmorTop, ArmorBottom, Panty, Bra, Pants, Skirt, Top, Stockings, Shoes }

/// <param name="LocalId">FormID sem o índice de carga.</param>
/// <param name="Name">EditorID sem o prefixo <c>sakr_kwd_</c>.</param>
/// <param name="IsBase">Base do grupo. As demais são tags, que o SAKR ignora sem a base.</param>
public sealed record SakrKeyword(string LocalId, string Name, SakrGroup Group, bool IsBase)
{
    public string EditorId => "sakr_kwd_" + Name;
}

/// <summary>As 40 keywords de roupa do SAKR 1.1.2, conferidas uma a uma com o ESM.</summary>
public static class SakrCatalog
{
    public const string Plugin = "SkimpyArmorKeywordResource.esm";
    public const string PluginSha256 = "d9c0d7759a70662e52c17a1d2cbba52e2e9203cb4b02c8236658099549274e15";

    public static IReadOnlyList<SakrKeyword> All { get; } =
    [
        new("000802", "armorTopFull", SakrGroup.ArmorTop, true),
        new("000803", "armorTopBreast", SakrGroup.ArmorTop, true),
        new("000804", "armorTopLewd", SakrGroup.ArmorTop, true),
        new("000805", "armorBottomFull", SakrGroup.ArmorBottom, true),
        new("000806", "armorBottomButt", SakrGroup.ArmorBottom, true),
        new("000807", "armorBottomLewd", SakrGroup.ArmorBottom, true),
        new("000808", "pantyNormal", SakrGroup.Panty, true),
        new("000809", "pantyThong", SakrGroup.Panty, true),
        new("00080A", "pantyGString", SakrGroup.Panty, true),
        new("0026B0", "pantyTagSheer", SakrGroup.Panty, false),
        new("00080B", "braNormal", SakrGroup.Bra, true),
        new("00080C", "braBikini", SakrGroup.Bra, true),
        new("00080D", "braMicroBikini", SakrGroup.Bra, true),
        new("0026AF", "braTagSheer", SakrGroup.Bra, false),
        new("00080E", "pantsLong", SakrGroup.Pants, true),
        new("00080F", "pantsShorts", SakrGroup.Pants, true),
        new("000810", "pantsHotPants", SakrGroup.Pants, true),
        new("000811", "pantsThong", SakrGroup.Pants, true),
        new("000812", "pantsTagTight", SakrGroup.Pants, false),
        new("000813", "pantsTagSheer", SakrGroup.Pants, false),
        new("000814", "skirtLong", SakrGroup.Skirt, true),
        new("000815", "skirtShort", SakrGroup.Skirt, true),
        new("000816", "skirtMini", SakrGroup.Skirt, true),
        new("000817", "skirtMicro", SakrGroup.Skirt, true),
        new("000818", "skirtTagTight", SakrGroup.Skirt, false),
        new("000819", "skirtTagSheer", SakrGroup.Skirt, false),
        new("00081A", "topFull", SakrGroup.Top, true),
        new("00081B", "topCleavage", SakrGroup.Top, true),
        new("00081C", "topLowCutCleavage", SakrGroup.Top, true),
        new("00081E", "topTagTankTop", SakrGroup.Top, false),
        new("00081D", "topTagCropTop", SakrGroup.Top, false),
        new("00081F", "topTagHalterTop", SakrGroup.Top, false),
        new("000820", "topTagSideBoob", SakrGroup.Top, false),
        new("000821", "topTagTight", SakrGroup.Top, false),
        new("000822", "topTagSheer", SakrGroup.Top, false),
        new("0026B1", "stockingsLong", SakrGroup.Stockings, true),
        new("0026B2", "stockingsTagShiny", SakrGroup.Stockings, false),
        new("0026B3", "stockingsTagSheer", SakrGroup.Stockings, false),
        new("0026B4", "shoesHighHeels", SakrGroup.Shoes, true),
        new("0026B5", "shoesKillerHeels", SakrGroup.Shoes, true),
    ];

    private static readonly Dictionary<string, SakrKeyword> ById = All.ToDictionary(k => k.LocalId, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, SakrKeyword> ByName = All.ToDictionary(k => k.Name, StringComparer.Ordinal);

    public static SakrKeyword FromId(string localId) =>
        ById.TryGetValue(localId, out var keyword) ? keyword : throw new ArgumentException($"Keyword fora do catálogo: {localId}.");
    public static SakrKeyword Named(string name) =>
        ByName.TryGetValue(name, out var keyword) ? keyword : throw new ArgumentException($"Keyword fora do catálogo: {name}.");
}
