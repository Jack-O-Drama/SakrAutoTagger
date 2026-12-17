using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Sakr.Scene;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Sakr.Rendering;

/// <summary>A placa de vídeo foi reiniciada ou trocada. Quem usa descarta o desenhista e cria outro.</summary>
public sealed class DeviceLostException(string message) : Exception(message);

/// <summary>Uma roupa já copiada para a placa de vídeo.</summary>
public sealed class GpuScene : IDisposable
{
    internal sealed record Part(ScenePart Source, ID3D11Buffer Vertices, ID3D11Buffer Indices, uint IndexCount,
        ID3D11ShaderResourceView? Alpha, ID3D11ShaderResourceView? Color);

    internal Dictionary<ScenePart, Part> Parts { get; } = new(ReferenceEqualityComparer.Instance);
    public GarmentScene Scene { get; }

    internal GpuScene(GarmentScene scene) => Scene = scene;

    public void Dispose()
    {
        foreach (var part in Parts.Values) { part.Vertices.Dispose(); part.Indices.Dispose(); part.Alpha?.Dispose(); part.Color?.Dispose(); }
        Parts.Clear();
    }
}

/// <summary>
/// Desenha direto numa janela do Windows, sem passar os quadros pela memória do processador. Sem janela, só fotografa.
/// <see cref="Upload"/> pode rodar em qualquer thread. O resto, só na thread da janela ou, sem janela, numa thread por vez.
/// </summary>
public sealed class ViewportRenderer : IDisposable
{
    private const Format ColorFormat = Format.B8G8R8A8_UNorm;
    private static readonly uint VertexSize = (uint)Unsafe.SizeOf<SceneVertex>();

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGISwapChain1? _swapChain;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _constants;
    private readonly ID3D11SamplerState _sampler;
    private readonly ID3D11RasterizerState _rasterizer;
    private readonly ID3D11DepthStencilState _writeDepth, _readDepth;
    private readonly ID3D11BlendState _opaque, _blended;
    private readonly uint _samples;
    private ID3D11Texture2D? _backBuffer, _color, _depth;
    private ID3D11RenderTargetView? _target;
    private ID3D11DepthStencilView? _depthView;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public string AdapterName { get; }

