using Sakr.Classification;
using static Sakr.Words.Language;

namespace Sakr.Project;

/// <summary>Nomes para a tela, os mesmos da rotulagem. O significado vem do MCM do SAKR 1.1.2.</summary>
public static class KeywordText
{
    public static string Group(SakrGroup group) => L(Titles[group].Portuguese, Titles[group].English);

    /// <summary>O nome que entra no que fica gravado. Não muda com o idioma.</summary>
    public static string Portuguese(SakrGroup group) => Titles[group].Portuguese;

    public static string Name(SakrKeyword keyword) => Texts[keyword.Name].Name;

    public static string Meaning(SakrKeyword keyword) => L(Texts[keyword.Name].Meaning, Texts[keyword.Name].English);

    /// <summary>
    /// Sugestão que a tela mostra como palpite. Calça justa entra sempre: na avaliação do 5.0, nenhuma das 11 sugestões dela na
    /// reserva estava certa (docs/avaliacoes/classificador-5.0.md).
    /// </summary>
    public static bool IsGuess(Suggestion suggestion) => suggestion.Level == EvidenceLevel.Weak || suggestion.Keyword.Name == "pantsTagTight";

    /// <summary>Linha curta para a lista: "Full, Crop top · Calça Long".</summary>
    public static string Summary(SuggestionSet set) => set.Outcome switch
    {
        Outcome.NotApplicable => L("Nenhuma keyword", "No keywords"),
        Outcome.Undetermined => L("Sem sugestão", "No suggestion"),
        _ => Summary(set.Suggestions.Select(s => s.Keyword)),
    };

    public static string Summary(IEnumerable<SakrKeyword> keywords) => string.Join(" · ", keywords.GroupBy(k => k.Group).OrderBy(g => Order(g.Key))
        .Select(g => $"{Group(g.Key)} {string.Join(", ", g.OrderByDescending(k => k.IsBase).Select(Name))}")) is { Length: > 0 } text ? text : L("Nenhuma keyword", "No keywords");

    /// <summary>Troca os nomes internos por nomes da tela: "Avalie topTagSideBoob" vira "Avalie Top Side boob".</summary>
    public static string Readable(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\b[a-z]+[A-Z]\w*",
        match => SakrCatalog.All.FirstOrDefault(k => k.Name == match.Value) is { } keyword ? $"{Group(keyword.Group)} {Name(keyword)}" : match.Value);

    public static IReadOnlyList<SakrGroup> Groups => Shown;

    public static int Order(SakrGroup group) => Array.IndexOf(Shown, group);

    /// De cima para baixo no corpo.
    private static readonly SakrGroup[] Shown = [SakrGroup.Top, SakrGroup.Bra, SakrGroup.ArmorTop, SakrGroup.Skirt, SakrGroup.Pants, SakrGroup.Panty,
        SakrGroup.ArmorBottom, SakrGroup.Stockings, SakrGroup.Shoes];

    private static readonly Dictionary<SakrGroup, (string Portuguese, string English)> Titles = new()
    {
        [SakrGroup.Top] = ("Top", "Top"), [SakrGroup.Skirt] = ("Saia", "Skirt"), [SakrGroup.Pants] = ("Calça", "Pants"), [SakrGroup.Bra] = ("Sutiã", "Bra"), [SakrGroup.Panty] = ("Calcinha", "Panties"),
        [SakrGroup.ArmorTop] = ("Armadura de cima", "Upper armor"), [SakrGroup.ArmorBottom] = ("Armadura de baixo", "Lower armor"), [SakrGroup.Stockings] = ("Meia", "Stockings"), [SakrGroup.Shoes] = ("Salto", "Shoes"),
    };

