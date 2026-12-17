namespace Anatomy.Contracts;

/// <summary>Canal alfa de uma textura, 8 bits, linha a linha.</summary>
public sealed class AlphaMap
{
    private readonly byte[] _data;
    public int Width { get; }
    public int Height { get; }

    public AlphaMap(int width, int height, byte[] data)
    {
        if (width <= 0 || height <= 0 || data.Length != width * height)
            throw new ArgumentException("Dimensões incompatíveis com os dados do canal alfa.");
        (Width, Height, _data) = (width, height, data);
    }

    public byte this[int x, int y] => _data[y * Width + x];
}

/// <summary>O que o motor precisa saber de um material. Campos nulos são desconhecidos, nunca zero.</summary>
public sealed record SurfaceMaterial
{
    /// <summary>Motivo de a opacidade ser desconhecida. Nulo quando o material foi resolvido.</summary>
    public string? UnknownReason { get; init; }
    public bool AlphaTest { get; init; }
    public bool AlphaBlend { get; init; }
    /// <summary>Limite do teste alfa, de 0 a 255.</summary>
    public int AlphaThreshold { get; init; }
    public double Alpha { get; init; } = 1;
    public (double U, double V) UvOffset { get; init; }
    public (double U, double V) UvScale { get; init; } = (1, 1);
    public AlphaMap? AlphaMap { get; init; }
    /// <summary>Nulo quando o leitor não informou se o material é visível pelos dois lados.</summary>
    public bool? TwoSided { get; init; }

    public static SurfaceMaterial Opaque { get; } = new() { TwoSided = true };
    public static SurfaceMaterial Unknown(string reason) => new() { UnknownReason = reason };
}
