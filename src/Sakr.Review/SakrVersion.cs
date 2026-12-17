using Sakr.Classification;

namespace Sakr.Review;

/// <summary>
/// Os dois SAKR que existem. As keywords têm os mesmos nomes, então uma marcação serve para os dois. Mudam os códigos no
/// plugin e a conta da nota.
/// </summary>
public enum SakrVersion
{
    /// <summary>O de twistedtrebla, 1.1.2.</summary>
    Original,
    /// <summary>O de Evi1Panda, a partir da 1.1.0.</summary>
    Redux,
}

/// <summary>
/// Nota de uma roupa no SAKR Redux 1.1.0, com os valores que vêm no sakr.json. Segue CalculateExposureTop e
/// CalculateExposureBottom: a camada de fora decide, e só uma camada que chega a 100 deixa ver a de baixo. Não inclui o que
/// meia e salto somam à nota geral da personagem.
/// </summary>
public static class ReduxRating
{
    private const int Naked = 100;

    private static readonly Dictionary<string, int> Values = new(StringComparer.Ordinal)
    {
        ["armorTopFull"] = 0, ["armorTopBreast"] = 70, ["armorTopLewd"] = 100,
        ["armorBottomFull"] = 0, ["armorBottomButt"] = 70, ["armorBottomLewd"] = 100,
        ["topFull"] = 0, ["topCleavage"] = 40, ["topLowCutCleavage"] = 60,
        ["topTagTankTop"] = 5, ["topTagCropTop"] = 10, ["topTagHalterTop"] = 5, ["topTagSideBoob"] = 10, ["topTagTight"] = 5, ["topTagSheer"] = 100,
        ["braNormal"] = 70, ["braBikini"] = 80, ["braMicroBikini"] = 95, ["braTagSheer"] = 100,
        ["pantsLong"] = 0, ["pantsShorts"] = 25, ["pantsHotPants"] = 50, ["pantsThong"] = 75, ["pantsTagTight"] = 5, ["pantsTagSheer"] = 100,
        ["skirtLong"] = 10, ["skirtShort"] = 35, ["skirtMini"] = 65, ["skirtMicro"] = 100, ["skirtTagTight"] = 5, ["skirtTagSheer"] = 100,
        ["pantyNormal"] = 80, ["pantyThong"] = 90, ["pantyGString"] = 95, ["pantyTagSheer"] = 100,
    };

    public static SakrScore Of(KeywordChoice choice) => new(
        Outermost(choice, SakrGroup.ArmorTop, SakrGroup.Top, SakrGroup.Bra),
        Outermost(choice, SakrGroup.ArmorBottom, SakrGroup.Pants, SakrGroup.Skirt, SakrGroup.Panty));

    private static int Outermost(KeywordChoice choice, params SakrGroup[] layers)
    {
        foreach (var layer in layers)
            if (choice.HasBase(layer) && choice.Keywords.Where(k => k.Group == layer).Sum(k => Values[k.Name]) is var value && value < Naked) return value;
        return Naked;
    }
}
