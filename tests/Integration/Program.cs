using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Anatomy.Formats;
using Anatomy.GameData;
using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;

try
{
    if(args.Length==2&&args[0]=="--nifs")CheckNifs(args[1]);
    else if(args.Length==3&&args[0]=="--bc7")CheckOracle(args[1],args[2]);
    else if(args.Length==3&&args[0]=="--parity-t3")T3Parity.Verify(args[1],args[2]);
    else if(args.Length==1)RunSynthetic(args[0]);
    else throw new ArgumentException("Informe a pasta de fixtures, --nifs <catalog.json> ou --bc7 <dds> <alfa> ou --parity-t3 <zip> <export>.");
    return 0;
}
catch(Exception exception)
{
    Console.Error.WriteLine(exception);
    return 1;
}

static void CheckNifs(string path)
{
    using var file=JsonDocument.Parse(File.ReadAllBytes(path));
    var cache=new Dictionary<string,(int Shapes,bool BindWarning)>(StringComparer.OrdinalIgnoreCase);
    var failures=new List<object>();
    int total=0, opened=0,zero=0,bind=0;
    foreach(var mesh in file.RootElement.EnumerateArray().SelectMany(row=>row.GetProperty("meshes").EnumerateArray()))
    {
        if(!mesh.TryGetProperty("file",out var location)||location.ValueKind!=JsonValueKind.String)continue;
        string resource=location.GetString()!;
        total++;
        try
        {
            if(!cache.TryGetValue(resource,out var values))
            {
                var nif=NifReader.Read(File.ReadAllBytes(resource));
                values=(nif.Shapes.Count,nif.Shapes.Any(shape=>shape.Bind.Warning=="Bind fora dos limites da Phase3."));
                cache.Add(resource,values);
            }
            opened++;
            if(values.Shapes==0)zero++;
            if(values.BindWarning)bind++;
        }
        catch(Exception exception){failures.Add(new { resource,error=exception.Message });}
    }
    Console.WriteLine(JsonSerializer.Serialize(new {total,opened,distinct=cache.Count,zero,bind,failures}));
    Require(total==1124&&opened==total&&cache.Count==1123&&zero==1,"Regressão de leitura dos NIFs.");
}

static void CheckOracle(string dds,string reference)
{
    var alpha=DdsAlphaReader.Read(File.ReadAllBytes(dds));
    byte[] expected=File.ReadAllBytes(reference);
    Require(expected.Length==alpha.Width*alpha.Height,"Dimensão do oráculo.");
    for(int y=0;y<alpha.Height;y++)
        for(int x=0;x<alpha.Width;x++)
            Require(alpha[x,y]==expected[y*alpha.Width+x],$"BC7 diverge em {x},{y}.");
    Console.WriteLine($"BC7: {expected.Length} pixels idênticos ao oráculo.");
}

