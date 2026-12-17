using System.Text.Json;
using static Sakr.Words.Language;

namespace Sakr.Review;

/// <param name="Code">Código da roupa no pacote.</param>
public sealed record ImportedLabel(string Code, KeywordChoice Choice, DateTimeOffset Time);

/// <param name="Doubtful">Roupas com "?" em alguma keyword. Entram como corrigidas, e não como aprovadas.</param>
/// <param name="Skipped">Roupas marcadas como quebradas ou com marcações que o SAKR não entenderia.</param>
public sealed record LabelFile(IReadOnlyList<ImportedLabel> Labels, IReadOnlySet<string> Doubtful, int Skipped)
{
    /// <summary>Lê o arquivo baixado pela tela de rotulagem. As roupas repetidas, com "#" no código, serviam só para medir consistência.</summary>
    /// <exception cref="InvalidDataException">Não é um arquivo da tela de rotulagem.</exception>
    public static LabelFile Read(byte[] file)
    {
        try
        {
            using var document = JsonDocument.Parse(file);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("formato", out var format) || format.GetString() != "rotulos-sakr-1") throw new InvalidDataException();
            var labels = new List<ImportedLabel>();
            var doubtful = new HashSet<string>();
            int skipped = 0;
            foreach (var answer in root.GetProperty("respostas").EnumerateObject().Where(answer => !answer.Name.Contains('#')))
            {
                string[] names = [.. answer.Value.GetProperty("sim").EnumerateArray().Select(name => name.GetString() ?? "")];
                // Vazio sem "nenhuma keyword" é resposta esquecida, e não roupa sem keyword.
                if (answer.Value.GetProperty("quebrada").GetBoolean() || names.Length == 0 && !answer.Value.GetProperty("nenhuma").GetBoolean()) { skipped++; continue; }
                try { labels.Add(new(answer.Name, KeywordChoice.Of(names), answer.Value.GetProperty("em").GetDateTimeOffset())); }
                catch (ArgumentException) { skipped++; continue; }
                if (answer.Value.GetProperty("duvida").GetArrayLength() > 0) doubtful.Add(answer.Name);
            }
            return new(labels, doubtful, skipped);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException(L("Esse arquivo não é um progresso da tela de rotulagem. Escolha o .json baixado por ela, com nome começado em “rotulos-”.", "That file is not a progress file from the labeling page. Choose the .json it downloaded, with a name starting with “rotulos-”."));
        }
    }
}
