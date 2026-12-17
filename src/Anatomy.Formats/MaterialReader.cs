using Anatomy.Contracts;
using System.Buffers.Binary;
using System.Text;

namespace Anatomy.Formats;

public sealed record MaterialRead(SurfaceMaterial Surface, uint? Version, string? Texture, bool? TextureFound, bool? PaletteColor=null, string? PaletteTexture=null);

public static class MaterialReader
{
    public static MaterialRead Read(ReadOnlySpan<byte> data,Func<string,byte[]?> openTexture,Func<string,bool>? textureExists=null)
    {
        uint? version=null;
        string? texture=null;
        bool? found=null;
        bool? paletteColor=null;
        string? paletteTexture=null;
        try
        {
            if(data.Length<60)throw new InvalidDataException("Cabeçalho de material truncado.");
            bool effect=data[..4].SequenceEqual("BGEM"u8);
            if(!effect&&!data[..4].SequenceEqual("BGSM"u8))throw new InvalidDataException("Assinatura diferente de BGSM/BGEM.");
            version=U32(data,4);
            if(version is 0 or >20)throw new InvalidDataException($"Versão de material fora do domínio: {version}.");
            bool test=Flag(data,42);
            bool twoSides=Flag(data,49);
            uint source=U32(data,33),destination=U32(data,37);
            bool blend=(data[32],source,destination) switch
            {
                (0,_,_)=>false,
                (1,6,7) or (1,6,0) or (1,4,1)=>true,
                _=>throw new InvalidDataException("Modo de mistura alfa desconhecido.")
            };
            int offset=version<10?63:59;
            paletteColor=Flag(data,offset-1);
            if(version>=6)offset++;
            string first=ReadString(data,ref offset);
            if(first.Length>0)texture=first.StartsWith("textures/",StringComparison.OrdinalIgnoreCase) ||
                first.StartsWith("textures\\",StringComparison.OrdinalIgnoreCase)?first:"textures/"+first;
            if(paletteColor==true)
            {
                int paletteOffset=offset;
                if(!effect)for(int i=0;i<2;i++)_ = ReadString(data,ref paletteOffset);
                string palette=ReadString(data,ref paletteOffset);
                if(palette.Length>0)paletteTexture=palette.StartsWith("textures/",StringComparison.OrdinalIgnoreCase) ||
                    palette.StartsWith("textures\\",StringComparison.OrdinalIgnoreCase)?palette:"textures/"+palette;
            }
            if(effect)
            {
                for(int i=0;i<(version>=11?7:4);i++)_ = ReadString(data,ref offset);
                if(version>=10)offset+=5;
                if(Flag(data,offset+2)||Flag(data,offset+4)||Flag(data,offset+5))
                    throw new InvalidDataException("BGEM usa atenuação, paleta alfa ou partículas suaves.");
            }
            double alpha=Scalar(data,28);
            var uvOffset=(Scalar(data,12),Scalar(data,16));
            var uvScale=(Scalar(data,20),Scalar(data,24));
            AlphaMap? opacity=null;
            if(test||blend)
            {
                if(texture is null)throw new InvalidDataException("Material alfa sem caminho DDS.");
                byte[]? bytes=openTexture(texture);
                found=bytes is not null;
                if(bytes is null)throw new InvalidDataException($"DDS ausente: {texture}.");
                opacity=DdsAlphaReader.Read(bytes);
            }
            else if(texture is not null)found=textureExists?.Invoke(texture);
            return new(new SurfaceMaterial{AlphaTest=test,AlphaBlend=blend,AlphaThreshold=data[41],
                Alpha=alpha,UvOffset=uvOffset,UvScale=uvScale,TwoSided=twoSides,AlphaMap=opacity},version,texture,found,paletteColor,paletteTexture);
        }
        catch(Exception exception) when(exception is InvalidDataException or IOException or ArgumentException or OverflowException)
        {
            return new(SurfaceMaterial.Unknown(exception.Message),version,texture,found,paletteColor,paletteTexture);
        }
    }

    public static MaterialRead ReadPbr(byte[] bytes,Func<string,byte[]?> openTexture,Func<string,bool> exists)
    {
        string? texture=null;
        bool? found=null;
        try
        {
            var properties=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            bool material=false;
            foreach(string raw in Encoding.UTF8.GetString(bytes).Split('\n'))
            {
                string line=raw.Trim().TrimStart('\uFEFF');
                if(line.StartsWith('[')){material=line.Equals("[Material]",StringComparison.OrdinalIgnoreCase);continue;}
                if(!material||line.StartsWith(';'))continue;
                int equals=line.IndexOf('=');
                if(equals>0)properties[line[..equals].Trim()]=line[(equals+1)..].Trim();
            }
            if(properties.GetValueOrDefault("Format")!="F4PBR"||properties.GetValueOrDefault("Version")!="1"||
                properties.GetValueOrDefault("Model")!="Standard"||properties.GetValueOrDefault("BaseColorFactor")!="1,1,1")
                throw new InvalidDataException("Parâmetros F4PBR de cor não suportados.");
            texture=properties.GetValueOrDefault("BaseColorTexture");
            if(string.IsNullOrWhiteSpace(texture))throw new InvalidDataException("F4PBR sem textura base.");
            var (test,blend)=properties.GetValueOrDefault("AlphaMode") switch
            {
                "Opaque"=>(false,false),
                "Mask"=>(true,false),
                "Blend" or "Coverage"=>(false,true),
                _=>throw new InvalidDataException("Modo alfa F4PBR não suportado.")
            };
            int threshold=0;
            if(test)
            {
                if(!double.TryParse(properties.GetValueOrDefault("AlphaCutoff"),System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out double cutoff)||!double.IsFinite(cutoff)||cutoff is <0 or >1)
                    throw new InvalidDataException("Limiar F4PBR inválido.");
                threshold=(int)Math.Round(cutoff*255);
            }
            found=exists(texture);
            var alpha=test||blend?DdsAlphaReader.Read(openTexture(texture)??throw new InvalidDataException($"DDS F4PBR ausente: {texture}.")):null;
            return new(new SurfaceMaterial {AlphaTest=test,AlphaBlend=blend,AlphaThreshold=threshold,AlphaMap=alpha,
                TwoSided=properties.GetValueOrDefault("TwoSided") switch {"0"=>false,"1"=>true,_=>null}},1,texture,found,false);
        }
        catch(Exception error) when(error is IOException or InvalidDataException or ArgumentException or OverflowException)
        { return new(SurfaceMaterial.Unknown(error.Message),null,texture,found,false); }
    }

    private static string ReadString(ReadOnlySpan<byte> data,ref int offset)
    {
        if(offset<0||offset>data.Length-4)throw new InvalidDataException("Caminho de textura truncado.");
        uint count=U32(data,offset);
        offset+=4;
        if(count==0||count>data.Length-offset||data[offset+(int)count-1]!=0)
            throw new InvalidDataException("Comprimento ou terminador inválido no caminho de textura.");
        string value=Encoding.UTF8.GetString(data.Slice(offset,(int)count-1));
        offset+=(int)count;
        return value;
    }
    private static bool Flag(ReadOnlySpan<byte> data,int offset)
    {
        if(offset>=data.Length||data[offset]>1)throw new InvalidDataException("Flag de material inválida.");
        return data[offset]!=0;
    }
    private static uint U32(ReadOnlySpan<byte> data,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    private static double Scalar(ReadOnlySpan<byte> data,int offset)
    {
        float value=BitConverter.UInt32BitsToSingle(U32(data,offset));
        if(!float.IsFinite(value))throw new InvalidDataException("Valor de material não finito.");
        return value;
    }
}
