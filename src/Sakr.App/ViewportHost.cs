using System.ComponentModel;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using Sakr.Rendering;
using Sakr.Scene;
using static Sakr.Words.Language;

namespace Sakr.App;

/// <summary>
/// Espaço 3D dentro da janela. É uma janela filha do Windows, com a placa de vídeo desenhando direto nela.
/// Por isso nada do WPF aparece por cima: botões e avisos ficam ao redor.
/// </summary>
public sealed class ViewportHost : HwndHost
{
    private static readonly Vector3 Background = new(.49f, .53f, .55f);
    private const double TurnsPerSecond = 1 / 9.0;
    /// O teste de ritmo decide: verdadeiro se o relógio próprio for melhor durante a análise.
    private const bool OwnClockByDefault = true;

    /// <summary>O 3D não abriu, e o texto explica.</summary>
    public event Action<string>? Failed;
    public event Action<string>? Ready;

    private readonly OrbitCamera _camera = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private nint _window;
    private ViewportRenderer? _renderer;
    private GpuScene? _shown;
    private GarmentScene? _wanted;
    private Task<GpuScene>? _upload;
    private TimeSpan _lastTick, _lastFrame;
    private bool _dirty, _turning, _moving;
    private int _pointerX, _pointerY;
    private Thread? _pacer;
    private volatile bool _pacing;
    private int _beatWaiting;
    private bool _showBody = true, _showTexture = true, _autoTurn, _closeUp;

    public bool ShowBody { get => _showBody; set { _showBody = value; Invalidate(); } }
    public bool ShowTexture { get => _showTexture; set { _showTexture = value; Invalidate(); } }
    public bool AutoTurn { get => _autoTurn; set { _autoTurn = value; _lastTick = _clock.Elapsed; } }
    public bool CloseUp { get => _closeUp; set { _closeUp = value; Fit(); } }
    /// <summary>Quem marca a hora de cada quadro: uma thread que acompanha o monitor ou, quando falso, o próprio WPF.</summary>
    public bool OwnClock { get; set; } = OwnClockByDefault;
    public long FramesDrawn { get; private set; }
    /// <summary>Maior intervalo entre dois quadros desde a última leitura.</summary>
    public TimeSpan WorstInterval { get; set; }
    /// <summary>Quadro que mais demorou para desenhar desde a última leitura, sem contar a espera entre eles.</summary>
    public TimeSpan WorstDraw { get; set; }
    internal ViewportRenderer? Renderer => _renderer;
    internal GpuScene? Shown => _shown;
    internal OrbitCamera Camera => _camera;

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        _window = Native.CreateWindowExW(0, "static", "", Native.ChildWindow | Native.Visible | Native.ClipSiblings | Native.ClipChildren | Native.NotifyParent,
            0, 0, 1, 1, parent.Handle, 0, 0, 0);
        if (_window == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        Start();
        CompositionTarget.Rendering += OnRendering;
        _pacing = true;
        _pacer = new Thread(Pace) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Relógio do 3D" };
        _pacer.Start();
        return new(this, _window);
    }

    protected override void DestroyWindowCore(HandleRef window)
    {
        CompositionTarget.Rendering -= OnRendering;
        _pacing = false;
        _pacer?.Join();
        Stop();
        Native.DestroyWindow(window.Handle);
    }

    private void Start()
    {
        try
        {
            _renderer = new(_window, 1, 1);
            Ready?.Invoke(_renderer.AdapterName);
        }
        catch (Exception e)
        {
            _renderer = null;
            Failed?.Invoke(L("Não consegui abrir o 3D nesta placa de vídeo. ", "I couldn't start 3D on this video card. ") + e.Message);
        }
    }

    private void Stop()
    {
        // Uma cópia em andamento ainda usa a placa.
        try { _upload?.Wait(); } catch (AggregateException) { }
        if (_upload is { IsCompletedSuccessfully: true } done && !ReferenceEquals(done.Result, _shown)) done.Result.Dispose();
        _upload = null;
        _shown?.Dispose();
        _shown = null;
        _renderer?.Dispose();
        _renderer = null;
    }

    /// <summary>Troca a roupa. A anterior continua na tela até a nova estar pronta, para não piscar.</summary>
    /// <returns>Falso quando outra roupa foi pedida no meio do caminho.</returns>
    public async Task<bool> ShowAsync(GarmentScene? scene)
    {
        _wanted = scene;
        if (_renderer is not { } renderer) return false;
        if (scene is null)
        {
            _shown?.Dispose();
            _shown = null;
            Invalidate();
            return true;
        }
        // Uma cópia por vez: a memória da placa é finita e só a última importa.
        while (_upload is { } running)
        {
            try { await running; } catch (Exception e) when (e is not OutOfMemoryException) { }
            // Quem pediu a cópia ainda pode não ter voltado, e esperar uma tarefa pronta não dá a vez a ninguém.
            if (ReferenceEquals(_upload, running)) _upload = null;
            if (!ReferenceEquals(_wanted, scene)) return false;
        }
        if (!ReferenceEquals(_renderer, renderer)) return false;
        var upload = _upload = Task.Run(() => renderer.Upload(scene, ImageReader.Read));
        GpuScene ready;
        try { ready = await upload; }
        finally { if (ReferenceEquals(_upload, upload)) _upload = null; }
        if (!ReferenceEquals(_wanted, scene) || !ReferenceEquals(_renderer, renderer))
        {
            ready.Dispose();
            return false;
        }
        _shown?.Dispose();
        _shown = ready;
        Fit();
        return true;
    }

