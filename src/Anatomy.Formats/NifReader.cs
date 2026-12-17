using Anatomy.Contracts;
using NiflySharp;
using NiflySharp.Blocks;
using NiflySharp.Structs;
using System.Numerics;
using System.Security.Cryptography;

namespace Anatomy.Formats;

public sealed record BindDiagnostic(Vec3 Offset, int Bones, int Agree, double MaxResidual, double Rotation, double Scale, string? Warning);
public sealed record NifShape(TriangleMesh Mesh, SkinBinding? Skin, BindDiagnostic Bind, string? Material,
    float[] LocalPositions, float[] Normals, ushort[] BoneIndices, float[] Weights, float? PaletteScale, EmbeddedMaterial? Embedded);
public sealed record EmbeddedMaterial(string? Texture, SurfaceMaterial Surface);
public sealed record NifModel(string Sha256, IReadOnlyList<NifShape> Shapes);

public static class NifReader
{
    public static NifModel Read(byte[] bytes)
    {
        if (bytes.Length < 40 || !bytes.AsSpan().StartsWith("Gamebryo File Format"u8))
            throw new InvalidDataException("Cabeçalho NIF inválido ou truncado.");
        using var stream = new MemoryStream(bytes, writable: false);
        var nif = new NifFile();
        int code = nif.Load(stream, new NifFileLoadOptions());
        if (code != 0 || !nif.Valid) throw new InvalidDataException($"NIF recusado pelo Nifly (código {code}).");
        var shapes = nif.GetShapes().Select(shape => shape is BSTriShape triangles
            ? ReadShape(nif, triangles)
            : throw new InvalidDataException($"Shape {shape.GetType().Name} fora dos layouts Fallout 4 suportados.")).ToArray();
        return new(Convert.ToHexStringLower(SHA256.HashData(bytes)), shapes);
    }

    private static NifShape ReadShape(NifFile nif, BSTriShape shape)
    {
        var vertices = shape.VertexData ?? [];
        var faces = shape.Triangles ?? [];
        if (vertices.Count != shape.VertexCount || faces.Count != shape.TriangleCount)
            throw new InvalidDataException("Contagem de vértices ou faces diverge no NIF.");
        var bones = nif.GetShapeBoneNames(shape) ?? [];
        var bind = ReadBind(nif, shape, bones.Count);
        var local = new float[vertices.Count * 3];
        var registered = new float[local.Length];
        var normals = new float[local.Length];
        var uvs = shape.HasUVs ? new float[vertices.Count * 2] : [];
        var indices = new ushort[vertices.Count * 4];
        var weights = new float[indices.Length];
        var sourceNormals = shape.HasNormals ? shape.Normals : null;
        for (int i = 0; i < vertices.Count; i++)
        {
            var vertex = vertices[i];
            var point = shape.IsFullPrecision ? vertex.Vertex
                : new((float)vertex.VertexHalf.X, (float)vertex.VertexHalf.Y, (float)vertex.VertexHalf.Z);
            Put(local, i, point);
            Put(registered, i, new((float)(point.X + bind.Offset.X), (float)(point.Y + bind.Offset.Y), (float)(point.Z + bind.Offset.Z)));
            Put(normals, i, sourceNormals is null ? new Vector3(float.NaN) : sourceNormals[i]);
            if (shape.HasUVs)
            {
                uvs[2*i] = (float)vertex.UV.U;
                uvs[2*i+1] = (float)vertex.UV.V;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                indices[4*i+slot] = bones.Count == 0 ? ushort.MaxValue : vertex.BoneIndices[slot];
                weights[4*i+slot] = bones.Count == 0 ? float.NaN : (float)vertex.BoneWeights[slot];
            }
        }
        var triangles = new int[faces.Count * 3];
        for (int i = 0; i < faces.Count; i++)
        {
            triangles[3*i] = faces[i].V1;
            triangles[3*i+1] = faces[i].V2;
            triangles[3*i+2] = faces[i].V3;
        }
        var shader=nif.GetBlock(shape.ShaderPropertyRef);
        string? material=(shader as NiObjectNET)?.Name.String;
        float? paletteScale=shader is BSLightingShaderProperty { HasGreyscaleToPaletteColor:true } lighting
            ? lighting.GrayscaleToPaletteScale : null;
        var binding = bones.Count > 0 ? new SkinBinding(bones, indices, weights) : null;
        return new(new TriangleMesh(shape.Name.String ?? "", registered, triangles, uvs),
            binding, bind, string.IsNullOrWhiteSpace(material) ? null : material, local, normals, indices, weights, paletteScale, ReadEmbedded(nif,shape,shader));
    }