    /// <param name="window">Zero para só fotografar, com <see cref="Capture"/>.</param>
    public ViewportRenderer(nint window, int width, int height)
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];
        // Sem placa compatível, o Windows desenha pelo processador. Fica lento, mas abre.
        if (D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, levels, out ID3D11Device? device, out _, out ID3D11DeviceContext? context).Failure)
            D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, levels, out device, out _, out context).CheckError();
        (_device, _context) = (device!, context!);

        using (var dxgi = _device.QueryInterface<IDXGIDevice1>())
        using (var adapter = dxgi.GetAdapter())
        using (var factory = adapter.GetParent<IDXGIFactory2>())
        {
            dxgi.MaximumFrameLatency = 1;
            AdapterName = adapter.Description.Description;
            if (window != 0)
            {
                _swapChain = factory.CreateSwapChainForHwnd(_device, window, new SwapChainDescription1
                {
                    Width = (uint)Math.Max(1, width), Height = (uint)Math.Max(1, height), Format = ColorFormat, BufferCount = 2, BufferUsage = Usage.RenderTargetOutput,
                    SampleDescription = SampleDescription.Default, Scaling = Scaling.Stretch, SwapEffect = SwapEffect.FlipDiscard, AlphaMode = AlphaMode.Ignore,
                });
                factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAltEnter);
            }
        }

        byte[] vertexCode = Shaders.Compile("VS", "vs_5_0");
        _vertexShader = _device.CreateVertexShader(vertexCode);
        _pixelShader = _device.CreatePixelShader(Shaders.Compile("PS", "ps_5_0"));
        _layout = _device.CreateInputLayout(
        [
            new("POSITION", 0, Format.R32G32B32_Float, 0, 0),
            new("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
        ], vertexCode);
        _constants = _device.CreateBuffer((uint)Unsafe.SizeOf<FrameConstants>(), BindFlags.ConstantBuffer);
        _sampler = _device.CreateSamplerState(SamplerDescription.AnisotropicWrap);
        // Roupa de mod tem face só de um lado: mostrar os dois evita buracos por dentro.
        _rasterizer = _device.CreateRasterizerState(RasterizerDescription.CullNone);
        _writeDepth = _device.CreateDepthStencilState(DepthStencilDescription.Default);
        _readDepth = _device.CreateDepthStencilState(DepthStencilDescription.DepthRead);
        _opaque = _device.CreateBlendState(BlendDescription.Opaque);
        _blended = _device.CreateBlendState(BlendDescription.NonPremultiplied);
        _samples = _device.CheckMultisampleQualityLevels(ColorFormat, 4) > 0 ? 4u : 1u;
        Resize(width, height);
    }

    /// <summary>Copia a roupa para a placa. As texturas chegam prontas, porque ler imagem não é papel do desenhista.</summary>
    public GpuScene Upload(GarmentScene scene, Func<string, PixelImage?> readColor)
    {
        var gpu = new GpuScene(scene);
        try
        {
            foreach (var part in scene.Body.Concat(scene.Garment).Where(part => part.Indices.Length > 0))
            {
                var alpha = part.Alpha is { } map ? Texture(Pixels(map), Format.R8_UNorm) : null;
                var color = (part.ColorImage ?? (part.ColorFile is { } file ? readColor(file) : null)) is { } image ? Texture(image, ColorFormat) : null;
                gpu.Parts.Add(part, new(part, _device.CreateBuffer(part.Vertices, BindFlags.VertexBuffer), _device.CreateBuffer(part.Indices, BindFlags.IndexBuffer),
                    (uint)part.Indices.Length, alpha, color));
            }
            return gpu;
        }
        catch { gpu.Dispose(); throw; }
    }

    private static PixelImage Pixels(Anatomy.Contracts.AlphaMap map)
    {
        var data = new byte[map.Width * map.Height];
        for (int y = 0; y < map.Height; y++) for (int x = 0; x < map.Width; x++) data[y * map.Width + x] = map[x, y];
        return new(map.Width, map.Height, 1, data);
    }

    private ID3D11ShaderResourceView Texture(PixelImage image, Format format)
    {
        var levels = image.Levels();
        var handles = levels.Select(level => GCHandle.Alloc(level.Data, GCHandleType.Pinned)).ToArray();
        try
        {
            var data = levels.Select((level, i) => new SubresourceData(handles[i].AddrOfPinnedObject(), (uint)(level.Width * level.Channels))).ToArray();
            using var texture = _device.CreateTexture2D(new Texture2DDescription(format, (uint)image.Width, (uint)image.Height, 1, (uint)levels.Count,
                BindFlags.ShaderResource, ResourceUsage.Immutable), data);
            return _device.CreateShaderResourceView(texture);
        }
        finally { foreach (var handle in handles) handle.Free(); }
    }

    public void Resize(int width, int height)
    {
        (width, height) = (Math.Max(1, width), Math.Max(1, height));
        if (_target is not null && width == Width && height == Height) return;
        ReleaseTargets();
        if (_swapChain is not null) Verify(_swapChain.ResizeBuffers(2, (uint)width, (uint)height, ColorFormat, SwapChainFlags.None));
        (Width, Height) = (width, height);
        _backBuffer = _swapChain?.GetBuffer<ID3D11Texture2D>(0);
        _color = _device.CreateTexture2D(new Texture2DDescription(ColorFormat, (uint)width, (uint)height, 1, 1, BindFlags.RenderTarget, sampleCount: _samples));
        _depth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, (uint)width, (uint)height, 1, 1, BindFlags.DepthStencil, sampleCount: _samples));
        _target = _device.CreateRenderTargetView(_color);
        _depthView = _device.CreateDepthStencilView(_depth);
    }

    /// <summary>
    /// Não espera o monitor: quem marca o ritmo é a janela, e o Windows compõe sem cortar a imagem. Esperar aqui travaria a
    /// interface e poderia derrubar o ritmo pela metade.
    /// </summary>
    public void Render(GpuScene? gpu, OrbitCamera camera, Vector3 background, bool showBody, bool showTexture)
    {
        _context.OMSetRenderTargets(_target!, _depthView);
        _context.ClearRenderTargetView(_target!, new Color4(background.X, background.Y, background.Z, 1));
        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 1, 0);
        if (gpu is not null) Draw(gpu, camera.Frame(Width, Height), showBody, showTexture);
        if (_swapChain is null) return;
        if (_samples > 1) _context.ResolveSubresource(_backBuffer!, 0, _color!, 0, ColorFormat);
        else _context.CopyResource(_backBuffer!, _color!);
        Verify(_swapChain.Present(0, PresentFlags.None));
    }

    private void Draw(GpuScene gpu, CameraFrame frame, bool showBody, bool showTexture)
    {
        _context.RSSetState(_rasterizer);
        _context.RSSetViewport(new Viewport(0, 0, Width, Height));
        _context.IASetInputLayout(_layout);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetShader(_vertexShader);
        _context.PSSetShader(_pixelShader);
        _context.VSSetConstantBuffer(0, _constants);
        _context.PSSetConstantBuffer(0, _constants);
        _context.PSSetSampler(0, _sampler);
        foreach (var source in gpu.Scene.Visible(showBody))
        {
            if (!gpu.Parts.TryGetValue(source, out var part)) continue;
            bool blended = source.Surface == Surface.Blended;
            var color = showTexture ? part.Color : null;
            var constants = new FrameConstants
            {
                Right = new(frame.Right, 0), Up = new(frame.Up, 0), Forward = new(frame.Forward, 0), Center = new(frame.Center, 0),
                ScaleShift = new(frame.Scale, frame.Shift.X, frame.Shift.Y), UvTransform = source.UvTransform, Tint = new(source.Color, source.Opacity),
                Surface = new(source.CutoutLimit, source.IsSkin ? gpu.Scene.SkinRecess : 0, source.Surface == Surface.Cutout ? 1 : 0, blended ? 1 : 0),
                Maps = new(part.Alpha is null ? 0 : 1, color is null ? 0 : 1, 0, 0),
            };
            _context.UpdateSubresource(in constants, _constants);
            // Transparente não grava profundidade: a camada de trás continua aparecendo.
            _context.OMSetBlendState(blended ? _blended : _opaque);
            _context.OMSetDepthStencilState(blended ? _readDepth : _writeDepth);
            _context.PSSetShaderResource(0, part.Alpha!);
            _context.PSSetShaderResource(1, color!);
            _context.IASetVertexBuffer(0, part.Vertices, VertexSize);
            _context.IASetIndexBuffer(part.Indices, Format.R32_UInt, 0);
            _context.DrawIndexed(part.IndexCount, 0, 0);
        }
    }

    /// <summary>O que está desenhado agora, para guardar num arquivo. Chame logo depois de <see cref="Render"/>.</summary>
    public PixelImage Capture()
    {
        using var flat = _device.CreateTexture2D(new Texture2DDescription(ColorFormat, (uint)Width, (uint)Height, 1, 1, BindFlags.RenderTarget));
        using var staging = _device.CreateTexture2D(new Texture2DDescription(ColorFormat, (uint)Width, (uint)Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        if (_samples > 1) _context.ResolveSubresource(flat, 0, _color!, 0, ColorFormat); else _context.CopyResource(flat, _color!);
        _context.CopyResource(staging, flat);
        var data = new byte[Width * Height * 4];
        var mapped = _context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try { for (int y = 0; y < Height; y++) Marshal.Copy(mapped.DataPointer + y * (nint)mapped.RowPitch, data, y * Width * 4, Width * 4); }
        finally { _context.Unmap(staging, 0); }
        return new(Width, Height, 4, data);
    }

    private void Verify(Result result)
    {
        if (result.Success) return;
        var reason = _device.DeviceRemovedReason;
        if (reason.Failure) throw new DeviceLostException($"A placa de vídeo foi reiniciada ({reason}).");
        result.CheckError();
    }

    private void ReleaseTargets()
    {
        _context.ClearState();
        _target?.Dispose(); _depthView?.Dispose(); _color?.Dispose(); _depth?.Dispose(); _backBuffer?.Dispose();
        (_target, _depthView, _color, _depth, _backBuffer) = (null, null, null, null, null);
        // Sem isto o Windows ainda segura o quadro antigo e recusa o tamanho novo.
        _context.Flush();
    }

    public void Dispose()
    {
        ReleaseTargets();
        foreach (var resource in (IDisposable?[])[_blended, _opaque, _readDepth, _writeDepth, _rasterizer, _sampler, _constants, _layout, _pixelShader, _vertexShader, _swapChain, _context, _device])
            resource?.Dispose();
    }
}
