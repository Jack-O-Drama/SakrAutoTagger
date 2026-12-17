using Anatomy.Formats;
using Anatomy.GameData;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

internal sealed record ColorAudit(string DdsSha256,string? LutSha256,string ReferenceSha256,int Width,int Height,double[] MeanAbsoluteError);
internal sealed record ReviewImage(byte[]? Bytes,string? Issue,bool PaletteApplied=false,ColorAudit? Audit=null);

internal sealed class ReviewColors : IDisposable
{
    private readonly string converter;
    private readonly string scratch;
    private readonly ProfileSnapshot snapshot;
    private readonly bool audit;
    private readonly Dictionary<(string,float?),ReviewImage> cache=new();

    public ReviewColors(string converter,string output,ProfileSnapshot snapshot,bool audit=false)
    {
        this.converter=Path.GetFullPath(converter);
        if(!File.Exists(this.converter))throw new FileNotFoundException("texconv não encontrado.");
        this.snapshot=snapshot;
        this.audit=audit;
        scratch=Path.Combine(output,".color-work");
        Directory.CreateDirectory(scratch);
    }

    public ReviewImage Read(MaterialRead material,float? paletteIndex)
    {
        if(material.Texture is null)return new(null,"Material sem textura de cor identificada.");
        if(material.PaletteColor is null)return new(null,"Flag de paleta não identificada.");
        return Read(material.Texture,material.PaletteColor.Value,material.PaletteTexture,paletteIndex);
    }

    public ReviewImage Read(string texture,bool usePalette=false,string? palette=null,float? paletteIndex=null)
    {
        if(usePalette&&(palette is null||paletteIndex is null||!float.IsFinite(paletteIndex.Value)||paletteIndex.Value is <0 or >1))
            return new(null,"Paleta ativa sem LUT ou índice verificável.");
        var key=(texture+"|"+(usePalette?palette:""),usePalette?paletteIndex:null);
        if(cache.TryGetValue(key,out var previous))return previous;
        string input=Path.Combine(scratch,"diffuse.dds"),lut=Path.Combine(scratch,"palette.dds");
        string source=Path.Combine(scratch,"diffuse.ppm"),jpeg=Path.Combine(scratch,"preview.jpg");
        string decoded=Path.Combine(scratch,"decoded.rgb");
        ReviewImage result;
        try
        {
            byte[] dds=ReadTexture(texture);
            var (w,h)=Dimensions(dds);
            File.WriteAllBytes(input,dds);
            DecodeDds(input,w,h);
            string? lutHash=null;
            if(usePalette)
            {
                var paletteBytes=ReadTexture(palette!);
                var (pw,ph)=Dimensions(paletteBytes);
                File.WriteAllBytes(lut,paletteBytes);
                DecodeDds(lut,pw,ph);
                var color=ReadPpm(source);
                var ramp=ReadPpm(Path.Combine(scratch,"palette.ppm"));
                ApplyPalette(color,ramp,paletteIndex!.Value);
                using(var ppm=File.Create(source))
                {
                    ppm.Write(Encoding.ASCII.GetBytes($"P6\n{color.Width} {color.Height}\n255\n"));
                    ppm.Write(color.Rgb);
                }
                if(audit)lutHash=Digest(paletteBytes);
            }
            Run("ffmpeg",["-nostdin","-loglevel","error","-y","-i",source,"-frames:v","1",
                "-c:v","mjpeg","-pix_fmt","yuvj444p","-q:v","2","-threads","1",jpeg]);
            ColorAudit? comparison=null;
            if(audit)
            {
                Run("ffmpeg",["-nostdin","-loglevel","error","-y","-i",jpeg,"-frames:v","1",
                    "-pix_fmt","rgb24","-threads","1","-f","rawvideo",decoded]);
                var reference=ReadPpm(source);
                var actual=File.ReadAllBytes(decoded);
                if(reference.Width!=w||reference.Height!=h||actual.Length!=reference.Rgb.Length)
                    throw new InvalidDataException("Tamanho divergente na leitura da cor JPEG.");
                var total=new long[3];
                for(int i=0;i<actual.Length;i++)total[i%3]+=Math.Abs(actual[i]-reference.Rgb[i]);
                comparison=new(Digest(dds),lutHash,Digest(reference.Rgb),w,h,
                    total.Select(value=>value/(double)(w*h)).ToArray());
            }
            result=new(File.ReadAllBytes(jpeg),null,usePalette,comparison);
        }
        catch(Exception exception) when(exception is IOException or InvalidDataException or ArgumentException or
               OverflowException or System.ComponentModel.Win32Exception or TimeoutException)
        { result=new(null,exception.Message); }
        finally
        {
            foreach(string name in new[]{"diffuse.dds","diffuse.ppm","palette.dds","palette.ppm","preview.jpg","decoded.rgb"})
                File.Delete(Path.Combine(scratch,name));
        }
        if(cache.Count==128)cache.Remove(cache.Keys.First());
        cache.Add(key,result);
        return result;
    }

