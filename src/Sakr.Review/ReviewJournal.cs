using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sakr.Review;

public enum ReviewStatus
{
    /// <summary>Mudada por uma pessoa, mas ainda não liberada.</summary>
    Edited,
    /// <summary>Conferida por uma pessoa e liberada para exportar.</summary>
    Approved,
    /// <summary>Voltou para a sugestão do gerador, como se ninguém tivesse mexido.</summary>
    Reopened,
}

/// <param name="Garment">Plugin e ID local, sem índice de carga. Não muda quando a ordem dos mods muda.</param>
/// <param name="Fingerprint">O que a pessoa viu. Se a roupa mudar depois, a decisão pede nova conferência.</param>
/// <param name="Suggested">O que o gerador sugeria na hora, para comparar depois.</param>
/// <param name="Source">De onde veio, quando não foi um clique na tela.</param>
public sealed record Decision(string Garment, ReviewStatus Status, KeywordChoice Choice, string Fingerprint, IReadOnlyList<string> Suggested, DateTimeOffset Time, string? Source = null);

/// <summary>
/// Decisões humanas, num arquivo que só cresce: uma linha por acontecimento, inclusive o desfazer. Nada é apagado, então
/// reanalisar, atualizar o programa ou perder a energia no meio não leva uma decisão embora. O arquivo fica preso enquanto
/// o programa está aberto, para duas janelas não escreverem juntas.
/// </summary>
public sealed class ReviewJournal : IDisposable
{
    private enum Kind { Decide, Undo, Redo }

    private sealed record Line(Kind Kind, long Action, DateTimeOffset Time, Item[]? Decisions = null);
    private sealed record Item(string Garment, ReviewStatus Status, string[] Keywords, string Fingerprint, string[] Suggested, string? Source);

    private static readonly JsonSerializerOptions Format = new()
    {
        Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly FileStream _file;
    private readonly Dictionary<long, IReadOnlyList<Decision>> _actions = [];
    /// As ações que valem, da mais antiga para a mais nova, e as desfeitas que ainda podem voltar.
    private readonly List<long> _done = [], _undone = [];
    private readonly Dictionary<string, Decision> _current = [];
    private long _last;

    /// <summary>Linhas que não deu para ler. Uma no fim é normal depois de uma queda de energia.</summary>
    public int Unreadable { get; private set; }
    public bool CanUndo => _done.Count > 0;
    public bool CanRedo => _undone.Count > 0;
    public IReadOnlyCollection<Decision> Current => _current.Values;

    /// <exception cref="IOException">O arquivo está aberto em outra janela do programa ou a pasta não aceita gravação.</exception>
    public ReviewJournal(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _file = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        try
        {
            var bytes = new byte[_file.Length];
            _file.ReadExactly(bytes);
            foreach (string text in Encoding.UTF8.GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try { Apply(JsonSerializer.Deserialize<Line>(text, Format) ?? throw new JsonException()); }
                catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException) { Unreadable++; }
            }
            // Uma linha cortada ao meio não pode grudar na próxima.
            if (bytes.Length > 0 && bytes[^1] != (byte)'\n') { _file.WriteByte((byte)'\n'); _file.Flush(true); }
        }
        catch { _file.Dispose(); throw; }
    }

    public Decision? Find(string garment) => _current.GetValueOrDefault(garment);

    /// <summary>Registra uma ação. Uma importação inteira é uma ação só, e um desfazer a leva de volta.</summary>
    /// <exception cref="IOException">Não deu para gravar. Nada mudou.</exception>
    public void Record(params IReadOnlyList<Decision> decisions)
    {
        if (decisions.Count == 0) return;
        Write(new(Kind.Decide, _last + 1, DateTimeOffset.Now,
            [.. decisions.Select(d => new Item(d.Garment, d.Status, [.. d.Choice.Names], d.Fingerprint, [.. d.Suggested], d.Source))]));
    }

    /// <returns>As roupas que mudaram.</returns>
    public IReadOnlyList<string> Undo() => Reverse(Kind.Undo, _done);

    /// <summary>Refaz o que foi desfeito. Uma decisão nova descarta essa possibilidade.</summary>
    public IReadOnlyList<string> Redo() => Reverse(Kind.Redo, _undone);

    private IReadOnlyList<string> Reverse(Kind kind, List<long> from)
    {
        if (from.Count == 0) return [];
        long action = from[^1];
        Write(new(kind, action, DateTimeOffset.Now));
        return [.. _actions[action].Select(decision => decision.Garment)];
    }

    private void Write(Line line)
    {
        // Em disco antes de valer na tela.
        long end = _file.Length;
        try
        {
            _file.Position = end;
            _file.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(line, Format) + "\n"));
            _file.Flush(true);
        }
        catch (IOException)
        {
            try { _file.SetLength(end); } catch (IOException) { }
            throw;
        }
        Apply(line);
    }

    private void Apply(Line line)
    {
        switch (line.Kind)
        {
            case Kind.Decide:
                var decisions = (line.Decisions ?? throw new JsonException()).Select(item =>
                    new Decision(item.Garment, item.Status, KeywordChoice.Of(item.Keywords), item.Fingerprint, item.Suggested, line.Time, item.Source)).ToArray();
                if (!_actions.TryAdd(line.Action, decisions)) throw new JsonException();
                _done.Add(line.Action);
                _undone.Clear();
                _last = Math.Max(_last, line.Action);
                foreach (var decision in decisions) _current[decision.Garment] = decision;
                break;
            case Kind.Undo:
                if (!_done.Remove(line.Action)) throw new JsonException();
                _undone.Add(line.Action);
                foreach (string garment in _actions[line.Action].Select(d => d.Garment).Distinct())
                {
                    var previous = _done.AsEnumerable().Reverse().SelectMany(action => _actions[action].Reverse()).FirstOrDefault(d => d.Garment == garment);
                    if (previous is null) _current.Remove(garment); else _current[garment] = previous;
                }
                break;
            case Kind.Redo:
                if (!_undone.Remove(line.Action)) throw new JsonException();
                _done.Add(line.Action);
                foreach (var decision in _actions[line.Action]) _current[decision.Garment] = decision;
                break;
        }
    }

    public void Dispose() => _file.Dispose();
}
