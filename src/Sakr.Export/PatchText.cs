using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sakr.Classification;
using Sakr.Review;
using static Sakr.Words.Language;

namespace Sakr.Export;

/// <param name="Plugin">Nome do arquivo do mod, como Roupa.esp.</param>
/// <param name="LocalId">Seis dígitos hexadecimais, sem índice de carga.</param>
public sealed record PatchRule(string Plugin, string LocalId, string Name, KeywordChoice Choice)
{
    public string Key => $"{Plugin}|{LocalId}".ToLowerInvariant();
}

/// <summary>Escreve e lê os INIs de armadura do RobCo Patcher, na mesma forma do udSAKR e do Skimpy Armour Keyword Editor.</summary>
public static partial class PatchText
{
    /// Nas duas línguas, porque um patch pode ser lido por quem usa a outra.
    private static readonly string[] Ours = ["// Gerado pelo SAKR Auto Tagger", "// Made by SAKR Auto Tagger"], ForRedux = ["// Feito para o SAKR Redux", "// For SAKR Redux"];

    /// <summary>Uma regra por roupa, com o nome dela num comentário. Só caracteres simples, porque o RobCo não documenta outra codificação.</summary>
    /// <param name="sakr">De onde saem os códigos das keywords.</param>
    public static string Write(string plugin, IEnumerable<PatchRule> rules, SakrEdition sakr, bool draft)
    {
        var text = new StringBuilder();
        void Line(string line) => text.Append(line).Append("\r\n");
        if (draft) Line(L("// RASCUNHO: o SkimpyArmorKeywordResource.esm nao foi conferido. Nao instale.", "// DRAFT: SkimpyArmorKeywordResource.esm was not checked. Do not install."));
        Line(L("// Skimpy Armor Keyword Resource (SAKR) para RobCo Patcher", "// Skimpy Armor Keyword Resource (SAKR) for RobCo Patcher"));
        Line(L($"{Ours[0]} para {Plain(plugin)}. Toda roupa foi aprovada por uma pessoa.", $"{Ours[1]} for {Plain(plugin)}. Every outfit was approved by a person."));
        Line(sakr.Version == SakrVersion.Redux ? L(ForRedux[0], ForRedux[1]) : L("// Feito para o SAKR original", "// For the original SAKR"));
        foreach (var rule in rules)
        {
            Line("");
            Line($"// \"{Plain(rule.Name)}\": {string.Join(", ", rule.Choice.Names)}");
            Line($"filterByArmors={rule.Plugin}|{rule.LocalId}:keywordsToAdd={string.Join(',', rule.Choice.Names.Select(name => $"{SakrCatalog.Plugin}|{sakr.Id(name)}"))}");
        }
        return text.ToString();
    }

    /// <param name="Keywords">Nomes das keywords do SAKR que a regra acrescenta.</param>
    public sealed record ReadRule(string Key, IReadOnlyList<string> Keywords);

    /// <summary>
    /// Regras que acrescentam keywords do SAKR a roupas escolhidas pelo ID. Regras de outros assuntos são puladas. Aceita
    /// várias roupas na mesma linha e o ID com oito dígitos, porque outros arquivos usam.
    /// </summary>
    /// <param name="sakr">A versão para a qual o arquivo foi feito. Os mesmos códigos querem dizer outra coisa na outra.</param>
    public static IEnumerable<ReadRule> Read(string text, SakrEdition sakr) => Lines(text)
        .Select(line => (line.Armors, Names: line.Keywords.Select(sakr.Name).OfType<string>().Distinct().ToArray())).Where(line => line.Names.Length > 0)
        .SelectMany(line => line.Armors.Select(armor => new ReadRule(armor, line.Names)));

    /// <summary>
    /// Para qual SAKR um arquivo foi feito. Os nossos dizem. Os antigos nossos não diziam e são todos do original. Nos dos
    /// outros, um código que só existe numa das versões decide.
    /// </summary>
    /// <returns>Nulo quando o arquivo serve para as duas leituras ou não tem keyword do SAKR.</returns>
    public static SakrVersion? MadeFor(string text)
    {
        string[] comments = [.. text.Split('\n').Select(line => line.Trim().TrimStart('﻿'))];
        if (comments.Any(line => Ours.Any(start => line.StartsWith(start, StringComparison.Ordinal))))
            return comments.Any(ForRedux.Contains) ? SakrVersion.Redux : SakrVersion.Original;
        string[] used = [.. Lines(text).SelectMany(line => line.Keywords).Distinct()];
        bool original = used.Any(id => SakrEdition.Original.Name(id) is not null && SakrEdition.Redux.Name(id) is null);
        bool redux = used.Any(id => SakrEdition.Redux.Name(id) is not null && SakrEdition.Original.Name(id) is null);
        return original == redux ? null : redux ? SakrVersion.Redux : SakrVersion.Original;
    }

    /// Roupas e códigos de keyword do SAKR de cada regra, sem interpretar os códigos.
    private static IEnumerable<(string[] Armors, string[] Keywords)> Lines(string text)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0 || line[0] is ';' or '/' or '#') continue;
            string[] armors = [], added = [];
            foreach (string part in line.Split(':'))
            {
                int equals = part.IndexOf('=');
                if (equals < 0) continue;
                string[] values = part[(equals + 1)..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (part[..equals].Trim().Equals("filterByArmors", StringComparison.OrdinalIgnoreCase)) armors = values;
                else if (part[..equals].Trim().Equals("keywordsToAdd", StringComparison.OrdinalIgnoreCase)) added = values;
            }
            string[] keywords = [.. added.Select(Reference).OfType<(string Plugin, string Id)>().Where(k => k.Plugin.Equals(SakrCatalog.Plugin, StringComparison.OrdinalIgnoreCase)).Select(k => k.Id)];
            if (keywords.Length > 0) yield return ([.. armors.Select(Reference).OfType<(string Plugin, string Id)>().Select(armor => $"{armor.Plugin}|{armor.Id}".ToLowerInvariant())], keywords);
        }
    }

    private static (string Plugin, string Id)? Reference(string value)
    {
        var match = ReferencePattern().Match(value);
        // Os dois primeiros de oito dígitos são o índice de carga, que muda de um PC para outro.
        return match.Success ? (match.Groups[1].Value.Trim(), match.Groups[2].Value.PadLeft(8, '0')[2..].ToUpperInvariant()) : null;
    }

    [GeneratedRegex(@"^([^|]+)\|\s*(?:0x)?([0-9A-Fa-f]{1,8})$")]
    private static partial Regex ReferencePattern();

    /// Tira acentos e quebras de linha. O que sobrar fora do ASCII vira "?".
    private static string Plain(string text) => new([.. text.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && !char.IsControl(c)).Select(c => c < 128 ? c : '?')]);
}
