using System.Buffers.Binary;
using System.Numerics;

namespace Anatomy.Formats;

/// <param name="Bgra">Azul, verde, vermelho e alfa, linha a linha.</param>
public sealed record ColorImage(int Width, int Height, byte[] Bgra);

/// <summary>
/// Lê a cor de uma textura do jogo sem programa externo nem placa de vídeo. Usa a redução já guardada no arquivo que cabe no
/// limite, porque para mostrar a roupa na tela a textura inteira seria desperdício.
/// </summary>
public static class DdsColorReader
{
    private enum Kind { Bc1, Bc2, Bc3, Bc7, Masks, Gray }
    private readonly record struct Layout(Kind Kind, int Bits = 0, uint Red = 0, uint Green = 0, uint Blue = 0, uint Alpha = 0);

    /// <param name="limit">Maior lado da imagem devolvida.</param>
    public static ColorImage Read(ReadOnlySpan<byte> dds, int limit = 1024)
    {
        if (dds.Length < 128 || !dds[..4].SequenceEqual("DDS "u8) || U32(dds, 4) != 124) throw new InvalidDataException("Cabeçalho DDS inválido ou truncado.");
        uint height = U32(dds, 12), width = U32(dds, 16);
        if (width is 0 or > 16384 || height is 0 or > 16384) throw new InvalidDataException("Dimensões DDS fora dos limites.");
        if ((U32(dds, 112) & 0x200200) != 0) throw new InvalidDataException("DDS cúbico ou volumétrico não é uma textura de roupa.");
        int start = 128;
        uint flags = U32(dds, 80);
        Layout layout;
        if ((flags & 4) != 0)
        {
            var code = dds.Slice(84, 4);
            if (code.SequenceEqual("DX10"u8))
            {
                if (dds.Length < 148) throw new InvalidDataException("Cabeçalho DX10 truncado.");
                layout = FromDxgi(U32(dds, 128));
                start = 148;
            }
            else if (code.SequenceEqual("DXT1"u8)) layout = new(Kind.Bc1);
            else if (code.SequenceEqual("DXT2"u8) || code.SequenceEqual("DXT3"u8)) layout = new(Kind.Bc2);
            else if (code.SequenceEqual("DXT4"u8) || code.SequenceEqual("DXT5"u8)) layout = new(Kind.Bc3);
            else throw new InvalidDataException("Compressão DDS sem leitor de cor.");
        }
        else
        {
            int bits = (int)Math.Min(U32(dds, 88), 64);
            if (bits is not (8 or 16 or 24 or 32)) throw new InvalidDataException("Tamanho de pixel DDS não suportado.");
            uint alpha = (flags & 1) != 0 ? U32(dds, 104) : 0;
            layout = (flags & 0x40) != 0 ? new(Kind.Masks, bits, U32(dds, 92), U32(dds, 96), U32(dds, 100), alpha)
                : (flags & 0x20000) != 0 ? new(Kind.Gray, bits, U32(dds, 92), 0, 0, alpha) : throw new InvalidDataException("DDS sem canais de cor.");
        }

        var data = dds[start..];
        int w = (int)width, h = (int)height, levels = (int)Math.Clamp(U32(dds, 28), 1, 15);
        for (int level = 1; level < levels && Math.Max(w, h) > limit; level++)
        {
            long size = Size(layout, w, h);
            int smallerWidth = Math.Max(1, w / 2), smallerHeight = Math.Max(1, h / 2);
            // Arquivo que promete reduções e não as traz: fica com a maior e reduz aqui.
            if (size + Size(layout, smallerWidth, smallerHeight) > data.Length) break;
            data = data[(int)size..];
            (w, h) = (smallerWidth, smallerHeight);
        }
        if (Size(layout, w, h) > data.Length) throw new InvalidDataException("Pixels DDS truncados.");
        var image = new ColorImage(w, h, layout.Kind is Kind.Masks or Kind.Gray ? Plain(data, layout, w, h) : Blocks(data, layout.Kind, w, h));
        while (Math.Max(image.Width, image.Height) > limit) image = Half(image);
        return image;
    }