static void RunSynthetic(string path)
{
    string root=Path.GetFullPath(path);
    string profile=Path.Combine(root,"profiles","Fixture"), data=Path.Combine(root,"Data");
    string low=Path.Combine(root,"mods","Baixo"), high=Path.Combine(root,"mods","Alto"), alt=Path.Combine(root,"mods","Inativo");
    foreach(var folder in new[]{profile,data,low,high,alt,Path.Combine(root,"overwrite")})Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(profile,"modlist.txt"),"+Alto\n+Baixo\n-Inativo\n");
    File.WriteAllText(Path.Combine(profile,"plugins.txt"),"*Base.esm\n*Patch.esp\n");
    File.WriteAllText(Path.Combine(profile,"loadorder.txt"),"Base.esm\nPatch.esp\n");
    File.WriteAllText(Path.Combine(profile,"archives.txt"),"Patch - Main.ba2\nBase - Main.ba2\n");
    var baseKey=ModKey.FromNameAndExtension("Base.esm");
    var patchKey=ModKey.FromNameAndExtension("Patch.esp");
    var baseMod=new Fallout4Mod(baseKey,Fallout4Release.Fallout4);
    var patch=new Fallout4Mod(patchKey,Fallout4Release.Fallout4) { IsSmallMaster=true };
    var addon=new ArmorAddon(new FormKey(baseKey,0x800),Fallout4Release.Fallout4)
    {
        EditorID="FixtureAddon",
        WorldModel=new GenderedItem<Model?>(null,new Model{File="fixtures/missing.nif"})
    };
    var extra=new ArmorAddon(new FormKey(patchKey,0x802),Fallout4Release.Fallout4)
    {
        EditorID="LightAddon",
        WorldModel=new GenderedItem<Model?>(null,new Model{File="fixtures/other.nif"})
    };
    var original=new Armor(new FormKey(baseKey,0x801),Fallout4Release.Fallout4){EditorID="Original"};
    var overrideRecord=new Armor(original.FormKey,Fallout4Release.Fallout4){EditorID="Override"};
    Link(original,addon.FormKey,null);
    Link(overrideRecord,addon.FormKey,1);
    Link(overrideRecord,extra.FormKey,2);
    var ownLight=new Armor(new FormKey(patchKey,0x803),Fallout4Release.Fallout4){EditorID="LightOwn"};
    Link(ownLight,extra.FormKey,null);
    var femaleSwap=new Mutagen.Bethesda.Fallout4.MaterialSwap(new FormKey(baseKey,0x810),Fallout4Release.Fallout4) { EditorID="FixtureFemaleMSWP" };
    femaleSwap.Substitutions.Add(new(){OriginalMaterial=@"Materials\Fixture\Original.bgsm",ReplacementMaterial="fixture/base.bgsm"});
    baseMod.MaterialSwaps.Add(femaleSwap);
    addon.WorldModel!.Female!.MaterialSwap.SetTo(femaleSwap.FormKey);
    var groundSwap=new Mutagen.Bethesda.Fallout4.MaterialSwap(new FormKey(patchKey,0x811),Fallout4Release.Fallout4) { EditorID="FixtureGroundMSWP" };
    groundSwap.Substitutions.Add(new(){OriginalMaterial="fixture/changed.bgsm",ReplacementMaterial="fixture/ground.bgsm"});
    patch.MaterialSwaps.Add(groundSwap);
    var groundModel=new Model();
    groundModel.MaterialSwap.SetTo(groundSwap.FormKey);
    overrideRecord.WorldModel=new GenderedItem<ArmorModel?>(null,new ArmorModel{Model=groundModel});
    var swap=new Mutagen.Bethesda.Fallout4.MaterialSwap(new FormKey(patchKey,0x804),Fallout4Release.Fallout4) { EditorID="FixtureMSWP" };
    swap.Substitutions.Add(new(){OriginalMaterial="fixture/base.bgsm",ReplacementMaterial="fixture/changed.bgsm"});
    var modification=new ArmorModification(new FormKey(patchKey,0x805),Fallout4Release.Fallout4) { EditorID="FixtureOMOD" };
    var property=new ObjectModFormLinkIntProperty<Armor.Property> { Property=Armor.Property.MaterialSwaps };
    property.Record.SetTo(swap.FormKey);
    modification.Properties.Add(property);
    var include=new ObjectTemplateInclude();
    include.Mod.SetTo(modification.FormKey);
    overrideRecord.ObjectTemplates=[new ObjectTemplate<Armor.Property> { Includes=[include],Default=true,AddonIndex=1 }];
    patch.MaterialSwaps.Add(swap);
    patch.ObjectModifications.Add(modification);
    baseMod.ArmorAddons.Add(addon);
    baseMod.Armors.Add(original);
    patch.ArmorAddons.Add(extra);
    patch.Armors.Add(overrideRecord);
    patch.Armors.Add(ownLight);
    baseMod.BeginWrite.ToPath(Path.Combine(low,"Base.esm")).WithNoLoadOrder().Write();
    patch.BeginWrite.ToPath(Path.Combine(high,"Patch.esp")).WithNoLoadOrder().Write();
    File.WriteAllText(Path.Combine(low,"priority.txt"),"low");
    File.WriteAllText(Path.Combine(high,"priority.txt"),"high");
    File.WriteAllText(Path.Combine(alt,"priority.txt"),"selected");
    Directory.CreateDirectory(Path.Combine(alt,"meshes","fixtures"));
    File.WriteAllText(Path.Combine(alt,"meshes","fixtures","other.nif"),"fixture de resolução");
    File.WriteAllText(Path.Combine(root,"overwrite","overwrite.txt"),"override");
    File.WriteAllText(Path.Combine(high,"overwrite.txt"),"mod");
    File.WriteAllText(Path.Combine(low,"loose.txt"),"loose");
    WriteArchive(Path.Combine(low,"Base - Main.ba2"),false,("archive.txt","base"u8.ToArray()));
    WriteArchive(Path.Combine(high,"Patch - Main.ba2"),false,("archive.txt","patch"u8.ToArray()),("loose.txt","archive"u8.ToArray()));
    WriteArchive(Path.Combine(high,"Patch - Textures.ba2"),true,("textures/fixture.dds",[0,0,255,255,255,255,255,255]));

    var snapshot=Mo2Profile.Read(profile,data);
    Require(snapshot.Warnings.Count==0,string.Join(" | ",snapshot.Warnings));
    Require(Text(snapshot,"priority.txt")=="high"&&snapshot.Resolve("priority.txt")!.Losers.Count==1,"Conflito entre mods.");
    Require(Text(snapshot,"overwrite.txt")=="override","Prioridade do overwrite.");
    Require(Text(snapshot,"loose.txt")=="loose"&&snapshot.Resolve("loose.txt")!.Losers[0].Archived,"Solto vence BA2.");
    Require(Text(snapshot,"archive.txt")=="patch","BA2 segue ordem de plugins.");
    Require(Text(Mo2Profile.Read(profile,data,["Inativo"]),"priority.txt")=="selected","Pasta desativada como fonte principal.");
    Require(snapshot.Resolve("meshes/fixtures/missing.nif") is null,"Recurso ausente.");
    var support=Mo2Profile.Read(profile,data,supportingAssets:["Inativo"]);
    Require(Text(support,"priority.txt")=="high"&&support.Resolve("meshes/fixtures/other.nif")?.Winner.Layer=="Inativo",
        "Pasta de apoio é fallback de recursos.");
    Require(PluginReader.Read(Mo2Profile.Read(profile,data,["Inativo"])).Armor.Count==2,
        "Modo por pasta inclui ARMO com mesh substituído por um mod sem plugin.");
    var map=DdsAlphaReader.Read(snapshot.Resolve("textures/fixture.dds")!.Winner.Read());
    Require(map[0,0]==0,"Payload DX10 e BC1 transparente.");
    var plugins=PluginReader.Read(snapshot);
    Require(plugins.Warnings.Count==0,string.Join(" | ",plugins.Warnings));
    var item=plugins.Armor.Single(a=>a.Id.Plugin=="Base.esm");
    Require(item.WinningPlugin=="Patch.esp"&&item.EditorId=="Override","Override ARMO.");
    Require(item.Addons.Count==2&&item.Addons[0].AddonIndex==1&&item.Addons[1].AddonIndex==2,"Todas as ARMA e seus índices.");
    Require(plugins.Armor.Any(a=>a.Id==new RecordId("Patch.esp","000803")),"FormID local de plugin leve.");
    using(var light=Fallout4Mod.CreateFromBinaryOverlay(ModPath.FromPath(Path.Combine(high,"Patch.esp")),Fallout4Release.Fallout4))
        Require(light.IsSmallMaster,"Flag de plugin leve.");
    Require(item.Modifications.Single().Swaps.Single().Replacements.Single().Replacement=="fixture/changed.bgsm","OMOD explícito e MSWP.");
    Require(item.DefaultAddonIndex==1&&item.DefaultSwaps.Count==1,"OBTS seleciona o índice padrão.");
    var effective=MaterialSwaps.Resolve("fixture/original.bgsm",item.Addons[0],item.DefaultSwaps);
    Require(effective.Path=="materials/fixture/changed.bgsm"&&effective.Applied.SequenceEqual(
        new[]{new RecordId("Base.esm","000810"),new RecordId("Patch.esp","000804")}),
        "Aplica o MSWP feminino do master, depois o OMOD padrão, e ignora a troca do modelo no chão.");
    var bare=MaterialSwaps.Resolve("fixture/original.bgsm",item.Addons[0],[]);
    Require(bare.Path=="materials/fixture/base.bgsm"&&bare.Applied.Count==1,"Fallback preserva a troca da ARMA.");
    Require(VirtualPath.Under("meshes","C:/build/Data/MESHES/fixture.nif")=="MESHES/fixture.nif","Caminho virtual de build.");

    Reject(()=>NifReader.Read("Gamebryo File Format, Version 20.2.0.7\n"u8.ToArray()),"NIF truncado");
    Reject(()=>DdsAlphaReader.Read("DDS "u8),"Cabeçalho DDS truncado");
    Reject(()=>DdsAlphaReader.Read(Dds(74,[1,2])),"Payload DDS truncado");
    Require(DdsAlphaReader.Read(Dds(74,[0xF1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]))[1,0]==255,"BC2.");
    Require(DdsAlphaReader.Read(Dds(77,[0,255,0xff,0xff,0xff,0xff,0xff,0xff,0,0,0,0,0,0,0,0]))[2,2]==255,"BC3.");
    var rgba=new byte[64];rgba[3]=71;
    Require(DdsAlphaReader.Read(Dds(28,rgba))[0,0]==71,"DDS RGBA sem compressão.");
    Require(DdsAlphaReader.Read(Dds(95,new byte[16]))[0,0]==255,"BC6H tem alfa implícito opaco.");
    var pbr=MaterialReader.ReadPbr("[Material]\nFormat=F4PBR\nVersion=1\nModel=Standard\nBaseColorFactor=1,1,1\nBaseColorTexture=textures/fixture.dds\nAlphaMode=Mask\nAlphaCutoff=0.5\nTwoSided=0\n"u8.ToArray(),
        _=>Dds(28,rgba),_=>true);
    Require(pbr.Surface is {AlphaTest:true,AlphaThreshold:128,TwoSided:false}&&pbr.Surface.AlphaMap![0,0]==71,
        "Material F4PBR Mask preserva a textura e o limiar.");
    var material=new byte[73];
    "BGSM"u8.CopyTo(material);
    BinaryPrimitives.WriteUInt32LittleEndian(material.AsSpan(4),2);
    material[49]=1;
    BinaryPrimitives.WriteUInt32LittleEndian(material.AsSpan(63),6);
    "x.dds"u8.CopyTo(material.AsSpan(67));
    Require(MaterialReader.Read(material,_=>null,_=>true).Surface.TwoSided==true,"BGSM dois lados.");
    Require(MaterialReader.Read(material.AsSpan(0,50),_=>null).Surface.UnknownReason is not null,"Material truncado vira desconhecido.");
    Console.WriteLine("Verificações sintéticas aprovadas.");
}

