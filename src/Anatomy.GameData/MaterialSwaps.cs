namespace Anatomy.GameData;

public sealed record EffectiveMaterial(string? Original,string? Path,IReadOnlyList<RecordId> Applied,float? PaletteIndex,string? Warning);

public static class MaterialSwaps
{
    public static EffectiveMaterial Resolve(string? original,FemaleAddon addon,IReadOnlyList<MaterialSwap> defaults)
    {
        if(original is null)return new(null,null,[],addon.PaletteIndex,null);
        string current=original;
        float? palette=addon.PaletteIndex;
        var applied=new List<RecordId>();
        try
        {
            foreach(var swap in (addon.ModelSwap is { } first?new[]{first}:[]).Concat(defaults))
            {
                string key=VirtualPath.Under("materials",current);
                var matching=swap.Replacements.Where(x=>!string.IsNullOrWhiteSpace(x.Original)&&
                    string.Equals(VirtualPath.Under("materials",x.Original!),key,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(matching.Length==0)continue;
                var replacement=matching[0];
                if(matching.Any(x=>!string.Equals(x.Replacement,replacement.Replacement,StringComparison.OrdinalIgnoreCase)||
                    x.PaletteIndex!=replacement.PaletteIndex))
                    return new(original,current,applied,palette,$"MSWP {swap.Id} tem substituições conflitantes.");
                if(!string.IsNullOrWhiteSpace(replacement.Replacement))
                    current=VirtualPath.Under("materials",replacement.Replacement);
                if(replacement.PaletteIndex is { } remap)palette=remap;
                applied.Add(swap.Id);
            }
        }
        catch(InvalidDataException exception) { return new(original,current,applied,palette,exception.Message); }
        return new(original,current,applied,palette,null);
    }
}