    /// <summary>Aplica a paleta do Fallout 4: o verde da textura escolhe a coluna e o índice de remapeamento escolhe a linha.</summary>
    public static ColorImage Palette(ColorImage image, ColorImage palette, float row)
    {
        double y = Math.Clamp(row * palette.Height - .5, 0, palette.Height - 1);
        int y0 = (int)y, y1 = Math.Min(y0 + 1, palette.Height - 1);
        // Só há 256 verdes possíveis.
        var ramp = new byte[256 * 3];
        for (int green = 0; green < 256; green++)
        {
            double x = Math.Clamp(green / 255d * palette.Width - .5, 0, palette.Width - 1);
            int x0 = (int)x, x1 = Math.Min(x0 + 1, palette.Width - 1);
            for (int c = 0; c < 3; c++)
            {
                double At(int px, int py) => palette.Bgra[4 * (py * palette.Width + px) + c];
                double above = At(x0, y0) * (1 - (x - x0)) + At(x1, y0) * (x - x0), below = At(x0, y1) * (1 - (x - x0)) + At(x1, y1) * (x - x0);
                ramp[3 * green + c] = (byte)Math.Round(above * (1 - (y - y0)) + below * (y - y0));
            }
        }
        var result = new byte[image.Bgra.Length];
        for (int i = 0; i < result.Length; i += 4)
        {
            ramp.AsSpan(3 * image.Bgra[i + 1], 3).CopyTo(result.AsSpan(i));
            result[i + 3] = image.Bgra[i + 3];
        }
        return image with { Bgra = result };
    }

    private static long Size(Layout layout, int w, int h) => layout.Kind is Kind.Masks or Kind.Gray
        ? (long)w * h * (layout.Bits / 8) : (long)((w + 3) / 4) * ((h + 3) / 4) * (layout.Kind == Kind.Bc1 ? 8 : 16);

    private static Layout FromDxgi(uint format) => format switch
    {
        70 or 71 or 72 => new(Kind.Bc1),
        73 or 74 or 75 => new(Kind.Bc2),
        76 or 77 or 78 => new(Kind.Bc3),
        97 or 98 or 99 => new(Kind.Bc7),
        27 or 28 or 29 => new(Kind.Masks, 32, 0xff, 0xff00, 0xff0000, 0xff000000),
        87 or 90 or 91 => new(Kind.Masks, 32, 0xff0000, 0xff00, 0xff, 0xff000000),
        88 or 92 or 93 => new(Kind.Masks, 32, 0xff0000, 0xff00, 0xff),
        85 => new(Kind.Masks, 16, 0xf800, 0x7e0, 0x1f),
        86 => new(Kind.Masks, 16, 0x7c00, 0x3e0, 0x1f, 0x8000),
        61 => new(Kind.Gray, 8, 0xff),
        _ => throw new InvalidDataException($"Formato de textura {format} sem leitor de cor."),
    };

    private static byte[] Plain(ReadOnlySpan<byte> data, Layout layout, int w, int h)
    {
        int step = layout.Bits / 8;
        var output = new byte[w * h * 4];
        static byte Channel(uint pixel, uint mask, byte missing)
        {
            if (mask == 0) return missing;
            int shift = BitOperations.TrailingZeroCount(mask);
            uint max = mask >> shift;
            return (byte)((((pixel & mask) >> shift) * 255UL + max / 2) / max);
        }
        for (int i = 0; i < w * h; i++)
        {
            uint pixel = 0;
            for (int b = 0; b < step; b++) pixel |= (uint)data[i * step + b] << (8 * b);
            byte red = Channel(pixel, layout.Red, 0);
            output[4 * i + 2] = red;
            output[4 * i + 1] = layout.Kind == Kind.Gray ? red : Channel(pixel, layout.Green, 0);
            output[4 * i] = layout.Kind == Kind.Gray ? red : Channel(pixel, layout.Blue, 0);
            output[4 * i + 3] = Channel(pixel, layout.Alpha, 255);
        }
        return output;
    }