    private byte[] ReadTexture(string path) => snapshot.Resolve(path)?.Winner.Read()
        ?? throw new InvalidDataException($"DDS de cor ausente: {path}.");

    private static string Digest(byte[] bytes)=>Convert.ToHexStringLower(SHA256.HashData(bytes));

    private void DecodeDds(string input,int width,int height)
    {
        // Preserve the RGB of transparent pixels while filtering, then discard alpha in the PPM.
        Run(converter,["-nologo","-y","--ignore-mips","-ft","ppm","-sepalpha","-swizzle","rgb1",
            "-f","R8G8B8A8_UNORM","-w",width.ToString(CultureInfo.InvariantCulture),
            "-h",height.ToString(CultureInfo.InvariantCulture),"-o",scratch,input]);
    }

    private void Run(string executable,IEnumerable<string> arguments)
    {
        var start=new ProcessStartInfo(executable)
        {
            CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=scratch,
            RedirectStandardOutput=true,RedirectStandardError=true
        };
        foreach(string arg in arguments)start.ArgumentList.Add(arg);
        string name=Path.GetFileName(executable);
        using var process=Process.Start(start)??throw new IOException($"Falha ao iniciar {name}.");
        var stdout=process.StandardOutput.ReadToEndAsync();
        var stderr=process.StandardError.ReadToEndAsync();
        if(!process.WaitForExit(30_000))
        {
            process.Kill(entireProcessTree:true);
            process.WaitForExit();
            throw new TimeoutException($"{name} excedeu 30 segundos.");
        }
        if(process.ExitCode!=0)
            throw new InvalidDataException($"{name}, código {process.ExitCode}: "+
                (stderr.GetAwaiter().GetResult()+stdout.GetAwaiter().GetResult()).Trim());
    }

    private static (int Width,int Height) Dimensions(byte[] data)
    {
        if(data.Length<128||!data.AsSpan(0,4).SequenceEqual("DDS "u8))throw new InvalidDataException("DDS de cor inválido.");
        int w=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(16)),h=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        if(w is <1 or >16384||h is <1 or >16384||(long)w*h>67_108_864)throw new InvalidDataException("Dimensões DDS de cor inválidas.");
        double scale=Math.Min(1,1024d/Math.Max(w,h));
        return(Math.Max(1,(int)Math.Round(w*scale)),Math.Max(1,(int)Math.Round(h*scale)));
    }

    private sealed record RgbImage(int Width,int Height,byte[] Rgb);
    private static RgbImage ReadPpm(string file)
    {
        byte[] data=File.ReadAllBytes(file);
        int cursor=0;
        string Token()
        {
            while(cursor<data.Length)
            {
                if(data[cursor]=='#') { while(cursor<data.Length&&data[cursor]!='\n')cursor++; }
                else if(data[cursor]<=32)cursor++;
                else break;
            }
            int start=cursor;
            while(cursor<data.Length&&data[cursor]>32)cursor++;
            return Encoding.ASCII.GetString(data,start,cursor-start);
        }
        if(Token()!="P6"||!int.TryParse(Token(),out int w)||!int.TryParse(Token(),out int h)||Token()!="255"||
           w is <1 or >1024||h is <1 or >1024||cursor>=data.Length||data[cursor]>32)
            throw new InvalidDataException("PPM intermediário inválido.");
        if(data[cursor++]=='\r'&&cursor<data.Length&&data[cursor]=='\n')cursor++;
        if(data.Length-cursor!=3*w*h)throw new InvalidDataException("PPM intermediário truncado.");
        return new(w,h,data[cursor..]);
    }

    private static void ApplyPalette(RgbImage image,RgbImage palette,float row)
    {
        // O canal verde da textura base seleciona U. O índice de remapeamento seleciona V.
        double y=Math.Clamp(row*palette.Height-0.5,0,palette.Height-1);
        int y0=(int)y,y1=Math.Min(y0+1,palette.Height-1);
        double fy=y-y0;
        for(int pixel=0;pixel<image.Rgb.Length;pixel+=3)
        {
            double x=Math.Clamp(image.Rgb[pixel+1]/255d*palette.Width-0.5,0,palette.Width-1);
            int x0=(int)x,x1=Math.Min(x0+1,palette.Width-1);
            double fx=x-x0;
            for(int c=0;c<3;c++)
            {
                double above=palette.Rgb[3*(y0*palette.Width+x0)+c]*(1-fx)+palette.Rgb[3*(y0*palette.Width+x1)+c]*fx;
                double below=palette.Rgb[3*(y1*palette.Width+x0)+c]*(1-fx)+palette.Rgb[3*(y1*palette.Width+x1)+c]*fx;
                image.Rgb[pixel+c]=(byte)Math.Round(above*(1-fy)+below*fy);
            }
        }
    }

    public void Dispose()=>Directory.Delete(scratch);
}
