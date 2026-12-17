using System.Globalization;
using System.Text.RegularExpressions;

namespace Sakr.Words;

/// <summary>
/// O idioma do programa. Cada texto traz as duas versões no lugar em que é usado, então não existe texto sem tradução. A escolha é
/// feita antes de abrir as janelas.
/// </summary>
public static class Language
{
    /// <summary>Falso é português, o idioma em que o programa é escrito.</summary>
    public static bool English { get; set; }

    /// <summary>Português para quem usa o Windows em português, inglês para os outros.</summary>
    /// <param name="windows">As duas letras do idioma, como pt.</param>
    public static bool PrefersEnglish(string windows) => windows != "pt";

    public static string L(string portuguese, string english) => English ? english : portuguese;

    /// <summary>"dia 17/12 às 14:30". Em inglês o mês vai por extenso, porque 12/01 se lê de dois jeitos.</summary>
    public static string Moment(DateTime time) => English ? time.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture) : time.ToString("dd/MM 'às' HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// Traduz as frases do motor e do classificador, que só falam português e ficam guardadas assim nos resultados. Uma frase
    /// desconhecida passa como está.
    /// </summary>
    public static string Engine(string text)
    {
        if (!English || text.Length == 0) return text;
        if (EngineText.Whole.TryGetValue(text, out var known)) return known;
        foreach (var (pattern, english) in Patterns.Value)
            if (pattern.Match(text) is { Success: true } match) return string.Format(CultureInfo.InvariantCulture, english, [.. match.Groups.Values.Skip(1).Select(group => Engine(group.Value))]);
        return text;
    }

    /// As frases com {0} viram padrões. As mais compridas vêm primeiro, por serem as mais específicas.
    private static readonly Lazy<(Regex Pattern, string English)[]> Patterns = new(() => [.. EngineText.WithParts.OrderByDescending(pair => pair.Key.Length)
        .Select(pair => (new Regex("^" + Regex.Replace(Regex.Escape(pair.Key), @"\\\{\d\}", "(.*?)") + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant), pair.Value))]);
}
