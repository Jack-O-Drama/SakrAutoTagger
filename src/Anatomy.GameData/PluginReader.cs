using Mutagen.Bethesda.Fallout4;
using Mutagen.Bethesda.Plugins;

namespace Anatomy.GameData;

public sealed record RecordId(string Plugin,string Local)
{
    internal static RecordId From(FormKey key) => new(key.ModKey.FileName.ToString(),key.ID.ToString("X6"));
}
public sealed record FemaleAddon(RecordId Id,int Ordinal,int? AddonIndex,string? Mesh,uint? Slots,bool FirstPersonOnly,string? Issue,
    MaterialSwap? ModelSwap=null,float? PaletteIndex=null);
public sealed record MaterialSwap(RecordId Id,IReadOnlyList<MaterialReplacement> Replacements);
public sealed record MaterialReplacement(string? Original,string? Replacement,float? PaletteIndex=null);
public sealed record EquippedModification(RecordId Id,string? EditorId,string Origin,RecordId? AttachPoint,IReadOnlyList<MaterialSwap> Swaps);
public sealed record EquippedArmor(RecordId Id,string WinningPlugin,string SourceLayer,string? EditorId,string? Name,uint? Slots,
    IReadOnlyList<RecordId> Keywords,IReadOnlyList<FemaleAddon> Addons,IReadOnlyList<EquippedModification> Modifications,
    IReadOnlyList<MaterialSwap> Swaps,IReadOnlyList<string> Warnings,int DefaultAddonIndex,IReadOnlyList<MaterialSwap> DefaultSwaps);
public sealed record PluginRead(IReadOnlyList<EquippedArmor> Armor,IReadOnlyList<string> Warnings);

public static class PluginReader
{
    private sealed record ArmorData(PluginSource Source,string? Editor,string? Name,uint? Slots,FormKey Template,
        FormKey[] Keywords,FormKey[] AttachSlots,(FormKey Id,int? Index)[] Addons,FormKey[] Direct,int BaseAddonIndex,DefaultTemplate[] Templates);
    private sealed record AddonData(string? Female,uint? Slots,bool FirstPerson,FormKey Swap,float? PaletteIndex);
    private sealed record ModData(string? Editor,bool Armor,FormKey Attach,FormKey[] Targets,FormKey[] Children,FormKey[] Slots,FormKey[] Swaps,HashSet<FormKey> OptionalChildren);

    private sealed record DefaultInclude(FormKey Id,int Slot,bool Optional);
    private sealed record DefaultTemplate(int Index,DefaultInclude[] Includes,FormKey[] Swaps);

