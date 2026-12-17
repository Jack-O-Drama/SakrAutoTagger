using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

internal static class T3Parity
{
    public static void Verify(string reference,string export)
    {
        using var zip=ZipFile.OpenRead(reference);
        var produced=new Dictionary<string,(string Folder,JsonElement Metadata)>(StringComparer.OrdinalIgnoreCase);
        foreach(string dir in Directory.EnumerateDirectories(Path.Combine(export,"geometria")))
        {
            using var metadata=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"meta.json")));
            produced.Add(Key(metadata.RootElement),(dir,metadata.RootElement.Clone()));
        }
        var checkedRecords=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int bins=0,alphaCount=0;
        double maxDelta=0;
        foreach(var entry in zip.Entries.Where(x=>x.FullName.StartsWith("geometria/",StringComparison.Ordinal)
            &&x.FullName.EndsWith("/meta.json",StringComparison.Ordinal)&&x.FullName.Count(c=>c=='/')==2))
        {
            using var stream=entry.Open();
            using var metadata=JsonDocument.Parse(stream);
            var referenceMeta=metadata.RootElement;
            string key=Key(referenceMeta);
            if(!produced.TryGetValue(key,out var actual)||!checkedRecords.Add(key))
                throw new InvalidDataException($"Identidade ausente ou duplicada: {key}.");
            if(Text(referenceMeta,"sourceSha256")!=Text(actual.Metadata,"sourceSha256"))
                throw new InvalidDataException($"NIF de origem divergente: {key}.");
            var oldShapes=referenceMeta.GetProperty("shapes");
            var newShapes=actual.Metadata.GetProperty("shapes");
            if(oldShapes.GetArrayLength()!=newShapes.GetArrayLength())throw new InvalidDataException($"Contagem de shapes diverge: {key}.");
            for(int i=0;i<oldShapes.GetArrayLength();i++)
            {
                var a=oldShapes[i];
                var b=newShapes[i];
                if(Text(a,"name")!=Text(b,"name")||a.GetProperty("bindAgree").GetInt32()!=b.GetProperty("bindAgree").GetInt32())
                    throw new InvalidDataException($"Nome ou concordância do shape diverge: {key}/{i}.");
                for(int axis=0;axis<3;axis++)
                    maxDelta=Math.Max(maxDelta,Math.Abs(a.GetProperty("bindOffset")[axis].GetDouble()-b.GetProperty("bindOffset")[axis].GetDouble()));
                string prefix=entry.FullName[..^"meta.json".Length];
                using var bin=zip.GetEntry(prefix+$"shape_{i}.bin")?.Open()??throw new InvalidDataException($"Binário de referência ausente: {key}/{i}.");
                using var candidate=File.OpenRead(Path.Combine(actual.Folder,$"shape_{i}.bin"));
                if(!SHA256.HashData(bin).AsSpan().SequenceEqual(SHA256.HashData(candidate)))
                    throw new InvalidDataException($"Binário divergente: {key}/{i}.");
                bins++;
                var png=zip.GetEntry(prefix+$"alpha_{i}.png");
                var candidatePng=Path.Combine(actual.Folder,$"alpha_{i}.png");
                if((png is not null)!=File.Exists(candidatePng))
                    throw new InvalidDataException($"Presença de mapa alfa diverge: {key}/{i}.");
                if(png is not null)
                {
                    using var previous=png.Open();
                    using var current=File.OpenRead(candidatePng);
                    if(!Pixels(previous).AsSpan().SequenceEqual(Pixels(current)))
                        throw new InvalidDataException($"Pixels do mapa alfa divergem: {key}/{i}.");
                    alphaCount++;
                }
            }
        }
        if(produced.Count!=46||checkedRecords.Count!=46||bins!=151||alphaCount!=52||maxDelta>0.0001)
            throw new InvalidDataException("Contagens ou bind fora da referência T3.");
        Console.WriteLine(JsonSerializer.Serialize(new { armors=checkedRecords.Count, shapesWithIdenticalSha256=bins,
            alphaWithIdenticalPixels=alphaCount, largestBindOffsetDelta=maxDelta }));
    }

    // Ambos os exportadores T3 usam PNG cinza de 8 bits, com filtro de linha zero.
    private static byte[] Pixels(Stream png)
    {
        using var reader=new BinaryReader(png);
        if(!reader.ReadBytes(8).AsSpan().SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
            throw new InvalidDataException("Assinatura PNG inválida.");
        using var compressed=new MemoryStream();
        int width=0,height=0;
        while(true)
        {
            int length=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(4));
            if(length<0||length>8_388_608)throw new InvalidDataException("Chunk PNG inválido.");
            byte[] type=reader.ReadBytes(4), contents=reader.ReadBytes(length);
            _=reader.ReadUInt32();
            if(type.AsSpan().SequenceEqual("IEND"u8))break;
            if(type.AsSpan().SequenceEqual("IDAT"u8))compressed.Write(contents);
            if(!type.AsSpan().SequenceEqual("IHDR"u8))continue;
            width=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(contents);
            height=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(contents.AsSpan(4));
            if(width is <1 or >1024||height is <1 or >1024||contents[8]!=8||contents[9]!=0||contents[12]!=0)
                throw new InvalidDataException("Layout PNG inesperado.");
        }
        compressed.Position=0;
        using var expanded=new ZLibStream(compressed,CompressionMode.Decompress);
        var pixels=new byte[checked((width+1)*height)];
        expanded.ReadExactly(pixels);
        if(expanded.ReadByte()!=-1)throw new InvalidDataException("PNG com bytes de pixel excedentes.");
        // Inclui as dimensões para diferenciar linhas reorganizadas com o mesmo comprimento total.
        return BitConverter.GetBytes(width).Concat(BitConverter.GetBytes(height)).Concat(pixels).ToArray();
    }

    private static string Key(JsonElement data)=>Text(data,"plugin")+"|"+Text(data,"local");
    private static string? Text(JsonElement data,string field)=>data.GetProperty(field).GetString();
}
