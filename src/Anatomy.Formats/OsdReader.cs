using System.Buffers.Binary;
using System.Text;
using Anatomy.Contracts;

namespace Anatomy.Formats;

/// <summary>Um slider do BodySlide: quanto cada vértice anda com ele em 100%.</summary>
public sealed record SliderShape(ushort[] Vertices, Vec3[] Moves);

/// <summary>Lê os sliders guardados num OSD do BodySlide. Só lê.</summary>
public static class OsdReader
{
    /// <exception cref="InvalidDataException">O arquivo não é um OSD ou está cortado.</exception>
    public static IReadOnlyDictionary<string, SliderShape> Read(byte[] bytes)
    {
        var rest = bytes.AsSpan();
        if (rest.Length < 12 || !rest[..4].SequenceEqual("\0DSO"u8)) throw new InvalidDataException("O arquivo não é um OSD do BodySlide.");
        int count = BinaryPrimitives.ReadInt32LittleEndian(rest[8..]);
        rest = rest[12..];
        var sliders = new Dictionary<string, SliderShape>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (int s = 0; s < count; s++)
            {
                int length = rest[0];
                string name = Encoding.UTF8.GetString(rest.Slice(1, length));
                rest = rest[(1 + length)..];
                int moved = BinaryPrimitives.ReadUInt16LittleEndian(rest);
                rest = rest[2..];
                var vertices = new ushort[moved];
                var moves = new Vec3[moved];
                for (int i = 0; i < moved; i++, rest = rest[14..])
                {
                    vertices[i] = BinaryPrimitives.ReadUInt16LittleEndian(rest);
                    moves[i] = new(BinaryPrimitives.ReadSingleLittleEndian(rest[2..]), BinaryPrimitives.ReadSingleLittleEndian(rest[6..]), BinaryPrimitives.ReadSingleLittleEndian(rest[10..]));
                }
                sliders[name] = new(vertices, moves);
            }
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { throw new InvalidDataException("O OSD do BodySlide está cortado.", e); }
        return sliders;
    }
}
