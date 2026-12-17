using Anatomy.Contracts;
using Anatomy.Formats;
using Anatomy.GameData;
using System.Text.Json;

try
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    Command.Run(args);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

internal static class Command
{
    private static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,PropertyNameCaseInsensitive=true,WriteIndented=true
    };
    private sealed record Selection(string Plugin,string Local);
    private sealed record ShapeMaterial(EffectiveMaterial Effective,MaterialRead Read);
    private sealed record PreparedAddon(FemaleAddon Addon,NifModel Model,ShapeMaterial[] Materials);
    private sealed record AddonResult(FemaleAddon Addon,ResourceResolution? Resource,string Status,string? Entry,
        IReadOnlySet<string> Missing,List<string> Warnings,List<object> Shapes);

    public static void Run(string[] args)
    {
        if(args.Length<2||args[0] is not ("inspect" or "export"))
            throw new ArgumentException("Uso: sakr-cli inspect <perfil> [--mod <pasta>] | export <perfil> --mod <pasta>... --out <pasta>.");
        var mods=new List<string>();
        var support=new List<string>();
        string? output=null,data=null,selectionPath=null,texconv=null;
        bool allResources=false,merge=false;
        for(int i=2;i<args.Length;i++)
        {
            string option=args[i];
            string Next() => ++i<args.Length?args[i]:throw new ArgumentException($"Valor ausente para {option}.");
            switch(option)
            {
                case "--mod":mods.Add(Next());break;
                case "--support-assets":support.Add(Next());break;
                case "--data":data=Next();break;
                case "--out":output=Next();break;
                case "--select":selectionPath=Next();break;
                case "--resources":allResources=true;break;
                case "--merge-arma":merge=true;break;
                case "--texconv":texconv=Next();break;
                default:throw new ArgumentException($"Opção desconhecida: {option}.");
            }
        }
        string profile=Path.GetFullPath(args[1]);
        string gameData=Path.GetFullPath(data??FindData());
        bool export=args[0]=="export";
        if(export)
        {
            if(output is null||mods.Count==0)throw new ArgumentException("export exige --mod e --out.");
            output=Path.GetFullPath(output);
            ValidateOutput(output,profile,gameData);
        }
        else if(output is not null||merge||texconv is not null)throw new ArgumentException("--out, --merge-arma e --texconv pertencem ao export.");
        var snapshot=Mo2Profile.Read(profile,gameData,mods,support);
        var plugins=PluginReader.Read(snapshot);
        Selection[]? selection=selectionPath is null?null:JsonSerializer.Deserialize<Selection[]>(File.ReadAllText(selectionPath),Json)
            ??throw new InvalidDataException("Seleção vazia.");
        var selected=selection?.Select(s=>Key(s.Plugin,s.Local)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var armors=plugins.Armor.Where(a=>selected?.Contains(Key(a.Id.Plugin,a.Id.Local))??true).ToArray();
        var selectionMissing=selected?.Except(armors.Select(a=>Key(a.Id.Plugin,a.Id.Local)),StringComparer.OrdinalIgnoreCase).ToArray()??[];
        if(selectionMissing.Length!=0&&!merge)
            throw new InvalidDataException($"ARMO da seleção não encontrado: {string.Join(", ",selectionMissing)}.");
        if(export)Directory.CreateDirectory(Path.Combine(output!,"geometria"));
        using var colors=texconv is null?null:new ReviewColors(texconv,output!,snapshot);
        var results=new List<object>();
        int exported=0,unavailable=0;
        var materialCache=new Dictionary<string,MaterialRead>(StringComparer.OrdinalIgnoreCase);
        foreach(var armor in armors)
        {
            var addons=new List<AddonResult>();
            var prepared=new List<PreparedAddon>();
            var mergeWarnings=new List<string>();
            string? mergedEntry=null;
            foreach(var addon in armor.Addons)
            {
                if(merge&&(addon.AddonIndex??0)!=armor.DefaultAddonIndex)continue;
                var warnings=new List<string>();
                var missing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var resource=addon.Mesh is null?null:snapshot.Resolve(addon.Mesh);
                var shapeData=new List<object>();
                string? entry=null;
                string status;
                if(addon.Issue is not null)status=addon.Issue;
                else if(addon.FirstPersonOnly)status="somente primeira pessoa";
                else if(addon.Mesh is null)status="mesh feminino não declarado";
                else if(resource is null)
                {
                    status="mesh feminino ausente";
                    missing.Add(addon.Mesh);
                }
                else
                {
                    NifModel? model=null;
                    try
                    {
                        model=NifReader.Read(resource.Winner.Read());
                        status=model.Shapes.Count==0?"NIF sem shapes":"lido";
                    }
                    catch(Exception exception) when(exception is IOException or ArgumentException or InvalidDataException or OverflowException or IndexOutOfRangeException or NotSupportedException)
                    { status="falha de leitura NIF";warnings.Add(exception.Message); }
                    if(model is { Shapes.Count:>0 })
                    {
                        var materialData=new ShapeMaterial[model.Shapes.Count];
                        for(int i=0;i<model.Shapes.Count;i++)
                        {
                            var shape=model.Shapes[i];
                            var effective=MaterialSwaps.Resolve(shape.Material,addon,armor.DefaultSwaps);
                            if(effective.Warning is { } swapWarning)warnings.Add($"{shape.Mesh.Name}: {swapWarning}");
                            var material=ReadMaterial(effective.Path,shape.Embedded,snapshot,materialCache);
                            if(effective.Path is not null&&material.Surface.UnknownReason?.StartsWith("Material ausente:",StringComparison.Ordinal)==true)
                                missing.Add(effective.Path);
                            if(material.TextureFound==false&&material.Texture is not null)missing.Add(material.Texture);
                            if(material.Surface.UnknownReason is { } reason)warnings.Add($"{shape.Mesh.Name}: {reason}");
                            if(shape.Bind.Warning is { } bind)warnings.Add($"{shape.Mesh.Name}: {bind}");
                            shapeData.Add(new {shape.Mesh.Name,shape.Mesh.VertexCount,shape.Mesh.TriangleCount,material=effective.Path,originalMaterial=shape.Material,materialSwaps=effective.Applied,
                                material.Version,material.Texture,material.TextureFound,shape.Bind});
                            materialData[i]=new(effective,material);
                        }
                        prepared.Add(new(addon,model,materialData));
                        if(export&&!merge)
                        {
                            string name=FileStem(armor.Id.Plugin)+"_"+armor.Id.Local;
                            if(armor.Addons.Count>1)name+=$"_arma{addon.Ordinal}";
                            WriteEntry(Path.Combine(output!,"geometria",name),name,armor.Id,addon.AddonIndex??addon.Ordinal,[prepared[^1]],
                                snapshot,colors,warnings);
                            entry=name;
                            exported++;
                        }
                    }
                }
                if(status!="lido")unavailable++;
                addons.Add(new(addon,resource,status,entry,missing,warnings,shapeData));
            }
            if(merge)
            {
                bool incomplete=addons.Any(a=>a.Status!="lido"&&!a.Addon.FirstPersonOnly &&
                    (a.Addon.Mesh is not null||a.Addon.Issue is not null));
                if(!incomplete&&prepared.Count>0)
                {
                    mergedEntry=FileStem(armor.Id.Plugin)+"_"+armor.Id.Local;
                    WriteEntry(Path.Combine(output!,"geometria",mergedEntry),mergedEntry,armor.Id,armor.DefaultAddonIndex,
                        prepared,snapshot,colors,mergeWarnings);
                    exported++;
                }
                else mergeWarnings.Add($"Índice padrão {armor.DefaultAddonIndex} sem conjunto completo de malhas femininas.");
            }
            results.Add(new {armor.Id,armor.WinningPlugin,armor.SourceLayer,armor.EditorId,armor.Name,armor.Slots,
                armor.Keywords,armor.Modifications,armor.Swaps,armor.DefaultSwaps,armor.DefaultAddonIndex,
                warnings=armor.Warnings.Concat(mergeWarnings),entry=mergedEntry,addons=addons.Select(a=>new
                {
                    a.Addon.Id,a.Addon.Ordinal,armaIndex=a.Addon.AddonIndex??a.Addon.Ordinal,a.Addon.Slots,a.Addon.Mesh,
                    a.Addon.ModelSwap,meshResource=a.Resource,a.Status,entry=merge&&a.Status=="lido"?mergedEntry:a.Entry,
                    a.Missing,a.Warnings,a.Shapes
                })});
        }
        var result=new {profile,mods,support,exported,unavailable,selectionMissing,warnings=snapshot.Warnings.Concat(plugins.Warnings),armor=results,
            resources=allResources?snapshot.Resources:null};
        if(export)
        {
            using var stream=new FileStream(Path.Combine(output!,"export.json"),FileMode.CreateNew);
            JsonSerializer.Serialize(stream,result,Json);
        }
        else
        {
            JsonSerializer.Serialize(Console.OpenStandardOutput(),result,Json);
            Console.WriteLine();
        }
    }

    private static MaterialRead ReadMaterial(string? path,EmbeddedMaterial? embedded,ProfileSnapshot snapshot,Dictionary<string,MaterialRead> cache)
    {
        if(path is null)
        {
            if(embedded is null)return new(SurfaceMaterial.Unknown("NIF sem caminho de material."),null,null,null);
            string? texture=null;
            try
            {
                texture=VirtualPath.Under("textures",embedded.Texture!);
                var file=snapshot.Resolve(texture)?.Winner;
                var surface=embedded.Surface;
                if(surface.AlphaBlend||surface.AlphaTest)
                    surface=surface with {AlphaMap=DdsAlphaReader.Read(file?.Read()??throw new FileNotFoundException($"DDS embutido ausente: {texture}."))};
                return new(surface,null,texture,file is not null,false);
            }
            catch(Exception error) when(error is IOException or InvalidDataException or OverflowException)
            { return new(SurfaceMaterial.Unknown(error.Message),null,texture,null,false); }
        }
        string key;
        try { key=VirtualPath.Under("materials",path); }
        catch(InvalidDataException exception) { return new(SurfaceMaterial.Unknown(exception.Message),null,null,null); }
        if(cache.TryGetValue(key,out var remembered))return remembered;
        MaterialRead material;
        try
        {
            var file=snapshot.Resolve(key);
            material=file is null?new(SurfaceMaterial.Unknown($"Material ausente: {key}."),null,null,null)
                                :key.EndsWith(".mat",StringComparison.OrdinalIgnoreCase)
                    ? MaterialReader.ReadPbr(file.Winner.Read(),path=>snapshot.Resolve(path)?.Winner.Read(),path=>snapshot.Resolve(path) is not null)
                    : MaterialReader.Read(file.Winner.Read(),path=>snapshot.Resolve(path)?.Winner.Read(),path=>snapshot.Resolve(path) is not null);
        }
        catch(Exception exception) when(exception is IOException or ArgumentException or InvalidDataException or OverflowException)
        { material=new(SurfaceMaterial.Unknown(exception.Message),null,null,null); }
        if(cache.Count==8)cache.Remove(cache.Keys.First());
        cache.Add(key,material);
        return material;
    }

    private static void WriteEntry(string directory,string key,RecordId id,int armaIndex,IReadOnlyList<PreparedAddon> addons,
        ProfileSnapshot snapshot,ReviewColors? colors,List<string> warnings)
    {
        Directory.CreateDirectory(directory);
        var metadata=new List<object>();
        var sources=new List<object>();
        var heights=new HashSet<double>();
        int index=0;
        foreach(var addon in addons)
        {
            string mesh=addon.Addon.Mesh!;
            sources.Add(new {nif=mesh,sha256=addon.Model.Sha256,firstShape=index,shapeCount=addon.Model.Shapes.Count,
                arma=addon.Addon.Id,armaOrdinal=addon.Addon.Ordinal});
            if(ReadHeel(mesh,snapshot,warnings) is { } height)heights.Add(height);
            for(int i=0;i<addon.Model.Shapes.Count;i++,index++)
            {
                var shape=addon.Model.Shapes[i];
                var data=addon.Materials[i];
                var material=data.Read;
                var surface=material.Surface;
                bool known=surface.UnknownReason is null;
                using(var writer=new BinaryWriter(new FileStream(Path.Combine(directory,$"shape_{index}.bin"),FileMode.CreateNew)))
                {
                    foreach(float coordinate in shape.LocalPositions)writer.Write(coordinate);
                    foreach(float normal in shape.Normals)writer.Write(normal);
                    if(!shape.Mesh.HasUvs)
                        for(int uv=0;uv<shape.Mesh.VertexCount*2;uv++)writer.Write(float.NaN);
                    else foreach(float uv in shape.Mesh.Uvs)writer.Write(uv);
                    foreach(ushort bone in shape.BoneIndices)writer.Write(bone);
                    foreach(float weight in shape.Weights)writer.Write(weight);
                    foreach(int face in shape.Mesh.Triangles)writer.Write((uint)face);
                }
                if(surface.AlphaMap is { } alpha)
                    AlphaPng.Write(Path.Combine(directory,$"alpha_{index}.png"),alpha);
                var color=colors?.Read(material,data.Effective.PaletteIndex??shape.PaletteScale);
                if(color?.Bytes is { } jpeg)File.WriteAllBytes(Path.Combine(directory,$"color_{index}.jpg"),jpeg);
                metadata.Add(new {index,name=shape.Mesh.Name,shape.Mesh.VertexCount,shape.Mesh.TriangleCount,bones=shape.Skin?.Bones??[],
                    bindOffset=new[]{shape.Bind.Offset.X,shape.Bind.Offset.Y,shape.Bind.Offset.Z},bindAgree=shape.Bind.Agree,
                    shape.Bind,material=data.Effective.Path,originalMaterial=shape.Material,materialSwaps=data.Effective.Applied,
                    materialVersion=material.Version,alphaTest=known?(bool?)surface.AlphaTest:null,
                    alphaBlend=known?(bool?)surface.AlphaBlend:null,alphaThreshold=known?(int?)surface.AlphaThreshold:null,
                    materialAlpha=known?(double?)surface.Alpha:null,uvOffset=known?new[]{surface.UvOffset.U,surface.UvOffset.V}:null,
                    uvScale=known?new[]{surface.UvScale.U,surface.UvScale.V}:null,surface.TwoSided,material.TextureFound,
                    texturePath=material.Texture,materialError=surface.UnknownReason,colorError=color?.Issue,paletteApplied=color?.PaletteApplied});
            }
        }
        if(heights.Count>1)warnings.Add("Alturas de salto divergentes nas ARMA do conjunto.");
        string sourceSha256=addons.Count==1?addons[0].Model.Sha256:System.Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                string.Join("|",addons.Select(addon=>addon.Model.Sha256)))));
        using var meta=new FileStream(Path.Combine(directory,"meta.json"),FileMode.CreateNew);
        JsonSerializer.Serialize(meta,new {key,id.Plugin,id.Local,sourceSha256,armaIndex,
            heelHeight=heights.Count==1?(double?)heights.Single():null,sources,shapes=metadata},Json);
    }

    private static double? ReadHeel(string mesh,ProfileSnapshot snapshot,List<string> warnings)
    {
        var resource=snapshot.Resolve(Path.ChangeExtension(mesh,".txt"));
        if(resource is null)return null;
        try
        {
            string text=System.Text.Encoding.UTF8.GetString(resource.Winner.Read()).Trim().TrimStart('\uFEFF');
            var match=System.Text.RegularExpressions.Regex.Match(text,@"(?:^|\r?\n)\s*Height\s*=\s*([+-]?[0-9]+(?:[.,][0-9]+)?)\s*(?=$|\r?\n)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if(match.Success&&double.TryParse(match.Groups[1].Value.Replace(',','.'),System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out var height)&&double.IsFinite(height))return height;
            warnings.Add($"Arquivo de salto sem Height reconhecível: {mesh}.");
        }
        catch(IOException exception){warnings.Add($"Altura de salto {mesh}: {exception.Message}");}
        return null;
    }

    private static string Key(string plugin,string local)=>plugin+"|"+local;
    private static string FileStem(string file)=>Uri.EscapeDataString(file);
    private static void ValidateOutput(string output,string profile,string data)
    {
        string mo2=Directory.GetParent(profile)?.Parent?.FullName??profile;
        if(IsUnder(mo2,output)||IsUnder(data,output))
            throw new ArgumentException("A saída deve ficar fora das árvores MO2 e Data.");
        if(Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())
            throw new ArgumentException("A saída deve ser uma pasta vazia.");
        if(Directory.GetParent(output) is not {Exists:true})
            throw new DirectoryNotFoundException("Crie previamente a pasta pai da saída.");
        for(var parent=new DirectoryInfo(output); parent is not null; parent=parent.Parent)
            if(parent.Exists&&parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ArgumentException("A saída não pode atravessar um link de diretório.");
    }
    private static bool IsUnder(string root,string path) => string.Equals(root,path,StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    private static string FindData()
    {
        string? environment=Environment.GetEnvironmentVariable("SAKR_GAME_DATA");
        if(!string.IsNullOrWhiteSpace(environment))return environment;
        string steam=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam","steamapps","common","Fallout 4","Data");
        if(Directory.Exists(steam))return steam;
        throw new ArgumentException("Informe o Data com --data <pasta> ou SAKR_GAME_DATA.");
    }
}
