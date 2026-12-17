using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sakr.Scene;

namespace Sakr.App;

internal static class ImageReader
{
    /// <summary>Nulo quando a imagem está estragada: a parte aparece com uma cor lisa, e a roupa continua visível.</summary>
    public static PixelImage? Read(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            // Sem perfil de cor: a textura tem de chegar com os mesmos números do arquivo.
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            var pixels = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var data = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
            pixels.CopyPixels(data, pixels.PixelWidth * 4, 0);
            return new(pixels.PixelWidth, pixels.PixelHeight, 4, data);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FormatException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }

    public static void Save(PixelImage image, string file) =>
        Save(BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Data, image.Width * 4), file);

    public static void Save(BitmapSource image, string file)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }
}
