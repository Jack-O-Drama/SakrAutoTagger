using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;

namespace Anatomy.GameData;

public static class VirtualPath
{
    public static string Normalize(string value)
    {
        string path=value.Replace('\\','/').Trim();
        if(path.StartsWith('/') || path.Contains(':') || path.Split('/').Any(part=>part is "" or "." or ".."))
            throw new InvalidDataException($"Caminho virtual inválido: {value}.");
        return path;
    }
    public static string Under(string folder,string path) =>
        Normalize(Anchor(folder,path));

    private static string Anchor(string folder,string path)
    {
        path=path.Trim().Replace('\\','/');
        if(path.StartsWith(folder+"/",StringComparison.OrdinalIgnoreCase))return path;
        if(path.StartsWith("Data/"+folder+"/",StringComparison.OrdinalIgnoreCase))return path[5..];
        // Alguns records oficiais preservam o diretório de compilação antes de Data.
        string prefix="/data/"+folder+"/";
        int marker=path.LastIndexOf(prefix,StringComparison.OrdinalIgnoreCase);
        if(path.Length>2&&path[1]==':'&&marker>=0)return path[(marker+6)..];
        return folder+"/"+path;
    }
}

public sealed record ResourceResolution(ResourceOrigin Winner, IReadOnlyList<ResourceOrigin> Losers);
public sealed record PluginSource(string Name, string Path, string Layer, bool DependencyOnly=false);

public sealed class ProfileSnapshot
{
    public IReadOnlyDictionary<string,ResourceResolution> Resources { get; }
    public IReadOnlyList<PluginSource> Plugins { get; }
    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlySet<string> SelectedFolders { get; }

    internal ProfileSnapshot(Dictionary<string,ResourceResolution> resources, List<PluginSource> plugins,
        List<string> warnings, HashSet<string> selected)
        => (Resources,Plugins,Warnings,SelectedFolders)=(resources,plugins,warnings,selected);

    public ResourceResolution? Resolve(string path) => Resources.GetValueOrDefault(VirtualPath.Normalize(path));
}

public static class Mo2Profile
{
    private static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;

    /// <summary>Lê só o que interessa para roupas: plugins, malhas, materiais, texturas e os BA2 que podem tê-los. Uma lista grande tem centenas de milhares de outros arquivos.</summary>
    /// <param name="progress">Frases para a tela.</param>
    public static ProfileSnapshot ReadGarments(Mo2Instance instance,string profile,Action<string>? progress=null,CancellationToken cancellation=default)
        => Read(instance.ProfilePath(profile),instance.GameData,instance.Mods,instance.Overwrite,null,null,true,progress,cancellation);

    public static ProfileSnapshot Read(string profilePath,string dataPath,IEnumerable<string>? additionalMods=null,IEnumerable<string>? supportingAssets=null)
    {
        string root=Directory.GetParent(Path.GetFullPath(profilePath))?.Parent?.FullName ?? throw new ArgumentException("Informe a pasta do perfil MO2.");
        return Read(profilePath,dataPath,Path.Combine(root,"mods"),Path.Combine(root,"overwrite"),additionalMods,supportingAssets,false,null,default);
    }

