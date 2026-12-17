using Sakr.Classification;

namespace Sakr.Project;

/// <summary>Nomes para a tela, os mesmos da rotulagem. O significado vem do MCM do SAKR 1.1.2.</summary>
public static class KeywordText
{
    public static string Group(SakrGroup group) => Titles[group];

    public static string Name(SakrKeyword keyword) => Texts[keyword.Name].Name;

    public static string Meaning(SakrKeyword keyword) => Texts[keyword.Name].Meaning;

    /// <summary>
    /// Sugestão que a tela mostra como palpite. Calça justa entra sempre: na avaliação do 5.0, nenhuma das 11 sugestões dela na
    /// reserva estava certa (docs/avaliacoes/classificador-5.0.md).
    /// </summary>
    public static bool IsGuess(Suggestion suggestion) => suggestion.Level == EvidenceLevel.Weak || suggestion.Keyword.Name == "pantsTagTight";

    /// <summary>Linha curta para a lista: "Full, Crop top · Calça Long".</summary>
    public static string Summary(SuggestionSet set) => set.Outcome switch
    {
        Outcome.NotApplicable => "Nenhuma keyword",
        Outcome.Undetermined => "Sem sugestão",
        _ => Summary(set.Suggestions.Select(s => s.Keyword)),
    };

    public static string Summary(IEnumerable<SakrKeyword> keywords) => string.Join(" · ", keywords.GroupBy(k => k.Group).OrderBy(g => Order(g.Key))
        .Select(g => $"{Group(g.Key)} {string.Join(", ", g.OrderByDescending(k => k.IsBase).Select(Name))}")) is { Length: > 0 } text ? text : "Nenhuma keyword";

    /// <summary>Troca os nomes internos por nomes da tela: "Avalie topTagSideBoob" vira "Avalie Top Side boob".</summary>
    public static string Readable(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\b[a-z]+[A-Z]\w*",
        match => SakrCatalog.All.FirstOrDefault(k => k.Name == match.Value) is { } keyword ? $"{Group(keyword.Group)} {Name(keyword)}" : match.Value);

    public static IReadOnlyList<SakrGroup> Groups => Shown;

    public static int Order(SakrGroup group) => Array.IndexOf(Shown, group);

    /// De cima para baixo no corpo.
    private static readonly SakrGroup[] Shown = [SakrGroup.Top, SakrGroup.Bra, SakrGroup.ArmorTop, SakrGroup.Skirt, SakrGroup.Pants, SakrGroup.Panty,
        SakrGroup.ArmorBottom, SakrGroup.Stockings, SakrGroup.Shoes];

    private static readonly Dictionary<SakrGroup, string> Titles = new()
    {
        [SakrGroup.Top] = "Top", [SakrGroup.Skirt] = "Saia", [SakrGroup.Pants] = "Calça", [SakrGroup.Bra] = "Sutiã", [SakrGroup.Panty] = "Calcinha",
        [SakrGroup.ArmorTop] = "Armadura de cima", [SakrGroup.ArmorBottom] = "Armadura de baixo", [SakrGroup.Stockings] = "Meia", [SakrGroup.Shoes] = "Salto",
    };

    private static readonly Dictionary<string, (string Name, string Meaning)> Texts = new()
    {
        ["topFull"] = ("Full", "Cobre todo o busto visto de frente: sem decote e sem busto aparecendo por baixo."),
        ["topCleavage"] = ("Cleavage", "Mostra bastante do busto: decote por cima ou pelo meio, ou busto aparecendo por baixo."),
        ["topLowCutCleavage"] = ("Low cut cleavage", "Decote tão baixo que a área entre os mamilos fica toda exposta. Se só aparece busto por baixo, é Cleavage."),
        ["topTagCropTop"] = ("Crop top", "Mostra a barriga, por ser curto ou por estar aberto na frente."),
        ["topTagTankTop"] = ("Tank top", "Sem manga: mostra as axilas e parte dos ombros."),
        ["topTagHalterTop"] = ("Halter top", "Mostra boa parte das costas. Olhe a parte de cima, na altura das escápulas: pele só na cintura é Crop top."),
        ["topTagSideBoob"] = ("Side boob", "Mostra boa parte da lateral do busto."),
        ["topTagTight"] = ("Tight", "Justo: acompanha as curvas e o formato do busto."),
        ["topTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através."),
        ["skirtLong"] = ("Long", "Cobre as pernas inteiras ou quase."),
        ["skirtShort"] = ("Short", "Desce cobrindo uma boa parte das coxas."),
        ["skirtMini"] = ("Mini", "A barra termina logo abaixo do bumbum e deixa quase toda a coxa à mostra."),
        ["skirtMicro"] = ("Micro", "Deixa à mostra a parte de baixo do bumbum e a virilha."),
        ["skirtTagTight"] = ("Tight", "Justa: acompanha as curvas."),
        ["skirtTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através."),
        ["pantsLong"] = ("Long", "Vai até os joelhos ou passa deles."),
        ["pantsShorts"] = ("Shorts", "Mostra boa parte das coxas, mas cobre o bumbum. Na dúvida, olhe a barra por trás: recorte no cós não conta."),
        ["pantsHotPants"] = ("Hot pants", "Tão curta que a barra, vista por trás, mostra a parte de baixo do bumbum, mesmo que só a ponta."),
        ["pantsThong"] = ("Thong", "Em formato de fio: mostra quase todo o bumbum e só cobre a virilha."),
        ["pantsTagTight"] = ("Tight", "Justa: contorna totalmente o formato do bumbum."),
        ["pantsTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através."),
        ["braNormal"] = ("Normal", "Sutiã comum, cobre os seios de forma conservadora."),
        ["braBikini"] = ("Bikini", "Mostra bastante decote e lateral do busto."),
        ["braMicroBikini"] = ("Micro bikini", "Mal cobre os mamilos e mostra todo o resto."),
        ["braTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através."),
        ["pantyNormal"] = ("Normal", "Tradicional: cobre boa parte do bumbum e da frente."),
        ["pantyThong"] = ("Thong", "Mostra boa parte do bumbum, mas cobre bem a frente."),
        ["pantyGString"] = ("G-string", "De cordinha: mostra o bumbum inteiro e mal cobre a virilha."),
        ["pantyTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através."),
        ["armorTopFull"] = ("Full", "Peça de armadura que cobre todo o tronco ou quase."),
        ["armorTopBreast"] = ("Breast", "Peça de armadura que cobre só os seios."),
        ["armorTopLewd"] = ("Lewd", "Peça de armadura que mal cobre os mamilos."),
        ["armorBottomFull"] = ("Full", "Peça de armadura que cobre toda a parte de baixo do corpo ou quase."),
        ["armorBottomButt"] = ("Butt", "Peça de armadura que cobre só o bumbum."),
        ["armorBottomLewd"] = ("Lewd", "Peça de armadura que mal cobre a virilha."),
        ["stockingsLong"] = ("Long", "Meia longa, na altura do joelho ou acima."),
        ["stockingsTagShiny"] = ("Shiny", "Material brilhante, como látex ou couro."),
        ["stockingsTagSheer"] = ("Sheer", "Tecido transparente: dá para ver parcialmente através."),
        ["shoesHighHeels"] = ("High heels", "Salto alto, ainda mais ou menos confortável."),
        ["shoesKillerHeels"] = ("Killer heels", "Salto extremamente alto, em que não dá para andar normalmente."),
    };
}