    private static byte[] Blocks(ReadOnlySpan<byte> data, Kind kind, int w, int h)
    {
        var output = new byte[w * h * 4];
        int size = kind == Kind.Bc1 ? 8 : 16, columns = (w + 3) / 4, rows = (h + 3) / 4;
        Span<byte> block = stackalloc byte[64];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                var input = data.Slice((y * columns + x) * size, size);
                if (kind == Kind.Bc7) Bc7Color.Decode(input, block);
                else
                {
                    Bc1(kind == Kind.Bc1 ? input : input[8..], block, kind == Kind.Bc1);
                    if (kind == Kind.Bc2) for (int i = 0; i < 16; i++) block[4 * i + 3] = (byte)(((input[i / 2] >> (i % 2 * 4)) & 15) * 17);
                    if (kind == Kind.Bc3) Bc3Alpha(input, block);
                }
                int copy = Math.Min(4, w - 4 * x);
                for (int row = 0; row < 4 && 4 * y + row < h; row++)
                    block.Slice(16 * row, 4 * copy).CopyTo(output.AsSpan(4 * ((4 * y + row) * w + 4 * x)));
            }
        return output;
    }

    private static void Bc1(ReadOnlySpan<byte> input, Span<byte> block, bool allowTransparent)
    {
        uint first = BinaryPrimitives.ReadUInt16LittleEndian(input), second = BinaryPrimitives.ReadUInt16LittleEndian(input[2..]), indices = U32(input, 4);
        Span<byte> table = stackalloc byte[16];
        Expand(first, table);
        Expand(second, table[4..]);
        bool four = first > second || !allowTransparent;
        for (int c = 0; c < 3; c++)
        {
            table[8 + c] = (byte)(four ? (2 * table[c] + table[4 + c]) / 3 : (table[c] + table[4 + c]) / 2);
            table[12 + c] = (byte)(four ? (table[c] + 2 * table[4 + c]) / 3 : 0);
        }
        (table[11], table[15]) = (255, (byte)(four ? 255 : 0));
        for (int i = 0; i < 16; i++) table.Slice((int)(indices >> (2 * i) & 3) * 4, 4).CopyTo(block[(4 * i)..]);

        static void Expand(uint color, Span<byte> output)
        {
            uint r = color >> 11, g = color >> 5 & 63, b = color & 31;
            (output[0], output[1], output[2], output[3]) = ((byte)(b << 3 | b >> 2), (byte)(g << 2 | g >> 4), (byte)(r << 3 | r >> 2), 255);
        }
    }

    private static void Bc3Alpha(ReadOnlySpan<byte> input, Span<byte> block)
    {
        Span<byte> table = stackalloc byte[8];
        (table[0], table[1]) = (input[0], input[1]);
        if (table[0] > table[1]) for (int i = 1; i <= 6; i++) table[i + 1] = (byte)(((7 - i) * table[0] + i * table[1]) / 7);
        else
        {
            for (int i = 1; i <= 4; i++) table[i + 1] = (byte)(((5 - i) * table[0] + i * table[1]) / 5);
            (table[6], table[7]) = (0, 255);
        }
        ulong indices = U32(input, 2) | (ulong)BinaryPrimitives.ReadUInt16LittleEndian(input[6..]) << 32;
        for (int i = 0; i < 16; i++) block[4 * i + 3] = table[(int)(indices >> (3 * i) & 7)];
    }

    private static ColorImage Half(ColorImage image)
    {
        int w = Math.Max(1, image.Width / 2), h = Math.Max(1, image.Height / 2);
        var output = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int left = Math.Min(2 * x, image.Width - 1), right = Math.Min(2 * x + 1, image.Width - 1);
                int top = Math.Min(2 * y, image.Height - 1) * image.Width, bottom = Math.Min(2 * y + 1, image.Height - 1) * image.Width;
                for (int c = 0; c < 4; c++)
                    output[4 * (y * w + x) + c] = (byte)((image.Bgra[4 * (top + left) + c] + image.Bgra[4 * (top + right) + c] + image.Bgra[4 * (bottom + left) + c] + image.Bgra[4 * (bottom + right) + c] + 2) / 4);
            }
        return new(w, h, output);
    }

    private static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
}

/// <summary>Blocos BC7 com cor e alfa, nos oito modos do formato.</summary>
internal static class Bc7Color
{
    /// Regiões, bits de partição, de rotação e de seleção, bits de cor, de alfa, bit extra por ponta, bit extra por região, bits dos dois índices.
    private readonly record struct Mode(int Subsets, int Partition, int Rotation, int Selection, int Color, int Alpha, int EndBit, int SharedBit, int Index, int Second);
    private static readonly Mode[] Modes =
    [
        new(3, 4, 0, 0, 4, 0, 1, 0, 3, 0), new(2, 6, 0, 0, 6, 0, 0, 1, 3, 0), new(3, 6, 0, 0, 5, 0, 0, 0, 2, 0), new(2, 6, 0, 0, 7, 0, 1, 0, 2, 0),
        new(1, 0, 2, 1, 5, 6, 0, 0, 2, 3), new(1, 0, 2, 0, 7, 8, 0, 0, 2, 2), new(1, 0, 0, 0, 7, 7, 1, 0, 4, 0), new(2, 6, 0, 0, 5, 5, 1, 0, 2, 0),
    ];

    /// Dois bits por pixel.
    private static readonly uint[] Three =
    [
        0xaa685050, 0x6a5a5040, 0x5a5a4200, 0x5450a0a8, 0xa5a50000, 0xa0a05050, 0x5555a0a0, 0x5a5a5050, 0xaa550000, 0xaa555500, 0xaaaa5500, 0x90909090, 0x94949494, 0xa4a4a4a4, 0xa9a59450, 0x2a0a4250,
        0xa5945040, 0x0a425054, 0xa5a5a500, 0x55a0a0a0, 0xa8a85454, 0x6a6a4040, 0xa4a45000, 0x1a1a0500, 0x0050a4a4, 0xaaa59090, 0x14696914, 0x69691400, 0xa08585a0, 0xaa821414, 0x50a4a450, 0x6a5a0200,
        0xa9a58000, 0x5090a0a8, 0xa8a09050, 0x24242424, 0x00aa5500, 0x24924924, 0x24499224, 0x50a50a50, 0x500aa550, 0xaaaa4444, 0x66660000, 0xa5a0a5a0, 0x50a050a0, 0x69286928, 0x44aaaa44, 0x66666600,
        0xaa444444, 0x54a854a8, 0x95809580, 0x96969600, 0xa85454a8, 0x80959580, 0xaa141414, 0x96960000, 0xaaaa1414, 0xa05050a0, 0xa0a5a5a0, 0x96000000, 0x40804080, 0xa9a8a9a8, 0xaaaaaa44, 0x2a4a5254,
    ];
    private static readonly byte[] SecondAnchor =
    [
        3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
        8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
    ];
    private static readonly byte[] ThirdAnchor =
    [
        15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
        15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
    ];