    private static ProfileSnapshot Read(string profilePath,string dataPath,string mods,string overwrite,IEnumerable<string>? additionalMods,
        IEnumerable<string>? supportingAssets,bool garmentsOnly,Action<string>? progress,CancellationToken cancellation)
    {
        string profile=Path.GetFullPath(profilePath);
        string data=Path.GetFullPath(dataPath);
        if(!Directory.Exists(data)) throw new DirectoryNotFoundException($"Data do jogo ausente: {data}.");
        var layers=new List<(string Name,string Directory)> { ("[Data]",data) };
        var warnings=new List<string>();
        var requested=(additionalMods??[]).Distinct(Ignore).ToArray();
        var selected=requested.ToHashSet(Ignore);
        var installed=Directory.GetDirectories(mods).ToDictionary(path=>Path.GetFileName(path),Ignore);
        var support=(supportingAssets??[]).ToHashSet(Ignore);
        foreach(string name in support.Order(Ignore))
        {
            if(!installed.TryGetValue(name,out var folder))throw new DirectoryNotFoundException($"Pasta de recursos de apoio ausente: {name}.");
            layers.Add((name,folder));
        }
        var seen=new HashSet<string>(Ignore);
        foreach(string line in Lines(Path.Combine(profile,"modlist.txt")).Reverse())
        {
            if(!line.StartsWith('+')) continue;
            string name=line[1..].Trim();
            if(!seen.Add(name)) continue;
            if(support.Contains(name))layers.RemoveAll(layer=>Ignore.Equals(layer.Name,name));
            if(installed.TryGetValue(name,out var path)) layers.Add((name,path));
            else warnings.Add($"Mod habilitado ausente: {name}.");
        }
        if(Directory.Exists(overwrite)) layers.Add(("[overwrite]",overwrite));
        foreach(string name in requested)
        {
            if(!installed.TryGetValue(name,out string? path)) throw new DirectoryNotFoundException($"Pasta de mod não encontrada: {name}.");
            // Modo por pasta usa o perfil como apoio e a instalação selecionada como fonte principal.
            layers.RemoveAll(layer=>Ignore.Equals(layer.Name,name));
            layers.Add((name,path));
        }

        var loose=new Dictionary<string,List<ResourceOrigin>>(Ignore);
        for(int l=0;l<layers.Count;l++)
        {
            var layer=layers[l];
            cancellation.ThrowIfCancellationRequested();
            if(l%10==0)progress?.Invoke($"Procurando arquivos: {l+1} de {layers.Count} mods");
            foreach(string file in Files(layer.Directory,garmentsOnly))
            {
                string key=VirtualPath.Normalize(Path.GetRelativePath(layer.Directory,file));
                if(support.Contains(layer.Name)&&!seen.Contains(layer.Name)&&!selected.Contains(layer.Name)&&
                    !IsSupportAsset(key))continue;
                if(!loose.TryGetValue(key,out var matches)) loose.Add(key,matches=[]);
                matches.Add(new(layer.Name,file,null));
            }
        }
        var sourcePlugins=new List<PluginSource>();
        var activeNames=new HashSet<string>(Ignore);
        var active=Lines(Path.Combine(profile,"plugins.txt")).Where(line=>line.StartsWith('*')).Select(line=>line[1..].Trim()).ToArray();
        var activeSet=active.ToHashSet(Ignore);
        var orderPath=Path.Combine(profile,"loadorder.txt");
        var ordering=File.Exists(orderPath)?Lines(orderPath).ToArray():active;
        var builtin=Directory.EnumerateFiles(data).Select(path=>Path.GetFileName(path))
            .Where(name=>name.Equals("Fallout4.esm",StringComparison.OrdinalIgnoreCase) ||
                         name.StartsWith("DLC",StringComparison.OrdinalIgnoreCase)&&name.EndsWith(".esm",StringComparison.OrdinalIgnoreCase))
            .ToHashSet(Ignore);
        var creations=Path.Combine(Directory.GetParent(data)!.FullName,"Fallout4.ccc");
        if(File.Exists(creations)) builtin.UnionWith(Lines(creations).Where(loose.ContainsKey));
        if(builtin.Contains("Fallout4.esm")) AddPlugin("Fallout4.esm");
        foreach(string name in ordering.Where(name=>builtin.Contains(name)||activeSet.Contains(name))) AddPlugin(name);
        foreach(string name in builtin.Order(Ignore).Concat(active)) AddPlugin(name);
        var alternative=loose.Keys.Where(key=>IsPlugin(key)&&selected.Contains(loose[key][^1].Layer)).ToHashSet(Ignore);
        foreach(string key in ordering.Where(alternative.Contains).Concat(alternative.Order(Ignore)))AddPlugin(key);

        void AddPlugin(string name)
        {
            if(!activeNames.Add(name))return;
            if(loose.TryGetValue(name,out var candidates))
            {
                var winner=candidates[^1];
                sourcePlugins.Add(new(name,winner.File,winner.Layer));
            }
            else warnings.Add($"Plugin habilitado ausente: {name}.");
        }

        progress?.Invoke($"Conferindo a ordem de {sourcePlugins.Count} plugins");
        var listed=sourcePlugins.ToDictionary(p=>p.Name,Ignore);
        var orderedPlugins=new List<PluginSource>();
        var visited=new HashSet<string>(Ignore);
        var visiting=new HashSet<string>(Ignore);
        foreach(var plugin in sourcePlugins)Visit(plugin);
        sourcePlugins=orderedPlugins;
        void Visit(PluginSource plugin)
        {
            if(visited.Contains(plugin.Name))return;
            if(!visiting.Add(plugin.Name))
            { warnings.Add($"Dependência circular de plugin: {plugin.Name}.");return; }
            try
            {
                using var overlay=Fallout4Mod.CreateFromBinaryOverlay(ModPath.FromPath(plugin.Path),Fallout4Release.Fallout4);
                foreach(var entry in overlay.ModHeader.MasterReferences)
                {
                    string name=entry.Master.FileName.ToString();
                    if(!listed.TryGetValue(name,out var dependency))
                    {
                        if(selected.Count==0 || !loose.TryGetValue(name,out var candidates))
                        { warnings.Add($"{plugin.Name}: master ausente ou inativo {name}.");continue; }
                        var file=candidates[^1];
                        dependency=new(name,file.File,file.Layer,true);
                        listed.Add(name,dependency);
                    }
                    Visit(dependency);
                }
            }
            catch(Exception exception) { warnings.Add($"{plugin.Name}, cabeçalho: {exception.Message}"); }
            visiting.Remove(plugin.Name);
            visited.Add(plugin.Name);
            orderedPlugins.Add(plugin);
        }

        var archiveResources=new Dictionary<string,List<ResourceOrigin>>(Ignore);
        string archiveList=Path.Combine(profile,"archives.txt");
        var archiveSettings=File.Exists(archiveList)?Lines(archiveList).ToArray():[];
        var archives=new List<string>();
        var recorded=new HashSet<string>(Ignore);
        foreach(string name in archiveSettings)
            if(loose.ContainsKey(name)&&name.EndsWith(".ba2",StringComparison.OrdinalIgnoreCase)
                && !sourcePlugins.Any(plugin=>Belongs(name,plugin.Name)) && recorded.Add(name)) archives.Add(name);
        foreach(var plugin in sourcePlugins)
        {
            var matching=loose.Keys.Where(name=>Belongs(name,plugin.Name)).ToArray();
            foreach(string name in archiveSettings.Where(setting=>matching.Contains(setting,Ignore)).Concat(matching.Order(Ignore)))
                if(recorded.Add(name)) archives.Add(name);
        }
        for(int a=0;a<archives.Count;a++)
        {
            string name=archives[a];
            cancellation.ThrowIfCancellationRequested();
            if(garmentsOnly&&!MayHoldGarments(name))continue;
            if(a%10==0)progress?.Invoke($"Lendo os arquivos BA2: {a+1} de {archives.Count}");
            var origin=loose[name][^1];
            try
            {
                var index=new Ba2Archive(origin.File);
                foreach(string entry in index.Keys)
                {
                    if(garmentsOnly&&!IsGarmentAsset(entry))continue;
                    if(!archiveResources.TryGetValue(entry,out var candidates)) archiveResources.Add(entry,candidates=[]);
                    candidates.Add(new(origin.Layer,origin.File,entry){ArchiveIndex=index});
                }
            }
            catch(Exception exception) when(exception is IOException or InvalidDataException or NotSupportedException or ArgumentException or OverflowException)
            { warnings.Add($"BA2 {name}: {exception.Message}"); }
        }
        var resources=new Dictionary<string,ResourceResolution>(Ignore);
        foreach(string key in loose.Keys.Union(archiveResources.Keys,Ignore))
        {
            IEnumerable<ResourceOrigin> candidates=loose.TryGetValue(key,out var files) ? files.AsEnumerable().Reverse() : [];
            if(archiveResources.TryGetValue(key,out var archived)) candidates=candidates.Concat(archived.AsEnumerable().Reverse());
            var ordered=candidates.ToArray();
            resources.Add(key,new(ordered[0],ordered.Skip(1).ToArray()));
        }
        return new(resources,sourcePlugins,warnings,selected);
    }

