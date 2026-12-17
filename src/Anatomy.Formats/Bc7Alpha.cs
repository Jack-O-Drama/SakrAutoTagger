using System.Numerics;

namespace Anatomy.Formats;

internal static class Bc7Alpha
{
    internal static readonly ushort[] Partitions =
    [
        0xcccc,0x8888,0xeeee,0xecc8,0xc880,0xfeec,0xfec8,0xec80,0xc800,0xffec,0xfe80,0xe800,0xffe8,0xff00,0xfff0,0xf000,
        0xf710,0x008e,0x7100,0x08ce,0x008c,0x7310,0x3100,0x8cce,0x088c,0x3110,0x6666,0x366c,0x17e8,0x0ff0,0x718e,0x399c,
        0xaaaa,0xf0f0,0x5a5a,0x33cc,0x3c3c,0x55aa,0x9696,0xa55a,0x73ce,0x13c8,0x324c,0x3bdc,0x6996,0xc33c,0x9966,0x0660,
        0x0272,0x04e4,0x4e40,0x2720,0xc936,0x936c,0x39c6,0x639c,0x9336,0x9cc6,0x817e,0xe718,0xccf0,0x0fcc,0x7744,0xee22
    ];
    internal static readonly byte[] Anchors =
    [
        15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,2,8,2,2,8,8,15,2,8,2,2,8,8,2,2,
        15,15,6,8,2,8,15,15,2,8,2,2,2,15,15,6,6,2,6,8,15,15,2,2,15,15,15,15,15,2,2,15
    ];
    internal static readonly byte[][] Weights =
        [[],[],[0,21,43,64],[0,9,18,27,37,46,55,64],[0,4,9,13,17,21,26,30,34,38,43,47,51,55,60,64]];

    public static void Decode(ReadOnlySpan<byte> input,Span<byte> output)
    {
        if(input[0]==0)throw new InvalidDataException("Bloco BC7 sem modo.");
        int mode=BitOperations.TrailingZeroCount((uint)input[0]);
        if(mode<4) { output.Fill(255);return; }
        if(mode==7)
        {
            int partition=Bits(input,8,6), anchor=Anchors[partition];
            for(int i=0;i<16;i++)
            {
                int subset=(Partitions[partition]>>i)&1;
                int left=2*subset;
                int a=Expand(2*Bits(input,74+5*left,5)+Bits(input,94+left,1),6);
                int b=Expand(2*Bits(input,79+5*left,5)+Bits(input,95+left,1),6);
                int index=Bits(input,98+2*i-(i>0?1:0)-(i>anchor?1:0),i==0||i==anchor?1:2);
                output[i]=Mix(a,b,Weights[2][index]);
            }
            return;
        }
        int rotation=mode==6?0:Bits(input,mode+1,2);
        int channelBits=mode switch { 4=>rotation==0?6:5,5=>rotation==0?8:7,_=>7 };
        int endpoints=mode==6?49:rotation>0?8+2*channelBits*(rotation-1):mode==4?38:50;
        int first=Endpoint(input,0,channelBits,endpoints,mode==6);
        int second=Endpoint(input,1,channelBits,endpoints,mode==6);
        int selection=mode==4?Bits(input,7,1):0;
        bool useSecond=mode!=6&&(rotation==0?selection==0:selection==1);
        int indexBits=mode==6?4:useSecond&&mode==4?3:2;
        int indexStart=mode==6?65:(mode==4?50:66)+(useSecond?31:0);
        for(int i=0;i<16;i++)
        {
            int index=Bits(input,indexStart+i*indexBits-(i==0?0:1),indexBits-(i==0?1:0));
            output[i]=Mix(first,second,Weights[indexBits][index]);
        }
    }
    private static int Endpoint(ReadOnlySpan<byte> input,int index,int size,int start,bool pbit)
    {
        int value=Bits(input,start+size*index,size);
        return pbit?2*value+Bits(input,63+index,1):Expand(value,size);
    }
    private static int Expand(int value,int bits)=>(value<<(8-bits))|(value>>(2*bits-8));
    internal static byte Mix(int a,int b,int weight)=>(byte)(((64-weight)*a+weight*b+32)>>6);
    private static int Bits(ReadOnlySpan<byte> input,int bit,int n)
    {
        int index=bit/8;
        int next=index+1<input.Length?input[index+1]:0;
        return ((input[index]|(next<<8))>>(bit%8))&((1<<n)-1);
    }
}