    /// <param name="output">16 pixels em azul, verde, vermelho e alfa.</param>
    public static void Decode(ReadOnlySpan<byte> input, Span<byte> output)
    {
        // Bloco reservado: o formato manda devolver preto transparente.
        if (input[0] == 0) { output.Clear(); return; }
        int number = BitOperations.TrailingZeroCount((uint)input[0]), bit = number + 1;
        var mode = Modes[number];
        var low = BinaryPrimitives.ReadUInt64LittleEndian(input);
        var high = BinaryPrimitives.ReadUInt64LittleEndian(input[8..]);
        int Take(int count)
        {
            if (count == 0) return 0;
            ulong value = bit >= 64 ? high >> (bit - 64) : bit == 0 ? low : low >> bit | high << (64 - bit);
            bit += count;
            return (int)(value & (1UL << count) - 1);
        }

        int partition = Take(mode.Partition), rotation = Take(mode.Rotation), selection = Take(mode.Selection), ends = mode.Subsets * 2;
        Span<int> points = stackalloc int[6 * 4];
        for (int c = 0; c < 3; c++) for (int e = 0; e < ends; e++) points[4 * e + c] = Take(mode.Color);
        for (int e = 0; e < ends; e++) points[4 * e + 3] = mode.Alpha > 0 ? Take(mode.Alpha) : 255;
        int color = mode.Color, alpha = mode.Alpha;
        if (mode.EndBit + mode.SharedBit > 0)
        {
            int shared = 0;
            for (int e = 0; e < ends; e++)
            {
                if (mode.EndBit > 0 || e % 2 == 0) shared = Take(1);
                for (int c = 0; c < (alpha > 0 ? 4 : 3); c++) points[4 * e + c] = points[4 * e + c] << 1 | shared;
            }
            color++;
            if (alpha > 0) alpha++;
        }
        for (int e = 0; e < ends; e++)
        {
            for (int c = 0; c < 3; c++) points[4 * e + c] = Widen(points[4 * e + c], color);
            if (alpha > 0) points[4 * e + 3] = Widen(points[4 * e + 3], alpha);
        }

        Span<int> first = stackalloc int[16], second = stackalloc int[16], subset = stackalloc int[16];
        for (int i = 0; i < 16; i++)
        {
            subset[i] = mode.Subsets == 1 ? 0 : mode.Subsets == 2 ? Bc7Alpha.Partitions[partition] >> i & 1 : (int)(Three[partition] >> (2 * i) & 3);
            bool anchor = i == 0 || mode.Subsets == 2 && i == Bc7Alpha.Anchors[partition] || mode.Subsets == 3 && (i == SecondAnchor[partition] || i == ThirdAnchor[partition]);
            first[i] = Take(mode.Index - (anchor ? 1 : 0));
        }
        if (mode.Second > 0) for (int i = 0; i < 16; i++) second[i] = Take(mode.Second - (i == 0 ? 1 : 0));

        for (int i = 0; i < 16; i++)
        {
            int from = 8 * subset[i], to = from + 4;
            int colorWeight = Bc7Alpha.Weights[mode.Index][first[i]], alphaWeight = colorWeight;
            if (mode.Second > 0)
            {
                alphaWeight = Bc7Alpha.Weights[mode.Second][second[i]];
                if (selection == 1) (colorWeight, alphaWeight) = (alphaWeight, colorWeight);
            }
            byte r = Bc7Alpha.Mix(points[from], points[to], colorWeight), g = Bc7Alpha.Mix(points[from + 1], points[to + 1], colorWeight), b = Bc7Alpha.Mix(points[from + 2], points[to + 2], colorWeight);
            byte a = Bc7Alpha.Mix(points[from + 3], points[to + 3], alphaWeight);
            (r, g, b, a) = rotation switch { 1 => (a, g, b, r), 2 => (r, a, b, g), 3 => (r, g, a, b), _ => (r, g, b, a) };
            (output[4 * i], output[4 * i + 1], output[4 * i + 2], output[4 * i + 3]) = (b, g, r, a);
        }
    }

    private static int Widen(int value, int bits) => value << (8 - bits) | value >> (2 * bits - 8);
}
