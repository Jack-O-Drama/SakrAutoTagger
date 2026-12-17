using System.IO.Compression;
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Archives;

namespace Anatomy.GameData;

public sealed record ResourceOrigin(string Layer, string File, string? Entry)
{
    public bool Archived => Entry is not null;
    private const int Limit = 256 * 1024 * 1024;

    public byte[] Read()
    {
        if (Entry is not null) return ReadArchived();
        using var stream = System.IO.File.OpenRead(File);
        if (stream.Length > Limit) throw new InvalidDataException($"Recurso excede {Limit} bytes: {File}.");
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private byte[] ReadArchived()
    {
        if (ArchiveIndex is null) throw new InvalidDataException("Origem BA2 sem índice.");
        return ArchiveIndex.Read(Entry!);
    }
    internal Ba2Archive? ArchiveIndex { get; init; }
}

/// <summary>Mutagen identifica os nomes. O layout dos registros fornece apenas localizadores de payload.</summary>
internal sealed class Ba2Archive
{
    private const int MaxPayload = 256 * 1024 * 1024;
    private readonly string file;
    private readonly Dictionary<string,Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> Keys => entries.Keys;
    private sealed record Chunk(long Offset, uint Packed, uint Size, ushort FirstMip=0, ushort LastMip=0);
    private sealed record Entry(Chunk[] Chunks, ushort Width=0, ushort Height=0, byte Format=0, byte Mips=0, bool Cube=false);

    public Ba2Archive(string file)
    {
        this.file=file;
        using var stream=File.OpenRead(file);
        using var input=new BinaryReader(stream);
        if (!input.ReadBytes(4).AsSpan().SequenceEqual("BTDX"u8)) throw new InvalidDataException("Assinatura BA2 inválida.");
        uint version=input.ReadUInt32();
        string type=Encoding.ASCII.GetString(input.ReadBytes(4));
        uint count=input.ReadUInt32();
        long names=input.ReadInt64();
        if (version is not (1 or 7 or 8) || type is not ("GNRL" or "DX10"))
            throw new InvalidDataException($"Layout BA2 não suportado: {type}/{version}.");
        if (count>2_000_000 || (count!=0 && (names<24 || names>=stream.Length)))
            throw new InvalidDataException("Índice BA2 fora dos limites.");
        var mutagen = Archive.CreateReader(GameRelease.Fallout4, file).Files
            .Select(entry=>VirtualPath.Normalize(entry.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (mutagen.Count!=count) throw new InvalidDataException("Índice Mutagen diverge da contagem BA2.");
        if (count==0) return;
        stream.Position=names;
        var records=new string[count];
        for (int i=0;i<records.Length;i++)
        {
            int length=input.ReadUInt16();
            byte[] text=input.ReadBytes(length);
            if (text.Length!=length) throw new InvalidDataException("Nome BA2 truncado.");
            records[i]=VirtualPath.Normalize(Encoding.UTF8.GetString(text));
            if (!mutagen.Contains(records[i])) throw new InvalidDataException($"Nome ausente no índice Mutagen: {records[i]}.");
        }
        stream.Position=24;
        for (int i=0;i<records.Length;i++)
        {
            Entry entry;
            if (type=="GNRL")
            {
                stream.Position+=16;
                var chunk=new Chunk(input.ReadInt64(),input.ReadUInt32(),input.ReadUInt32());
                _=input.ReadUInt32();
                entry=new([chunk]);
            }
            else
            {
                stream.Position+=13;
                int chunkCount=input.ReadByte();
                int chunkSize=input.ReadUInt16();
                ushort height=input.ReadUInt16(), width=input.ReadUInt16();
                byte mips=input.ReadByte(), format=input.ReadByte();
                bool cube=(input.ReadUInt16()&1)!=0;
                if(chunkCount==0||chunkSize!=24||width==0||height==0||mips==0)
                    throw new InvalidDataException("Cabeçalho de textura BA2 inválido.");
                var chunks=new Chunk[chunkCount];
                for(int j=0;j<chunks.Length;j++)
                {
                    chunks[j]=new(input.ReadInt64(),input.ReadUInt32(),input.ReadUInt32(),input.ReadUInt16(),input.ReadUInt16());
                    _=input.ReadUInt32();
                }
                entry=new(chunks,width,height,format,mips,cube);
            }
            if(stream.Position>names) throw new InvalidDataException("Registros BA2 invadem a tabela de nomes.");
            foreach(var chunk in entry.Chunks)
            {
                uint stored=chunk.Packed==0?chunk.Size:chunk.Packed;
                if(chunk.Offset<24 || chunk.Offset>names || stored>names-chunk.Offset)
                    throw new InvalidDataException($"Payload BA2 fora do arquivo: {records[i]}.");
            }
            entries.Add(records[i],entry);
        }
    }

    public byte[] Read(string key)
    {
        var entry=entries[key];
        var chunks=entry.Chunks;
        if (entry.Width>0)
        {
            if(entry.Cube) throw new InvalidDataException($"Cubemap BA2 não é um DDS 2D suportado: {key}.");
            int expected=0;
            foreach(var part in chunks)
            {
                if(part.FirstMip!=expected||part.LastMip<part.FirstMip||part.LastMip>=entry.Mips)
                    throw new InvalidDataException($"Intervalo de mips BA2 inválido: {key}.");
                expected=part.LastMip+1;
            }
            if (expected!=entry.Mips) throw new InvalidDataException($"Mips BA2 incompletos: {key}.");
        }
        long total=chunks.Sum(c=>(long)c.Size)+(entry.Width==0?0:148);
        if(total>MaxPayload || chunks.Any(c=>c.Packed>MaxPayload)) throw new InvalidDataException($"Payload BA2 excede o limite: {key}.");
        using var stream=File.OpenRead(file);
        using var output=new MemoryStream((int)total);
        if(entry.Width!=0) WriteDdsHeader(output,entry);
        foreach(var chunk in chunks)
        {
            stream.Position=chunk.Offset;
            byte[] stored=new byte[chunk.Packed==0?chunk.Size:chunk.Packed];
            stream.ReadExactly(stored);
            if(chunk.Packed==0) { output.Write(stored); continue; }
            using var inflater=new ZLibStream(new MemoryStream(stored,writable:false),CompressionMode.Decompress);
            byte[] data=new byte[chunk.Size];
            inflater.ReadExactly(data);
            if(inflater.ReadByte()!=-1) throw new InvalidDataException($"Tamanho descomprimido diverge: {key}.");
            output.Write(data);
        }
        return output.ToArray();
    }

    private static void WriteDdsHeader(Stream output,Entry entry)
    {
        using var header=new BinaryWriter(output,Encoding.ASCII,leaveOpen:true);
        header.Write("DDS "u8);
        header.Write(124u);
        header.Write(0x00021007u);
        header.Write((uint)entry.Height);
        header.Write((uint)entry.Width);
        header.Write(0u); header.Write(0u); header.Write((uint)entry.Mips);
        header.Write(new byte[44]);
        header.Write(32u); header.Write(4u); header.Write("DX10"u8);
        header.Write(new byte[20]); header.Write(entry.Mips>1?0x00401008u:0x00001000u);
        header.Write(new byte[16]);
        header.Write((uint)entry.Format); header.Write(3u); header.Write(0u); header.Write(1u); header.Write(0u);
    }
}
