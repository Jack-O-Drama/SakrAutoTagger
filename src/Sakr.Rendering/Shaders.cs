using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Vortice.Direct3D;

namespace Sakr.Rendering;

/// Mesma ordem do cbuffer Frame.
[StructLayout(LayoutKind.Sequential)]
internal struct FrameConstants
{
    public Vector4 Right, Up, Forward, Center;
    /// Escala em XY, deslocamento em ZW.
    public Vector4 ScaleShift;
    public Vector4 UvTransform;
    /// Cor sem textura e opacidade do material.
    public Vector4 Tint;
    /// Limite do recorte, recuo da pele, 1 para recorte, 1 para transparência.
    public Vector4 Surface;
    /// 1 quando há mapa de transparência, 1 quando há textura de cor.
    public Vector4 Maps;
}

internal static class Shaders
{
    /// A pele é empurrada para longe do observador, para não furar o tecido que encosta nela.
    internal const string Source = """
        cbuffer Frame : register(b0)
        {
            float4 right, up, forward, center, scaleShift, uvTransform, tint, surface, maps;
        };
        Texture2D alphaMap : register(t0);
        Texture2D colorMap : register(t1);
        SamplerState fabricSampler : register(s0);

        struct Varying { float4 position : SV_POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };

        Varying VS(float3 position : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0)
        {
            Varying result;
            float3 q = position - center.xyz;
            result.position = float4(dot(q, right.xyz) * scaleShift.x + scaleShift.z, dot(q, up.xyz) * scaleShift.y + scaleShift.w,
                saturate((dot(q, forward.xyz) + surface.y) / 400 + .5), 1);
            result.normal = float3(dot(normal, right.xyz), dot(normal, up.xyz), dot(normal, forward.xyz));
            result.uv = uv * uvTransform.zw + uvTransform.xy;
            return result;
        }

        float4 PS(Varying input) : SV_TARGET
        {
            float coverage = lerp(1, alphaMap.Sample(fabricSampler, input.uv).r, maps.x);
            float3 color = lerp(tint.rgb, colorMap.Sample(fabricSampler, input.uv).rgb, maps.y);
            float opacity = lerp(1, coverage * tint.a, surface.w);
            clip(lerp(1, coverage - surface.x, surface.z));
            clip(opacity - .004);

            float3 n = normalize(input.normal);
            if (n.z > 0) n = -n;
            float light = .42 + .5 * saturate(dot(n, normalize(float3(-.45, .55, -.75)))) + .2 * saturate(dot(n, normalize(float3(.8, .1, -.4))));
            // Tecido preto some sem um pouco de brilho: clareia só o que é escuro, e mais onde bate luz.
            return float4((color + (1 - color) * .12) * light, opacity);
        }
        """;

    public static byte[] Compile(string entry, string profile)
    {
        byte[] source = Encoding.ASCII.GetBytes(Source);
        int result = D3DCompile(source, (nuint)source.Length, null, 0, 0, entry, profile, 0, 0, out nint code, out nint errors);
        using var log = errors == 0 ? null : new Blob(errors);
        if (result < 0) throw new InvalidOperationException($"O shader {entry} não compilou: {log?.AsString()}");
        using var blob = new Blob(code);
        return blob.AsBytes().ToArray();
    }

    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    private static extern int D3DCompile(byte[] data, nuint length, string? name, nint defines, nint include,
        string entry, string profile, uint flags1, uint flags2, out nint code, out nint errors);
}
