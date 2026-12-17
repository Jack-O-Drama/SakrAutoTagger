using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Sakr.Classification;
using Sakr.Export;
using Sakr.Project;
using Sakr.Review;
using Sakr.Words;

public sealed partial class WordsTests
{
    private static T InEnglish<T>(Func<T> read)
    {
        Language.English = true;
        try { return read(); } finally { Language.English = false; }
    }

    private static string Source([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src");

    /// O motor só fala português. Uma frase nova sem tradução apareceria assim no meio da tela em inglês.
    public void EveryPhraseOfTheEngineHasATranslation()
    {
        var missing = new List<string>();
        int seen = 0;
        foreach (string project in new[] { "Sakr.Classification", "Anatomy.GameData", "Anatomy.Formats", "Anatomy.Engine" })
            foreach (string file in Directory.GetFiles(Path.Combine(Source(), project), "*.cs"))
                foreach (string line in File.ReadLines(file).Where(line => !line.TrimStart().StartsWith("//")))
                    foreach (Match match in Literal().Matches(line))
                    {
                        string text = Hole().Replace(match.Groups[1].Value, "X");
                        // Nomes de classe, caminhos e mensagens de programação não são frases para a tela.
                        if (!Portuguese().IsMatch(text) || line.Contains("ArgumentException") || line.Contains("ArgumentOutOfRangeException")) continue;
                        seen++;
                        if (InEnglish(() => Language.Engine(text)) == text) missing.Add($"{Path.GetFileName(file)}: {text}");
                    }
        Check.True(seen > 100, $"o teste precisa achar as frases: {seen}");
        Check.True(missing.Count == 0, "sem tradução: " + string.Join(" | ", missing));
    }

    /// Nas janelas, todo texto passa por {local:L ...}.
    public void NoWindowHasPortugueseOnly()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(Source(), "Sakr.App"), "*.xaml"))
        {
            string text = Comment().Replace(File.ReadAllText(file), "");
            foreach (Match match in Attribute().Matches(text).Where(match => !match.Groups[1].Value.StartsWith("http"))) Check.True(!Portuguese().IsMatch(match.Groups[1].Value), $"{Path.GetFileName(file)}: {match.Groups[1].Value}");
        }
    }

    public void SentencesWithPartsAreTranslated()
    {
        Check.Equal("Calf covered: covers the leg past the knee without reaching the hip", InEnglish(() => Language.Engine("Panturrilha coberta: cobre a perna e passa do joelho, sem chegar ao quadril")), "a parte também é traduzida");
        Check.Equal("Looking for files: 3 of 40 mods", InEnglish(() => Language.Engine("Procurando arquivos: 3 de 40 mods")), "números");
        Check.Equal("File not found.", InEnglish(() => Language.Engine("File not found.")), "frase desconhecida passa como está");
        Check.Equal("Cobre o busto", Language.Engine("Cobre o busto"), "em português nada muda");
    }

    public void EveryKeywordHasItsNameAndMeaning()
    {
        foreach (var keyword in SakrCatalog.All)
        {
            string here = KeywordText.Meaning(keyword), there = InEnglish(() => KeywordText.Meaning(keyword));
            Check.True(there.Length > 10 && here != there && !Portuguese().IsMatch(there), keyword.Name + ": " + there);
        }
        Check.Equal("Pants", InEnglish(() => KeywordText.Group(SakrGroup.Pants)), "grupo");
    }

    /// Quem gera em inglês e quem gera em português podem trocar patches, e cada um tem de ser lido certo.
    public void PatchesAreUnderstoodInEitherLanguage()
    {
        PatchRule[] rules = [new("A.esp", "000001", "Vestido", KeywordChoice.Of(["topFull", "pantsLong"]))];
        foreach (var sakr in new[] { SakrEdition.Original, SakrEdition.Redux })
        {
            string english = InEnglish(() => PatchText.Write("A.esp", rules, sakr, false)), portuguese = PatchText.Write("A.esp", rules, sakr, false);
            Check.True(english.Contains("Made by SAKR Auto Tagger") && english != portuguese, english);
            Check.Equal(sakr.Version, PatchText.MadeFor(english)!.Value, "inglês lido em português");
            Check.Equal(sakr.Version, InEnglish(() => PatchText.MadeFor(portuguese))!.Value, "português lido em inglês");
            Check.Equal("pantsLong,topFull", string.Join(',', PatchText.Read(english, sakr).Single().Keywords.Order()), "as regras não mudam");
        }
    }

    /// Quem já disse "está certo assim" não pode ser perguntado de novo só porque trocou o idioma.
    public void AcceptedContradictionsSurviveTheLanguage()
    {
        Contradictions.Marked Pants(string key, string name) => new(key, key, new(null, new("calca", ["calca"], 900, 80)), [SakrCatalog.Named(name)], true);
        Contradiction Only() => Contradictions.Find([Pants("a", "pantsLong"), Pants("b", "pantsLong"), Pants("c", "pantsShorts")])["c"].Single();
        var (here, there) = (Only(), InEnglish(Only));
        Check.Equal(here.Id, there.Id, "mesma contradição");
        Check.Equal("Pants Long: that is how you left the same pieces in a and b. Here it is Pants Shorts.", there.Text, "texto");
    }

    public void FollowsTheLanguageOfWindows()
    {
        Check.True(!Language.PrefersEnglish("pt"), "português");
        Check.True(Language.PrefersEnglish("en") && Language.PrefersEnglish("ru"), "os outros");
    }

    [GeneratedRegex("\"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex Literal();
    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Hole();
    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();
    [GeneratedRegex("=\"([^\"{][^\"]*)\"")]
    private static partial Regex Attribute();
    /// Acentos ou palavras que só existem em português.
    [GeneratedRegex(@"[áéíóúâêôãõç]|\b(de|da|do|com|sem|para|uma|não|fora|ausente|cobre|mostra|roupa)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Portuguese();
}