    public void Look(double yaw, double pitch)
    {
        _camera.Look(yaw, pitch);
        Invalidate();
    }

    public void Fit()
    {
        if (_shown is { Scene: var scene })
        {
            var (low, high) = _closeUp ? scene.GarmentBounds : scene.FullBounds;
            _camera.Fit(low, high, !_closeUp);
        }
        Invalidate();
    }

    public void Invalidate() => _dirty = true;

    /// Só avisa a janela, que desenha. Um aviso por vez: se ela se atrasar, os quadros perdidos não se acumulam.
    private void Pace()
    {
        while (_pacing)
        {
            if (!OwnClock) { Thread.Sleep(50); continue; }
            long start = Stopwatch.GetTimestamp();
            _ = Native.DwmFlush();
            // Com o monitor desligado, ou sem composição, a espera volta na hora.
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 2) Thread.Sleep(14);
            if ((_autoTurn || _dirty) && Interlocked.Exchange(ref _beatWaiting, 1) == 0) Native.PostMessageW(_window, Native.Beat, 0, 0);
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (OwnClock) return;
        // O WPF às vezes avisa duas vezes no mesmo quadro.
        if (e is RenderingEventArgs { RenderingTime: var time }) { if (time == _lastFrame) return; _lastFrame = time; }
        Tick();
    }

    private void Tick()
    {
        var now = _clock.Elapsed;
        if (_autoTurn)
        {
            _camera.Look(_camera.Yaw + (now - _lastTick).TotalSeconds * TurnsPerSecond * 360, _camera.Pitch);
            if (now - _lastTick > WorstInterval) WorstInterval = now - _lastTick;
            _dirty = true;
        }
        _lastTick = now;
        if (_dirty && IsVisible) Draw();
    }

    internal void Draw()
    {
        if (_renderer is null) return;
        _dirty = false;
        long start = Stopwatch.GetTimestamp();
        try
        {
            _renderer.Render(_shown, _camera, Background, _showBody, _showTexture);
            FramesDrawn++;
            if (Stopwatch.GetElapsedTime(start) is var spent && spent > WorstDraw) WorstDraw = spent;
        }
        catch (DeviceLostException) { Recover(); }
        catch (Exception e)
        {
            // Melhor ficar sem 3D do que repetir o mesmo erro a cada quadro.
            Stop();
            Failed?.Invoke(L("O 3D parou de funcionar. Feche e abra o programa. ", "3D stopped working. Close the program and open it again. ") + e.Message);
        }
    }

    /// Driver atualizado, placa reiniciada: abre tudo de novo e devolve a mesma roupa.
    private async void Recover()
    {
        var scene = _wanted;
        Stop();
        Start();
        if (_renderer is null) return;
        if (Native.GetWindowRect(_window, out var area)) _renderer.Resize(area.Right - area.Left, area.Bottom - area.Top);
        try { await ShowAsync(scene); }
        catch (Exception e) { Failed?.Invoke(L("A placa de vídeo reiniciou e o 3D não voltou. Feche e abra o programa. ", "The video card restarted and 3D did not come back. Close the program and open it again. ") + e.Message); }
    }

    protected override nint WndProc(nint window, int message, nint wide, nint @long, ref bool handled)
    {
        int low = unchecked((short)(long)@long), high = unchecked((short)((long)@long >> 16));
        switch (message)
        {
            case Native.Beat:
                Interlocked.Exchange(ref _beatWaiting, 0);
                Tick();
                handled = true;
                return 0;
            case Native.HitTest: handled = true; return 1;
            case Native.EraseBackground: handled = true; return 1;
            case Native.Paint:
                Native.ValidateRect(window, 0);
                Invalidate();
                handled = true;
                return 0;
            case Native.Size:
                try { _renderer?.Resize(low & 0xFFFF, high & 0xFFFF); }
                catch (DeviceLostException) { Recover(); return 0; }
                Draw();
                return 0;
            case Native.LeftDown or Native.RightDown or Native.MiddleDown:
                (_pointerX, _pointerY) = (low, high);
                (_turning, _moving) = (message == Native.LeftDown, message != Native.LeftDown);
                Native.SetCapture(window);
                handled = true;
                return 0;
            case Native.LeftUp or Native.RightUp or Native.MiddleUp:
                (_turning, _moving) = (false, false);
                Native.ReleaseCapture();
                handled = true;
                return 0;
            case Native.CaptureChanged:
                (_turning, _moving) = (false, false);
                return 0;
            case Native.LeftDouble:
                Fit();
                handled = true;
                return 0;
            case Native.MouseMove when _turning || _moving:
                if (_turning) _camera.Turn(low - _pointerX, high - _pointerY); else _camera.Pan(low - _pointerX, high - _pointerY);
                (_pointerX, _pointerY) = (low, high);
                Invalidate();
                handled = true;
                return 0;
            case Native.MouseWheel:
                var point = new Native.Point { X = low, Y = high };
                Native.ScreenToClient(window, ref point);
                int notches = unchecked((short)((long)wide >> 16));
                if (_renderer is { } r) _camera.ZoomAt(Math.Exp(notches * .0012), point.X - r.Width / 2.0, point.Y - r.Height / 2.0);
                Invalidate();
                handled = true;
                return 0;
        }
        return base.WndProc(window, message, wide, @long, ref handled);
    }
}
