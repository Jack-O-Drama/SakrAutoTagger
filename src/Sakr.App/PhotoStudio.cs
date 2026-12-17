using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sakr.Project;
using Sakr.Rendering;
using Sakr.Scene;

namespace Sakr.App;

/// <summary>
/// Fotografa roupas de frente e de costas, fora da tela, para a conferência de várias ao mesmo tempo. As fotos ficam guardadas
/// nos dados do programa, para a próxima vez ser imediata.
/// </summary>
internal sealed class PhotoStudio : IDisposable
{
    /// De cada lado. A foto tem os dois, um ao lado do outro.
    public const int ViewWidth = 240, ViewHeight = 435;
    private const string Version = "foto-3";
    private static readonly Vector3 Background = new(.49f, .53f, .55f);

    private sealed class Order
    {
        public readonly TaskCompletionSource<BitmapSource?> Photo = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Started;
    }

    private readonly IGarmentSource _source;
    private readonly Analyzer _analyzer;
    private readonly string _folder;
    private readonly object _gate = new();
    private readonly Dictionary<GarmentRow, Order> _orders = [];
    private readonly Queue<GarmentRow> _waiting = [];
    private readonly Thread[] _workers;
    private readonly Lock _drawing = new();
    private ViewportRenderer? _renderer;
    private bool _closing;

    public PhotoStudio(IGarmentSource source, Analyzer analyzer, string folder)
    {
        (_source, _analyzer, _folder) = (source, analyzer, folder);
        // Abrir a roupa é o que demora, e isso dá para fazer em paralelo. O desenho é um por vez.
        _workers = [.. Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount / 3, 1, 5)).Select(i => new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = $"Fotos {i + 1}" })];
        foreach (var worker in _workers) worker.Start();
    }

    /// <summary>Pede estas fotos, nesta ordem, e esquece as outras.</summary>
    public void Prepare(IReadOnlyCollection<GarmentRow> rows)
    {
        lock (_gate)
        {
            _waiting.Clear();
            foreach (var row in _orders.Keys.Except(rows).ToArray()) if (!_orders[row].Started || _orders[row].Photo.Task.IsCompleted) { _orders[row].Photo.TrySetResult(null); _orders.Remove(row); }
            foreach (var row in rows)
            {
                if (!_orders.TryGetValue(row, out var order)) _orders[row] = order = new();
                if (!order.Started) _waiting.Enqueue(row);
            }
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Nulo quando a roupa não pôde ser fotografada.</summary>
    public Task<BitmapSource?> Of(GarmentRow row)
    {
        lock (_gate) return _orders.TryGetValue(row, out var order) ? order.Photo.Task : Task.FromResult<BitmapSource?>(null);
    }

    private void Work()
    {
        while (true)
        {
            GarmentRow? row;
            Order order;
            lock (_gate)
            {
                while (!_closing && _waiting.Count == 0) Monitor.Wait(_gate);
                if (_closing) return;
                row = _waiting.Dequeue();
                order = _orders[row];
                order.Started = true;
            }
            BitmapSource? photo = null;
            try { photo = Find(row) ?? Take(row); }
            // Sem foto, a roupa continua na página, com o nome e a sugestão.
            catch (Exception e) when (e is not OutOfMemoryException) { }
            order.Photo.TrySetResult(photo);
        }
    }

    private string FileOf(GarmentRow row) => Path.Combine(_folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{Version}|{row.Garment.Key}|{row.Fingerprint}")))[..32] + ".jpg");

    private BitmapSource? Find(GarmentRow row)
    {
        string file = FileOf(row);
        if (!File.Exists(file)) return null;
        try
        {
            using var stream = File.OpenRead(file);
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FormatException or UnauthorizedAccessException) { return null; }
    }

    private BitmapSource Take(GarmentRow row)
    {
        var scene = GarmentScene.Build(row.Garment, _source.Load(row.Garment, _analyzer.Skin).Asset, row.Analysis!, _analyzer);
        ViewportRenderer renderer;
        lock (_drawing) renderer = _renderer ??= new(0, ViewWidth, ViewHeight);
        PixelImage front, back;
        using (var gpu = renderer.Upload(scene, ImageReader.Read))
            lock (_drawing)
            {
                var camera = new OrbitCamera();
                var (low, high) = Frame(scene);
                camera.Fit(low, high, true);
                front = Shoot(0);
                back = Shoot(180);

                PixelImage Shoot(double yaw)
                {
                    camera.Look(yaw, 0);
                    renderer.Render(gpu, camera, Background, true, true);
                    return renderer.Capture();
                }
            }

        int line = ViewWidth * 4;
        var pixels = new byte[2 * line * ViewHeight];
        for (int y = 0; y < ViewHeight; y++)
        {
            front.Data.AsSpan(y * line, line).CopyTo(pixels.AsSpan(2 * y * line));
            back.Data.AsSpan(y * line, line).CopyTo(pixels.AsSpan((2 * y + 1) * line));
        }
        var photo = BitmapSource.Create(2 * ViewWidth, ViewHeight, 96, 96, PixelFormats.Bgr32, null, pixels, 2 * line);
        photo.Freeze();
        Keep(photo, FileOf(row));
        return photo;
    }

    /// Só a altura que interessa, com um pouco de corpo em volta: uma calcinha numa foto de corpo inteiro não mostraria nada.
    private static (Vector3, Vector3) Frame(GarmentScene scene)
    {
        const float Margin = 7, Smallest = 62, Widest = 170;
        var (lowest, highest) = (scene.FullBounds.Minimum.Z - 3, scene.FullBounds.Maximum.Z + 3);
        float low = scene.GarmentBounds.Minimum.Z - Margin, high = scene.GarmentBounds.Maximum.Z + Margin;

        // Peça de braço fica longe do meio do corpo: se a maior parte dela sair da foto, afasta até caber.
        var across = scene.Garment.Where(part => !part.IsSkin).SelectMany(part => part.Vertices).Select(vertex => Math.Abs(vertex.Position.X)).Order().ToArray();
        float size = Math.Max(high - low, Smallest);
        if (across.Length > 0)
        {
            // O quanto da altura enquadrada a câmera usa de folga, e a proporção de cada lado da foto.
            const float HalfWidth = 1.18f * ViewWidth / ViewHeight / 2;
            if (across[across.Length * 4 / 10] > size * HalfWidth) size = Math.Min(Math.Max(size, (across[^1] + 3) / HalfWidth), Widest);
        }
        (low, high) = ((low + high - size) / 2, (low + high + size) / 2);

        // Não gasta a foto com o vazio acima do pescoço ou abaixo do pé.
        if (high > highest) (low, high) = (low - (high - highest), highest);
        if (low < lowest) (low, high) = (lowest, Math.Max(high, Math.Min(highest, high + lowest - low)));
        return (new(0, 0, low), new(0, 0, high));
    }

    private static void Keep(BitmapSource photo, string file)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string temporary = $"{file}.{Environment.CurrentManagedThreadId}.tmp";
            var encoder = new JpegBitmapEncoder { QualityLevel = 86 };
            encoder.Frames.Add(BitmapFrame.Create(photo));
            using (var stream = File.Create(temporary)) encoder.Save(stream);
            File.Move(temporary, file, true);
        }
        // Só custa fotografar de novo na próxima vez.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _closing = true;
            _waiting.Clear();
            Monitor.PulseAll(_gate);
        }
        foreach (var worker in _workers) worker.Join();
        foreach (var order in _orders.Values) order.Photo.TrySetResult(null);
        _renderer?.Dispose();
    }
}
