using Sakr.Classification;
using Sakr.Review;
using static Sakr.Words.Language;

namespace Sakr.Export;

/// <summary>
/// Os códigos das 40 keywords em uma versão do SAKR. O original e o Redux usam o mesmo nome de arquivo, mas 35 códigos mudaram,
/// e muitos passaram a ser de outra keyword. Por isso um patch só serve para a versão em que foi feito.
/// </summary>
public sealed class SakrEdition
{
    /// <summary>1.1.2, do catálogo.</summary>
    public static SakrEdition Original { get; } = new(SakrVersion.Original, SakrCatalog.All.ToDictionary(k => k.Name, k => k.LocalId), true);

    /// <summary>1.1.0, conferidos um a um com o ESM e com o sakr.json do pacote.</summary>
    public static SakrEdition Redux { get; } = new(SakrVersion.Redux, new()
    {
        ["armorTopFull"] = "000801", ["armorTopBreast"] = "000802", ["armorTopLewd"] = "000803",
        ["armorBottomFull"] = "000804", ["armorBottomButt"] = "000805", ["armorBottomLewd"] = "000806",
        ["pantyNormal"] = "000807", ["pantyThong"] = "000808", ["pantyGString"] = "000809", ["pantyTagSheer"] = "00080A",
        ["braNormal"] = "00080B", ["braBikini"] = "00080C", ["braMicroBikini"] = "00080D", ["braTagSheer"] = "00080E",
        ["pantsLong"] = "00080F", ["pantsTagTight"] = "000810", ["pantsShorts"] = "000811", ["pantsHotPants"] = "000812", ["pantsTagSheer"] = "000813", ["pantsThong"] = "000814",
        ["skirtLong"] = "000815", ["skirtTagTight"] = "000816", ["skirtTagSheer"] = "000817", ["skirtShort"] = "000818", ["skirtMini"] = "000819", ["skirtMicro"] = "00081A",
        ["topFull"] = "00081B", ["topCleavage"] = "00081C", ["topLowCutCleavage"] = "00081D", ["topTagCropTop"] = "00081E", ["topTagHalterTop"] = "00081F",
        ["topTagSheer"] = "000820", ["topTagSideBoob"] = "000821", ["topTagTankTop"] = "000822", ["topTagTight"] = "000823",
        ["stockingsLong"] = "000824", ["shoesHighHeels"] = "000825", ["stockingsTagShiny"] = "000826", ["stockingsTagSheer"] = "000827", ["shoesKillerHeels"] = "000828",
    }, true);

    public static SakrEdition Of(SakrVersion version) => version == SakrVersion.Redux ? Redux : Original;
    public static string Label(SakrVersion version) => version == SakrVersion.Redux ? "SAKR Redux" : L("SAKR original", "the original SAKR");
    /// <summary>O nome sozinho, para títulos e botões.</summary>
    public static string Title(SakrVersion version) => version == SakrVersion.Redux ? "SAKR Redux" : L("SAKR original", "Original SAKR");

    private readonly Dictionary<string, string> _ids, _names;

    public SakrVersion Version { get; }
    /// <summary>Falso quando os códigos foram lidos de um arquivo que o programa não conhecia.</summary>
    public bool IsKnown { get; }

    private SakrEdition(SakrVersion version, Dictionary<string, string> ids, bool known)
    {
        (Version, _ids, IsKnown) = (version, ids, known);
        _names = ids.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);
    }

    public string Id(string name) => _ids[name];
    /// <returns>Nulo quando o código não é de uma keyword de roupa.</returns>
    public string? Name(string localId) => _names.GetValueOrDefault(localId);

    /// <summary>
    /// Lê os códigos do ESM instalado, pelo nome de cada keyword. Uma atualização que mude os códigos de novo continua servindo,
    /// desde que os nomes sejam os mesmos.
    /// </summary>
    /// <returns>Nulo quando falta alguma das 40 ou o arquivo não dá para ler.</returns>
    public static SakrEdition? Read(string path)
    {
        IReadOnlyDictionary<string, uint> found;
        try { found = PluginFile.Names(path, "KYWD"); } catch (InvalidDataException) { return null; }
        var ids = new Dictionary<string, string>();
        foreach (var keyword in SakrCatalog.All)
        {
            if (!found.TryGetValue(keyword.EditorId, out uint id)) return null;
            ids[keyword.Name] = id.ToString("X6");
        }
        if (ids.Values.Distinct().Count() != ids.Count) return null;
        int Same(SakrEdition known) => ids.Count(pair => known._ids[pair.Key] == pair.Value);
        var nearest = Same(Redux) > Same(Original) ? Redux : Original;
        return Same(nearest) == ids.Count ? nearest : new(nearest.Version, ids, false);
    }
}
