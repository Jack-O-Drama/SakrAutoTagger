using Anatomy.Contracts;
using System.Buffers.Binary;
using System.IO.Compression;

internal static class AlphaPng
{
    public static void Write(string path,AlphaMap alpha)
    {
        double scale=Math.Min(1,1024.0/Math.Max(alpha.Width,alpha.Height));
        int w=Math.Max(1,(int)Math.Round(alpha.Width*scale,MidpointRounding.AwayFromZero));
        int h=Math.Max(1,(int)Math.Round(alpha.Height*scale,MidpointRounding.AwayFromZero));
        using var output=new FileStream(path,FileMode.CreateNew);
        output.Write(new byte[]{137,80,78,71,13,10,26,10});
        Span<byte> header=stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header,w);
        BinaryPrimitives.WriteInt32BigEndian(header[4..],h);
        header[8]=8;
        Chunk(output,"IHDR"u8,header);
        using var compressed=new MemoryStream();
        using(var deflate=new ZLibStream(compressed,CompressionLevel.Optimal,leaveOpen:true))
        {
            var row=new byte[w+1];
            for(int y=0;y<h;y++)
            {
                for(int x=0;x<w;x++)
                    row[x+1]=alpha[(int)((x+0.5)*alpha.Width/w),(int)((y+0.5)*alpha.Height/h)];
                deflate.Write(row);
            }
        }
        Chunk(output,"IDAT"u8,compressed.GetBuffer().AsSpan(0,(int)compressed.Length));
        Chunk(output,"IEND"u8,[]);
    }
    private static void Chunk(Stream output,ReadOnlySpan<byte> type,ReadOnlySpan<byte> bytes)
    {
        Span<byte> buffer=stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer,bytes.Length);
        output.Write(buffer);
        output.Write(type);
        output.Write(bytes);
        uint crc=uint.MaxValue;
        foreach(byte value in type)crc=CrcTable[(crc^value)&255]^(crc>>8);
        foreach(byte value in bytes)crc=CrcTable[(crc^value)&255]^(crc>>8);
        BinaryPrimitives.WriteUInt32BigEndian(buffer,~crc);
        output.Write(buffer);
    }
    private static readonly uint[] CrcTable=Enumerable.Range(0,256).Select(i=>
    {
        uint value=(uint)i;
        for(int bit=0;bit<8;bit++)value=(value>>1)^((value&1)==0?0u:0xedb88320u);
        return value;
    }).ToArray();
}