    private static EmbeddedMaterial? ReadEmbedded(NifFile nif,BSTriShape shape,INiObject? shader)
    {
        if(shader is not BSLightingShaderProperty lighting || !string.IsNullOrWhiteSpace(lighting.Name.String) ||
           lighting.HasGreyscaleToPaletteColor || lighting.HasGreyscaleToPaletteAlpha) return null;
        if(nif.GetBlock(lighting.TextureSetRef) is not BSShaderTextureSet { Textures.Count:>0 } textureSet)
            return null;
        string? texture=textureSet.Textures[0].Content;
        if(string.IsNullOrWhiteSpace(texture))return null;
        var alpha=nif.GetBlock(shape.AlphaPropertyRef) as NiAlphaProperty;
        return new(texture,new SurfaceMaterial
        {
            Alpha=lighting.Alpha,AlphaBlend=alpha?.Flags.AlphaBlend??false,AlphaTest=alpha?.Flags.AlphaTest??false,
            AlphaThreshold=alpha?.Threshold??0,UvOffset=(lighting.UVOffset.U,lighting.UVOffset.V),
            UvScale=(lighting.UVScale.U,lighting.UVScale.V),TwoSided=lighting.DoubleSided
        });
    }

    private static BindDiagnostic ReadBind(NifFile nif, BSTriShape shape, int boneCount)
    {
        if (nif.GetBlock(shape.SkinInstanceRef) is not BSSkin_Instance skin)
            return new(Vec(shape.Translation), boneCount, 0, 0, 0, 0,
                shape.HasSkinInstance ? "Tipo de skin fora do bind FO4." : null);
        if (nif.GetBlock(skin.Data) is not BSSkin_BoneData data || data.BoneList is null)
            return new(Vec(shape.Translation), boneCount, 0, 0, 0, 0, "Bind sem dados de osso.");
        var nodes = skin.Bones.Pointers.Select(pointer => nif.GetBlock(pointer) as NiAVObject).ToArray();
        if (nodes.Length != data.BoneList.Count || nodes.Length != boneCount || nodes.Any(node => node is null))
            return new(Vec(shape.Translation), boneCount, 0, 0, 0, 0, "Bind com referências de osso incompletas.");
        if (nodes.Length == 0) return new(Vec(shape.Translation),0,0,0,0,0,null);
        // O BodySlide grava os ossos soltos, já no espaço do corpo. Outros programas gravam a cadeia do esqueleto, com cada osso
        // medido a partir do anterior: sem subir a cadeia, as partes da roupa se espalham.
        var bind = Measure(nif, skin, data, nodes!, chained: false);
        if (bind.Warning is null || Measure(nif, skin, data, nodes!, chained: true) is not { Warning: null } whole) return bind;
        // No mesmo lugar, fica a conta antiga: um arredondamento mudaria a impressão digital de uma roupa já conferida.
        return (whole.Offset - bind.Offset).Length < 1e-3 ? whole with { Offset = bind.Offset } : whole;
    }

    private static BindDiagnostic Measure(NifFile nif, BSSkin_Instance skin, BSSkin_BoneData data, NiAVObject[] nodes, bool chained)
    {
        var offsets = new Vec3[nodes.Length];
        double rotation = 0, scale = 0;
        Vec3[] axes = [new(1,0,0), new(0,1,0), new(0,0,1)];
        var root = nif.GetBlock(skin.SkeletonRoot);
        for (int i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            var bone = data.BoneList[i];
            offsets[i] = Vec(node.Translation) + Rotate(node.Rotation,Vec(bone.Translation));
            Vec3[] turned = [.. axes.Select(axis => Rotate(node.Rotation,Rotate(bone.Rotation,axis)))];
            double size = (double)node.Scale*bone.Scale;
            int depth = 0;
            for (var parent = chained ? nif.GetParentNode(node) : null; parent is not null && parent != root && parent != nif.GetRootNode(); parent = nif.GetParentNode(parent))
            {
                if (++depth > 256) throw new InvalidDataException("Cadeia de ossos em círculo no NIF.");
                offsets[i] = Vec(parent.Translation) + Rotate(parent.Rotation,offsets[i])*parent.Scale;
                turned = [.. turned.Select(axis => Rotate(parent.Rotation,axis))];
                size *= parent.Scale;
            }
            for (int k = 0; k < 3; k++) rotation = Math.Max(rotation,(turned[k]-axes[k]).Length);
            scale = Math.Max(scale,Math.Abs(1-size));
        }
        var offset = new Vec3(Median(offsets.Select(v=>v.X)), Median(offsets.Select(v=>v.Y)), Median(offsets.Select(v=>v.Z)));
        var residuals = offsets.Select(v=>(v-offset).Length).ToArray();
        int agree = residuals.Count(r=>r<0.05);
        string? warning = agree < nodes.Length*0.8 || scale > 0.01 || rotation > 0.1 ? "Bind fora dos limites da Phase3." : null;
        return new(offset,nodes.Length,agree,residuals.Max(),rotation,scale,warning);
    }

    private static Vec3 Vec(Vector3 value) => new(value.X,value.Y,value.Z);
    // NIF serializa os componentes da matriz por coluna do tipo Matrix33.
    private static Vec3 Rotate(Matrix33 m, Vec3 v) => new(
        m.M11*v.X+m.M21*v.Y+m.M31*v.Z,
        m.M12*v.X+m.M22*v.Y+m.M32*v.Z,
        m.M13*v.X+m.M23*v.Y+m.M33*v.Z);
    private static double Median(IEnumerable<double> values)
    {
        var array = values.Order().ToArray();
        return array[array.Length/2];
    }
    private static void Put(float[] array,int i,Vector3 value)
    {
        array[3*i]=value.X;
        array[3*i+1]=value.Y;
        array[3*i+2]=value.Z;
    }
}