static string Text(ProfileSnapshot snapshot,string path)=>Encoding.UTF8.GetString(snapshot.Resolve(path)!.Winner.Read());

static void Link(Armor armor,FormKey key,ushort? index)
{
    var link=new ArmorAddonModel{AddonIndex=index};
    link.ArmorAddon.SetTo(key);
    armor.Armatures.Add(link);
}

static byte[] Dds(uint format,byte[] payload)
{
    var bytes=new byte[148+payload.Length];
    "DDS "u8.CopyTo(bytes);
    foreach(var (offset,value) in new (int,uint)[]{(4,124),(12,4),(16,4),(76,32),(80,4),(128,format),(132,3),(140,1)})
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset),value);
    "DX10"u8.CopyTo(bytes.AsSpan(84));
    payload.CopyTo(bytes,148);
    return bytes;
}

static void WriteArchive(string file,bool texture,params (string Name,byte[] Plain)[] items)
{
    using var output=new BinaryWriter(File.Create(file));
    var packed=items.Select(item=>
    {
        using var memory=new MemoryStream();
        using(var z=new ZLibStream(memory,CompressionLevel.Optimal,leaveOpen:true))z.Write(item.Plain);
        return memory.ToArray();
    }).ToArray();
    long cursor=24+(texture?48:36)*items.Length;
    output.Write("BTDX"u8);output.Write(1u);output.Write(texture?"DX10"u8:"GNRL"u8);
    output.Write(items.Length);output.Write(cursor+packed.Sum(x=>x.Length));
    for(int i=0;i<items.Length;i++)
    {
        output.Write(new byte[texture?13:16]);
        if(texture)
        {
            output.Write((byte)1);output.Write((ushort)24);output.Write((ushort)4);output.Write((ushort)4);
            output.Write((byte)1);output.Write((byte)71);output.Write((ushort)0);
        }
        output.Write(cursor);output.Write(packed[i].Length);output.Write(items[i].Plain.Length);
        if(texture){output.Write((ushort)0);output.Write((ushort)0);}
        output.Write(0xbaadf00du);
        cursor+=packed[i].Length;
    }
    foreach(var bytes in packed)output.Write(bytes);
    foreach(var (name,_) in items)
    {
        var bytes=Encoding.UTF8.GetBytes(name);
        output.Write((ushort)bytes.Length);output.Write(bytes);
    }
}

static void Reject(Action run,string reason)
{
    try{run();}
    catch(InvalidDataException){return;}
    throw new InvalidOperationException(reason+" aceito.");
}

static void Require(bool condition,string reason)
{
    if(!condition)throw new InvalidOperationException(reason);
}