    public static PluginRead Read(ProfileSnapshot profile)
    {
        var warnings=new List<string>();
        var armors=new Dictionary<FormKey,ArmorData>();
        var addons=new Dictionary<FormKey,AddonData>();
        var mods=new Dictionary<FormKey,ModData>();
        var swaps=new Dictionary<FormKey,MaterialSwap>();
        foreach(var source in profile.Plugins)
        {
            try
            {
                using var mod=Open(source);
                foreach(var armor in mod.Armors.Records)
                    Guard(source,armor.FormKey,()=>
                    {
                        if(armor.IsDeleted) { armors.Remove(armor.FormKey); return; }
                        string? name=null;
                        try { name=armor.Name?.String; }
                        catch(Exception exception) { warnings.Add($"{RecordId.From(armor.FormKey)} FULL: {exception.Message}"); }
                        armors[armor.FormKey]=new(source,armor.EditorID,name,(uint?)armor.BipedBodyTemplate?.FirstPersonFlags,
                            armor.TemplateArmor.FormKey,(armor.Keywords??[]).Select(x=>x.FormKey).ToArray(),
                            (armor.AttachParentSlots??[]).Select(x=>x.FormKey).ToArray(),
                            (armor.Armatures??[]).Select(x=>(x.ArmorAddon.FormKey,(int?)x.AddonIndex)).ToArray(),
                            (armor.ObjectTemplates??[]).SelectMany(x=>x.Includes??[]).Select(x=>x.Mod.FormKey).ToArray(),
                            armor.BaseAddonIndex,(armor.ObjectTemplates??[])
                                .Where(x=>x.Default&&!x.IsEditorOnly)
                                .Select(x=>new DefaultTemplate(x.AddonIndex,(x.Includes??[]).Select(link=>
                                    new DefaultInclude(link.Mod.FormKey,link.AttachPointIndex,link.Optional||link.DontUseAll)).ToArray(),
                                    SwapKeys(x.Properties?.OfType<IObjectModFormLinkIntPropertyGetter<Armor.Property>>()))).ToArray());
                    });
                foreach(var addon in mod.ArmorAddons.Records)
                    Guard(source,addon.FormKey,()=>
                    {
                        if(addon.IsDeleted) { addons.Remove(addon.FormKey); return; }
                        string? path=addon.WorldModel?.Female?.File;
                        addons[addon.FormKey]=new(string.IsNullOrWhiteSpace(path)?null:VirtualPath.Under("meshes",path),
                            (uint?)addon.BodyTemplate?.FirstPersonFlags,addon.MajorFlags.HasFlag(ArmorAddon.MajorFlag.HiResFirstPersonOnly),
                            ModelSwap(addon.WorldModel?.Female),addon.WorldModel?.Female?.ColorRemappingIndex);
                    });
                foreach(var item in mod.ObjectModifications.Records)
                    Guard(source,item.FormKey,()=>
                    {
                        if(item.IsDeleted) { mods.Remove(item.FormKey); return; }
                        var armor=item as IArmorModificationGetter;
                        var references=SwapKeys(armor?.Properties?.OfType<IObjectModFormLinkIntPropertyGetter<Armor.Property>>());
                        mods[item.FormKey]=new(item.EditorID,armor is not null,item.AttachPoint.FormKey,
                            (item.TargetOmodKeywords??[]).Select(x=>x.FormKey).ToArray(),(item.Includes??[]).Select(x=>x.Mod.FormKey).ToArray(),
                            (item.AttachParentSlots??[]).Select(x=>x.FormKey).ToArray(),references,
                            (item.Includes??[]).Where(x=>x.Optional||x.DoNotUseAll).Select(x=>x.Mod.FormKey).ToHashSet());
                    });
                foreach(var item in mod.MaterialSwaps.Records)
                    Guard(source,item.FormKey,()=>
                    {
                        if(item.IsDeleted) { swaps.Remove(item.FormKey); return; }
                        swaps[item.FormKey]=new(RecordId.From(item.FormKey),
                            item.Substitutions.Select(m=>new MaterialReplacement(m.OriginalMaterial,m.ReplacementMaterial,m.ColorRemappingIndex)).ToArray());
                    });
            }
            catch(Exception exception) { warnings.Add($"{source.Name}: {exception.Message}"); }
        }
        var active=profile.Plugins.Where(x=>!x.DependencyOnly).Select(x=>x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets=mods.Where(pair=>pair.Value.Armor).SelectMany(pair=>pair.Value.Targets.Select(key=>(key,pair.Key)))
            .ToLookup(pair=>pair.key,pair=>pair.Key);
        var result=new List<EquippedArmor>();
        foreach(var (key,entry) in armors)
        {
            if(!active.Contains(entry.Source.Name)) continue;
            var armor=entry;
            var notes=new List<string>();
            var chain=new HashSet<FormKey>{key};
            while(armor.Addons.Length==0&&!armor.Template.IsNull)
            {
                if(!chain.Add(armor.Template)||!armors.TryGetValue(armor.Template,out var inherited))
                { notes.Add($"Template ARMO ausente ou circular: {RecordId.From(armor.Template)}."); break; }
                armor=inherited;
            }
            var swapsForArmor=new List<FormKey>();
            var defaults=entry.Templates.Length==0?armor.Templates:entry.Templates;
            int defaultIndex=entry.BaseAddonIndex;
            var chosen=defaults.Length==1?defaults[0]:null;
            if(chosen is {Index:>=0}) defaultIndex=chosen.Index;
            if(defaults.Length>1)notes.Add("OBTS padrão ambíguo. Trocas padrão não aplicadas.");
            var defaultSwaps=chosen is null?[]:ResolveDefault(chosen);
            var equipped=new List<FemaleAddon>();
            for(int i=0;i<armor.Addons.Length;i++)
            {
                var (id,index)=armor.Addons[i];
                if(!addons.TryGetValue(id,out var addon))
                {
                    equipped.Add(new(RecordId.From(id),i,index,null,null,false,"ARMA não resolvida."));
                    notes.Add($"ARMA não resolvida: {RecordId.From(id)}.");
                    continue;
                }
                equipped.Add(new(RecordId.From(id),i,index,addon.Female,addon.Slots,addon.FirstPerson,null,ResolveSwaps([addon.Swap]).FirstOrDefault(),addon.PaletteIndex));
                swapsForArmor.Add(addon.Swap);
            }
            if(equipped.Count==0)continue;
            if(profile.SelectedFolders.Count>0&&!profile.SelectedFolders.Contains(entry.Source.Layer)&&
                !equipped.Any(addon=>addon.Mesh is { } mesh&&profile.Resolve(mesh) is { } resource&&profile.SelectedFolders.Contains(resource.Winner.Layer)))
                continue;
            var keywords=entry.Keywords.Concat(armor.Keywords).Where(x=>!x.IsNull).Distinct().ToArray();
            var candidates=keywords.SelectMany(k=>targets[k]).Distinct().ToArray();
            var slots=entry.AttachSlots.Concat(armor.AttachSlots).Where(x=>!x.IsNull).ToHashSet();
            var found=new Dictionary<FormKey,string>();
            void Add(FormKey id,string reason)
            {
                if(id.IsNull||!found.TryAdd(id,reason))return;
                if(!mods.TryGetValue(id,out var mod)) { notes.Add($"OMOD não resolvido: {RecordId.From(id)}.");return; }
                slots.UnionWith(mod.Slots.Where(x=>!x.IsNull));
                foreach(var child in mod.Children) Add(child,"inclusão de OMOD");
            }
            foreach(var id in entry.Direct.Concat(armor.Direct)) Add(id,"template do ARMO");
            int previous;
            do
            {
                previous=found.Count;
                foreach(var id in candidates)
                    if(slots.Contains(mods[id].Attach)) Add(id,"alvo e encaixe compatíveis");
            } while(previous!=found.Count);
            var omods=found.OrderBy(x=>x.Key.ToString(),StringComparer.Ordinal).Select(pair=>
            {
                var item=mods.GetValueOrDefault(pair.Key);
                return new EquippedModification(RecordId.From(pair.Key),item?.Editor,pair.Value,
                    item is null||item.Attach.IsNull?null:RecordId.From(item.Attach),ResolveSwaps(item?.Swaps??[]));
            }).ToArray();
            result.Add(new(RecordId.From(key),entry.Source.Name,entry.Source.Layer,entry.Editor,entry.Name,entry.Slots??armor.Slots,
                keywords.Select(RecordId.From).ToArray(),equipped,omods,ResolveSwaps(swapsForArmor),notes,defaultIndex,defaultSwaps));

            MaterialSwap[] ResolveDefault(DefaultTemplate template)
            {
                var selected=new List<FormKey>(template.Swaps);
                var changedSlots=new HashSet<int>();
                bool ambiguous=false;
                foreach(var include in template.Includes)
                {
                    var keys=new List<FormKey>();
                    bool safe=Collect(include.Id,keys,[]);
                    if(!safe||(keys.Count>0&&(include.Optional||!changedSlots.Add(include.Slot))))ambiguous=true;
                    selected.AddRange(keys);
                }
                if(ambiguous||selected.Any(id=>!id.IsNull&&!swaps.ContainsKey(id)))
                {
                    notes.Add("OBTS padrão com troca opcional, concorrente ou não resolvida. Mantida a troca da ARMA.");
                    return [];
                }
                return ResolveSwaps(selected);

                bool Collect(FormKey id,List<FormKey> collected,HashSet<FormKey> path)
                {
                    if(id.IsNull)return true;
                    if(!path.Add(id)||!mods.TryGetValue(id,out var mod))return false;
                    collected.AddRange(mod.Swaps);
                    foreach(var child in mod.Children)
                    {
                        int before=collected.Count;
                        if(!Collect(child,collected,path)||(collected.Count!=before&&mod.OptionalChildren.Contains(child)))return false;
                    }
                    path.Remove(id);
                    return true;
                }
            }

            MaterialSwap[] ResolveSwaps(IEnumerable<FormKey> ids) => ids.Where(x=>!x.IsNull).Distinct().Select(id=>
            {
                if(swaps.TryGetValue(id,out var item))return item;
                notes.Add($"MSWP não resolvido: {RecordId.From(id)}.");
                return new MaterialSwap(RecordId.From(id),[]);
            }).ToArray();
        }
        return new(result.OrderBy(x=>x.Id.Plugin,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.Id.Local,StringComparer.Ordinal).ToArray(),warnings);

        void Guard(PluginSource source,FormKey key,Action read)
        {
            try { read(); }
            catch(Exception exception) { warnings.Add($"{source.Name} {RecordId.From(key)}: {exception.Message}"); }
        }
    }

    private static IFallout4ModDisposableGetter Open(PluginSource plugin) =>
        Fallout4Mod.CreateFromBinaryOverlay(ModPath.FromPath(plugin.Path),Fallout4Release.Fallout4);

    private static FormKey[] SwapKeys(IEnumerable<IObjectModFormLinkIntPropertyGetter<Armor.Property>>? values) =>
        (values??[]).Where(x=>x.Property==Armor.Property.MaterialSwaps).Select(x=>x.Record.FormKey).ToArray();

    private static FormKey ModelSwap(IModelGetter? model) => model?.MaterialSwap.FormKey ?? FormKey.Null;
}