    private static IEnumerable<string> Files(string directory,bool garmentsOnly)
    {
        var options=new EnumerationOptions { RecurseSubdirectories=!garmentsOnly, AttributesToSkip=FileAttributes.ReparsePoint };
        var files=Directory.EnumerateFiles(directory,"*",options);
        if(!garmentsOnly)return files;
        options.RecurseSubdirectories=true;
        return files.Where(file=>IsPlugin(Path.GetFileName(file))||file.EndsWith(".ba2",StringComparison.OrdinalIgnoreCase))
            .Concat(Directory.EnumerateDirectories(directory)
                .Where(path=>Path.GetFileName(path).ToLowerInvariant() is "meshes" or "materials" or "textures")
                .SelectMany(path=>Directory.EnumerateFiles(path,"*",options)).Where(IsSupportAsset));
    }
    private static bool IsGarmentAsset(string entry)=>IsSupportAsset(entry)&&
        (entry.StartsWith("meshes/",StringComparison.OrdinalIgnoreCase)||entry.StartsWith("materials/",StringComparison.OrdinalIgnoreCase)||
         entry.StartsWith("textures/",StringComparison.OrdinalIgnoreCase));
    // Nomes que o jogo e as ferramentas oficiais usam para conteúdo sem malha nem textura.
    private static bool MayHoldGarments(string archive)
    {
        string stem=Path.GetFileNameWithoutExtension(archive);
        int dash=stem.LastIndexOf(" - ",StringComparison.Ordinal);
        string part=dash<0?"":stem[(dash+3)..].ToLowerInvariant();
        return !(part.StartsWith("voices")||part is "sounds" or "animations" or "interface" or "shaders" or "startup" or "nvflex");
    }

    private static IEnumerable<string> Lines(string file) => File.ReadLines(file).Select(line=>line.Trim())
        .Where(line=>line.Length>0&&!line.StartsWith('#'));
    private static bool IsSupportAsset(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".nif" or ".dds" or ".bgsm" or ".bgem" or ".mat" or ".txt";
    private static bool IsPlugin(string path)=>!path.Contains('/') && Path.GetExtension(path).ToLowerInvariant() is ".esp" or ".esm" or ".esl";
    private static bool Belongs(string archive,string plugin)
    {
        if(archive.Contains('/')||!archive.EndsWith(".ba2",StringComparison.OrdinalIgnoreCase)) return false;
        string stem=Path.GetFileNameWithoutExtension(plugin);
        return archive.Equals(stem+".ba2",StringComparison.OrdinalIgnoreCase)||
            archive.StartsWith(stem+" - ",StringComparison.OrdinalIgnoreCase);
    }
}
