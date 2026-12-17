using System.Buffers.Binary;
using System.Text;
using static Sakr.Words.Language;

namespace Sakr.Export;

/// <summary>
/// O mínimo de um plugin do Fallout 4 para conferir se um registro existe: cabeçalhos dos registros de um tipo e, quando
/// pedido, o EditorID. Não escreve nada.
/// </summary>
/// <param name="IsLight">Plugin leve (ESL): só aceita IDs até FFF.</param>
/// <param name="Own">IDs locais dos registros criados por este plugin, e não dos que ele altera em outro.</param>
public sealed record PluginFile(bool IsLight, IReadOnlySet<uint> Own)
{
    private const int HeaderSize = 24;
    private const uint LightFlag = 0x200, CompressedFlag = 0x40000;

    /// <param name="type">Quatro letras do tipo, como ARMO.</param>
    /// <exception cref="InvalidDataException">O arquivo não é um plugin ou está cortado.</exception>
    public static PluginFile Read(string path, string type)
    {
        var own = new HashSet<uint>();
        uint flags = Walk(path, type, (id, _) => own.Add(id), false);
        return new((flags & LightFlag) != 0 || path.EndsWith(".esl", StringComparison.OrdinalIgnoreCase), own);
    }

    /// <summary>EditorID e ID local dos registros de um tipo criados por este plugin.</summary>
    /// <exception cref="InvalidDataException">O arquivo não é um plugin ou está cortado.</exception>
    public static IReadOnlyDictionary<string, uint> Names(string path, string type)
    {
        var names = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        Walk(path, type, (id, fields) =>
        {
            if (Field(fields, "EDID"u8) is { Length: > 1 } name) names[Encoding.ASCII.GetString(name[..^1])] = id;
        }, true);
        return names;
    }

    private delegate void Visit(uint id, ReadOnlySpan<byte> fields);

    /// <returns>As marcas do cabeçalho do plugin.</returns>
    private static uint Walk(string path, string type, Visit visit, bool withFields)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Span<byte> header = stackalloc byte[HeaderSize];
        try
        {
            file.ReadExactly(header);
            if (!header[..4].SequenceEqual("TES4"u8)) throw new InvalidDataException(L("O arquivo não é um plugin do jogo.", "The file is not a game plugin."));
            uint size = U32(header[4..]), flags = U32(header[8..]);
            if ((flags & CompressedFlag) != 0 || size > 1 << 24) throw new InvalidDataException(L("Cabeçalho de plugin fora do esperado.", "Unexpected plugin header."));
            var info = new byte[size];
            file.ReadExactly(info);
            int masters = Count(info, "MAST"u8);

            byte[] wanted = Encoding.ASCII.GetBytes(type);
            while (file.Position < file.Length)
            {
                file.ReadExactly(header);
                if (!header[..4].SequenceEqual("GRUP"u8)) throw new InvalidDataException(L("Grupo fora do esperado no plugin.", "Unexpected group in the plugin."));
                // O tamanho de um grupo inclui o próprio cabeçalho. O de um registro, não.
                long end = file.Position - HeaderSize + U32(header[4..]);
                if (end < file.Position || end > file.Length) throw new InvalidDataException(L("O plugin está cortado.", "The plugin is truncated."));
                if (header.Slice(8, 4).SequenceEqual(wanted))
                    while (file.Position < end)
                    {
                        file.ReadExactly(header);
                        uint id = U32(header[12..]);
                        long next = file.Position + U32(header[4..]);
                        // Plugins editados por fora trazem índices maiores que a quantidade de mestres. O jogo os trata como do próprio plugin.
                        if (header[..4].SequenceEqual(wanted) && id >> 24 >= masters)
                        {
                            byte[] fields = [];
                            if (withFields && next <= end && (U32(header[8..]) & CompressedFlag) == 0) file.ReadExactly(fields = new byte[next - file.Position]);
                            visit(id & 0xFFFFFF, fields);
                        }
                        file.Position = next;
                    }
                file.Position = end;
            }
            return flags;
        }
        catch (EndOfStreamException) { throw new InvalidDataException(L("O plugin está cortado.", "The plugin is truncated.")); }
    }

    private static ReadOnlySpan<byte> Field(ReadOnlySpan<byte> fields, ReadOnlySpan<byte> name)
    {
        while (fields.Length >= 6)
        {
            int size = BinaryPrimitives.ReadUInt16LittleEndian(fields[4..]);
            if (6 + size > fields.Length) break;
            if (fields[..4].SequenceEqual(name)) return fields.Slice(6, size);
            fields = fields[(6 + size)..];
        }
        return default;
    }

    private static int Count(ReadOnlySpan<byte> fields, ReadOnlySpan<byte> name)
    {
        int count = 0;
        while (fields.Length >= 6)
        {
            int size = BinaryPrimitives.ReadUInt16LittleEndian(fields[4..]);
            if (fields[..4].SequenceEqual(name)) count++;
            if (6 + size > fields.Length) break;
            fields = fields[(6 + size)..];
        }
        return count;
    }

    private static uint U32(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32LittleEndian(bytes);
}
