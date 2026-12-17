using Anatomy.Contracts;
using System.Buffers.Binary;
using System.Numerics;

namespace Anatomy.Formats;

public static class DdsAlphaReader
{
    private enum Compression { None, Bc1, Bc2, Bc3, Bc7, Opaque8, Opaque16 }
    private readonly record struct Layout(Compression Compression, int Bits=0, uint Mask=0);
    public static AlphaMap Read(ReadOnlySpan<byte> dds)
    {
        if(dds.Length<128 || !dds[..4].SequenceEqual("DDS "u8) || U32(dds,4)!=124 || U32(dds,76)!=32)
            throw new InvalidDataException("Cabeçalho DDS inválido ou truncado.");
        uint width=U32(dds,16), height=U32(dds,12);
        if(width is 0 or >16384 || height is 0 or >16384 || (long)width*height>67_108_864)
            throw new InvalidDataException("Dimensões DDS fora dos limites.");
        if((U32(dds,112)&0x200200)!=0 || U32(dds,24)>1)
            throw new InvalidDataException("DDS cúbico ou volumétrico fora do domínio do mapa alfa.");
        int payloadOffset=128;
        uint flags=U32(dds,80);
        Layout layout;
        if((flags&4)!=0)
        {
            var fourcc=dds.Slice(84,4);
            if(fourcc.SequenceEqual("DX10"u8))
            {
                if(dds.Length<148 || U32(dds,132)!=3 || (U32(dds,136)&4)!=0 || U32(dds,140)!=1)
                    throw new InvalidDataException("Cabeçalho DX10 truncado ou DDS fora do domínio 2D.");
                layout=FromDxgi(U32(dds,128));
                payloadOffset=148;
            }
            else if(fourcc.SequenceEqual("DXT1"u8))layout=new(Compression.Bc1);
            else if(fourcc.SequenceEqual("DXT2"u8)||fourcc.SequenceEqual("DXT3"u8))layout=new(Compression.Bc2);
            else if(fourcc.SequenceEqual("DXT4"u8)||fourcc.SequenceEqual("DXT5"u8))layout=new(Compression.Bc3);
            else throw new InvalidDataException("FourCC DDS sem leitor de alfa.");
        }
        else
        {
            int bits=checked((int)U32(dds,88));
            if(bits is not (8 or 16 or 24 or 32))throw new InvalidDataException("Tamanho de pixel DDS não suportado.");
            uint mask=(flags&3)!=0?U32(dds,104):0;
            if(mask==0&&(flags&2)!=0)mask=bits==32?uint.MaxValue:(1u<<bits)-1;
            layout=new(Compression.None,bits,mask);
        }

        var payload=dds[payloadOffset..];
        int w=(int)width,h=(int)height;
        byte[] alpha=new byte[w*h];
        if(layout.Compression==Compression.None)
        {
            int step=layout.Bits/8;
            int tight=checked(w*step);
            int pitch=(U32(dds,8)&8)!=0?checked((int)U32(dds,20)):tight;
            if(pitch<tight || (long)pitch*(h-1)+tight>payload.Length)throw new InvalidDataException("Pixels DDS truncados.");
            uint mask=layout.Mask;
            int shift=mask==0?0:BitOperations.TrailingZeroCount(mask);
            uint max=mask>>shift;
            if(max!=0 && ((max & ((ulong)max+1))!=0 || (layout.Bits<32 && mask>>layout.Bits!=0)))
                throw new InvalidDataException("Máscara alfa DDS inválida.");
            if(max==0) Array.Fill(alpha,(byte)255);
            else for(int y=0;y<h;y++)
                for(int x=0;x<w;x++)
                {
                    int offset=y*pitch+x*step;
                    uint pixel=0;
                    for(int b=0;b<step;b++)pixel|=(uint)payload[offset+b]<<(8*b);
                    alpha[y*w+x]=(byte)((((pixel&mask)>>shift)*255UL+max/2)/max);
                }
        }
        else
        {
            int size=layout.Compression is Compression.Bc1 or Compression.Opaque8?8:16;
            int columns=(w+3)/4,rows=(h+3)/4;
            if((long)columns*rows*size>payload.Length)throw new InvalidDataException("Blocos DDS truncados.");
            Span<byte> block=stackalloc byte[16];
            for(int y=0;y<rows;y++)
                for(int x=0;x<columns;x++)
                {
                    var input=payload.Slice((y*columns+x)*size,size);
                    switch(layout.Compression)
                    {
                        case Compression.Bc1: Bc1(input,block);break;
                        case Compression.Bc2: Bc2(input,block);break;
                        case Compression.Bc3: Bc3(input,block);break;
                        case Compression.Bc7: Bc7Alpha.Decode(input,block);break;
                        default: block.Fill(255);break;
                    }
                    for(int row=0;row<4&&4*y+row<h;row++)
                    {
                        int copy=Math.Min(4,w-4*x);
                        block.Slice(4*row,copy).CopyTo(alpha.AsSpan((4*y+row)*w+4*x,copy));
                    }
                }
        }
        return new(w,h,alpha);
    }

    private static Layout FromDxgi(uint format)=>format switch
    {
        70 or 71 or 72=>new(Compression.Bc1),
        73 or 74 or 75=>new(Compression.Bc2),
        76 or 77 or 78=>new(Compression.Bc3),
        79 or 80 or 81=>new(Compression.Opaque8),
        82 or 83 or 84 or 94 or 95 or 96=>new(Compression.Opaque16),
        97 or 98 or 99=>new(Compression.Bc7),
        27 or 28 or 29 or 87 or 90 or 91=>new(Compression.None,32,0xff000000),
        88 or 92 or 93 or 67=>new(Compression.None,32),
        24 or 25=>new(Compression.None,32,0xc0000000),
        115=>new(Compression.None,16,0xf000),
        86=>new(Compression.None,16,0x8000),
        85=>new(Compression.None,16),
        65=>new(Compression.None,8,255),
        60 or 61 or 62 or 63 or 64=>new(Compression.None,8),
        _=>throw new InvalidDataException($"DXGI {format} sem leitor de alfa.")
    };

    private static void Bc1(ReadOnlySpan<byte> input,Span<byte> alpha)
    {
        uint indices=U32(input,4);
        bool transparent=BinaryPrimitives.ReadUInt16LittleEndian(input)<=BinaryPrimitives.ReadUInt16LittleEndian(input[2..]);
        for(int i=0;i<16;i++)alpha[i]=(byte)(transparent&&((indices>>(2*i))&3)==3?0:255);
    }
    private static void Bc2(ReadOnlySpan<byte> input,Span<byte> alpha)
    {
        for(int i=0;i<16;i++)alpha[i]=(byte)(((input[i/2]>>((i%2)*4))&15)*17);
    }
    private static void Bc3(ReadOnlySpan<byte> input,Span<byte> alpha)
    {
        Span<byte> table=stackalloc byte[8];
        table[0]=input[0];table[1]=input[1];
        if(table[0]>table[1])
            for(int i=1;i<=6;i++)table[i+1]=(byte)(((7-i)*table[0]+i*table[1])/7);
        else
        {
            for(int i=1;i<=4;i++)table[i+1]=(byte)(((5-i)*table[0]+i*table[1])/5);
            table[6]=0;table[7]=255;
        }
        ulong indices=(ulong)U32(input,2) | ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(input[6..])<<32);
        for(int i=0;i<16;i++)alpha[i]=table[(int)((indices>>(3*i))&7)];
    }
    private static uint U32(ReadOnlySpan<byte> data,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
}