    private static readonly Dictionary<string, (string Name, string Meaning, string English)> Texts = new()
    {
        ["topFull"] = ("Full", "Cobre todo o busto visto de frente: sem decote e sem busto aparecendo por baixo.", "Covers the whole breasts seen from the front: no cleavage and no underboob."),
        ["topCleavage"] = ("Cleavage", "Mostra bastante do busto: decote por cima ou pelo meio, ou busto aparecendo por baixo.", "Shows a lot of the breasts: cleavage from above or through the middle, or underboob."),
        ["topLowCutCleavage"] = ("Low cut cleavage", "Decote tão baixo que a área entre os mamilos fica toda exposta. Se só aparece busto por baixo, é Cleavage.", "So low cut that the area between the nipples is fully bare. If only underboob shows, it is Cleavage."),
        ["topTagCropTop"] = ("Crop top", "Mostra a barriga, por ser curto ou por estar aberto na frente.", "Shows the belly, because it is short or open at the front."),
        ["topTagTankTop"] = ("Tank top", "Sem manga: mostra as axilas e parte dos ombros.", "Sleeveless: shows the armpits and part of the shoulders."),
        ["topTagHalterTop"] = ("Halter top", "Mostra boa parte das costas. Olhe a parte de cima, na altura das escápulas: pele só na cintura é Crop top.", "Shows a good part of the back. Look at the upper part, around the shoulder blades: bare skin only at the waist is Crop top."),
        ["topTagSideBoob"] = ("Side boob", "Mostra boa parte da lateral do busto.", "Shows a good part of the side of the breasts."),
        ["topTagTight"] = ("Tight", "Justo: acompanha as curvas e o formato do busto.", "Tight: follows the curves and the shape of the breasts."),
        ["topTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através.", "See-through fabric: you can partly see what is under it."),
        ["skirtLong"] = ("Long", "Cobre as pernas inteiras ou quase.", "Covers the legs fully or almost."),
        ["skirtShort"] = ("Short", "Desce cobrindo uma boa parte das coxas.", "Covers a good part of the thighs."),
        ["skirtMini"] = ("Mini", "A barra termina logo abaixo do bumbum e deixa quase toda a coxa à mostra.", "The hem ends just below the butt and leaves almost the whole thigh bare."),
        ["skirtMicro"] = ("Micro", "Deixa à mostra a parte de baixo do bumbum e a virilha.", "Leaves the lower butt and the crotch showing."),
        ["skirtTagTight"] = ("Tight", "Justa: acompanha as curvas.", "Tight: follows the curves."),
        ["skirtTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através.", "See-through fabric: you can partly see what is under it."),
        ["pantsLong"] = ("Long", "Vai até os joelhos ou passa deles.", "Reaches the knees or goes past them."),
        ["pantsShorts"] = ("Shorts", "Mostra boa parte das coxas, mas cobre o bumbum. Na dúvida, olhe a barra por trás: recorte no cós não conta.", "Shows a good part of the thighs but covers the butt. If in doubt, look at the hem from behind: a cut at the waistband does not count."),
        ["pantsHotPants"] = ("Hot pants", "Tão curta que a barra, vista por trás, mostra a parte de baixo do bumbum, mesmo que só a ponta.", "So short that the hem, seen from behind, shows the lower butt, even if just the edge."),
        ["pantsThong"] = ("Thong", "Em formato de fio: mostra quase todo o bumbum e só cobre a virilha.", "String shaped: shows almost the whole butt and only covers the crotch."),
        ["pantsTagTight"] = ("Tight", "Justa: contorna totalmente o formato do bumbum.", "Tight: fully outlines the shape of the butt."),
        ["pantsTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através.", "See-through fabric: you can partly see what is under it."),
        ["braNormal"] = ("Normal", "Sutiã comum, cobre os seios de forma conservadora.", "Ordinary bra that covers the breasts modestly."),
        ["braBikini"] = ("Bikini", "Mostra bastante decote e lateral do busto.", "Shows a lot of cleavage and the side of the breasts."),
        ["braMicroBikini"] = ("Micro bikini", "Mal cobre os mamilos e mostra todo o resto.", "Barely covers the nipples and shows everything else."),
        ["braTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através.", "See-through fabric: you can partly see what is under it."),
        ["pantyNormal"] = ("Normal", "Tradicional: cobre boa parte do bumbum e da frente.", "Traditional: covers a good part of the butt and the front."),
        ["pantyThong"] = ("Thong", "Mostra boa parte do bumbum, mas cobre bem a frente.", "Shows a good part of the butt but covers the front well."),
        ["pantyGString"] = ("G-string", "De cordinha: mostra o bumbum inteiro e mal cobre a virilha.", "A string: shows the whole butt and barely covers the crotch."),
        ["pantyTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através.", "See-through fabric: you can partly see what is under it."),
        ["armorTopFull"] = ("Full", "Peça de armadura que cobre todo o tronco ou quase.", "Armor piece that covers the whole torso or almost."),
        ["armorTopBreast"] = ("Breast", "Peça de armadura que cobre só os seios.", "Armor piece that covers only the breasts."),
        ["armorTopLewd"] = ("Lewd", "Peça de armadura que mal cobre os mamilos.", "Armor piece that barely covers the nipples."),
        ["armorBottomFull"] = ("Full", "Peça de armadura que cobre toda a parte de baixo do corpo ou quase.", "Armor piece that covers the whole lower body or almost."),
        ["armorBottomButt"] = ("Butt", "Peça de armadura que cobre só o bumbum.", "Armor piece that covers only the butt."),
        ["armorBottomLewd"] = ("Lewd", "Peça de armadura que mal cobre a virilha.", "Armor piece that barely covers the crotch."),
        ["stockingsLong"] = ("Long", "Meia longa, na altura do joelho ou acima.", "Long stockings, at knee height or above."),
        ["stockingsTagShiny"] = ("Shiny", "Material brilhante, como látex ou couro.", "Shiny material, such as latex or leather."),
        ["stockingsTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através.", "See-through fabric: you can partly see what is under it."),
        ["shoesHighHeels"] = ("High heels", "Salto alto, ainda mais ou menos confortável.", "High heels, still more or less comfortable."),
        ["shoesKillerHeels"] = ("Killer heels", "Salto extremamente alto, em que não dá para andar normalmente.", "Extremely high heels that make normal walking impossible."),
    };
}
