namespace Sakr.Scene;

/// <summary>Imagem com 1 ou 4 canais de 8 bits, linha a linha e sem folga no fim da linha. Com 4, a ordem é azul, verde, vermelho e alfa.</summary>
public sealed record PixelImage(int Width, int Height, int Channels, byte[] Data)
{
    /// <summary>A imagem e suas reduções pela metade, até 1 × 1. Sem elas, tecido xadrez e renda cintilam de longe.</summary>
    public IReadOnlyList<PixelImage> Levels()
    {
        if (Data.Length != Width * Height * Channels) throw new InvalidDataException("Imagem com tamanho diferente do declarado.");
        var levels = new List<PixelImage> { this };
        while (levels[^1] is var last && (last.Width > 1 || last.Height > 1)) levels.Add(last.Half());
        return levels;
    }

    private PixelImage Half()
    {
        int width = Math.Max(1, Width / 2), height = Math.Max(1, Height / 2);
        var data = new byte[width * height * Channels];
        for (int y = 0; y < height; y++)
        {
            int top = Math.Min(2 * y, Height - 1) * Width, bottom = Math.Min(2 * y + 1, Height - 1) * Width;
            for (int x = 0; x < width; x++)
            {
                int left = Math.Min(2 * x, Width - 1), right = Math.Min(2 * x + 1, Width - 1);
                for (int c = 0; c < Channels; c++)
                    data[(y * width + x) * Channels + c] = (byte)((Data[(top + left) * Channels + c] + Data[(top + right) * Channels + c]
                        + Data[(bottom + left) * Channels + c] + Data[(bottom + right) * Channels + c] + 2) / 4);
            }
        }
        return new(width, height, Channels, data);
    }
}
