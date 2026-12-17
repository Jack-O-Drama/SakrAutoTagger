using Anatomy.GameData;
using Sakr.Project;
using static Sakr.Words.Language;

namespace Sakr.Mods;

/// <param name="Plugin">Plugin que criou as roupas. É ele que o patch cita.</param>
/// <param name="Folder">Pasta do mod no Mod Organizer.</param>
/// <param name="IsGame">Roupas do próprio jogo, das DLCs e do Creation Club.</param>
public sealed record ModGroup(string Plugin, string Folder, int Garments, bool IsGame);

/// <summary>Tudo o que um perfil do Mod Organizer tem de roupa feminina, antes de abrir qualquer malha.</summary>
public sealed partial class ModCatalog
{
    public Mo2Instance Instance { get; }
    public string Profile { get; }
    public IReadOnlyList<ModGroup> Mods { get; }
    /// <summary>Problemas na lista de mods, para quem quiser ver. Não impedem de usar o que foi lido.</summary>
    public IReadOnlyList<string> Warnings { get; }
    /// <summary>Peças sem nome no jogo. Não dá para pegá-las no inventário, então não aparecem.</summary>
    public int Unnamed { get; }
    /// <summary>Chapéus, óculos, luvas, anéis e outras peças de que o SAKR não fala.</summary>
    public int Accessories { get; }

    private readonly ProfileSnapshot _files;
    private readonly IReadOnlyList<EquippedArmor> _garments;

    private ModCatalog(Mo2Instance instance, string profile, ProfileSnapshot files, IReadOnlyList<EquippedArmor> garments, IReadOnlyList<string> warnings, int unnamed, int accessories)
    {
        (Instance, Profile, _files, _garments, Warnings, Unnamed, Accessories) = (instance, profile, files, garments, warnings, unnamed, accessories);
        // A pasta é a do plugin original, mesmo quando outro mod altera uma das roupas.
        var folders = files.Plugins.ToDictionary(plugin => plugin.Name, plugin => plugin.Layer, StringComparer.OrdinalIgnoreCase);
        Mods = [.. garments.GroupBy(armor => armor.Id.Plugin, StringComparer.OrdinalIgnoreCase)
            .Select(group => new ModGroup(group.Key, folders.GetValueOrDefault(group.Key, ""), group.Count(), IsGame(group.Key)))
            .OrderBy(mod => mod.IsGame).ThenBy(mod => mod.Plugin, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Demora: passa por todos os mods ligados no perfil. Não abre nenhuma malha.</summary>
    /// <param name="progress">Frases para a tela, vindas da thread de quem chamou.</param>
    public static ModCatalog Read(Mo2Instance instance, string profile, Action<string>? progress = null, CancellationToken cancellation = default)
    {
        var files = Mo2Profile.ReadGarments(instance, profile, progress, cancellation);
        cancellation.ThrowIfCancellationRequested();
        progress?.Invoke(L($"Lendo as roupas de {files.Plugins.Count} plugins", $"Reading the outfits of {files.Plugins.Count} plugins"));
        var read = PluginReader.Read(files);
        var garments = new List<EquippedArmor>();
        int unnamed = 0, accessories = 0;
        foreach (var armor in read.Armor)
        {
            if (!Worn(armor).Any(addon => addon.Mesh is not null && !addon.FirstPersonOnly)) continue;
            if (!CoversBody(armor)) accessories++;
            else if (string.IsNullOrWhiteSpace(armor.Name)) unnamed++;
            else garments.Add(armor);
        }
        return new(instance, profile, files, garments, [.. files.Warnings, .. read.Warnings], unnamed, accessories);
    }

    /// <param name="plugins">Mods escolhidos na tela.</param>
    public ModGarments Choose(IEnumerable<string> plugins, FingerprintMemo? memo = null)
    {
        var chosen = plugins.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(this, _files, [.. _garments.Where(armor => chosen.Contains(armor.Id.Plugin))], memo);
    }

    /// <summary>As partes que o jogo veste ao equipar a peça como ela vem.</summary>
    internal static IEnumerable<FemaleAddon> Worn(EquippedArmor armor) => armor.Addons.Where(addon => (addon.AddonIndex ?? 0) == armor.DefaultAddonIndex);

    /// Cabelo, rosto, olhos, boca, pescoço, anel, mãos, Pip-Boy e afins: ocupando só isso, a peça não veste nada que o SAKR descreva.
    private const uint NotBody = 1u << 0 | 1u << 1 | 1u << 2 | 1u << 4 | 1u << 5 | 1u << 16 | 1u << 17 | 1u << 18 | 1u << 19 | 1u << 20 | 1u << 21 | 1u << 22 | 1u << 23 | 1u << 29 | 1u << 30 | 1u << 31;

    private static bool CoversBody(EquippedArmor armor)
    {
        uint slots = armor.Slots ?? 0;
        // Sem essa informação, quem decide é a pessoa.
        return slots == 0 || (slots & ~NotBody) != 0;
    }

    internal static bool IsGame(string plugin) => plugin.Equals("Fallout4.esm", StringComparison.OrdinalIgnoreCase)
        || plugin.StartsWith("DLC", StringComparison.OrdinalIgnoreCase) && plugin.EndsWith(".esm", StringComparison.OrdinalIgnoreCase)
        || CreationClub().IsMatch(plugin);

    /// Como em ccBGSFO4001-PipBoy(Black).esl.
    [System.Text.RegularExpressions.GeneratedRegex(@"^cc[a-z]{3}fo4\d{3}-", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex CreationClub();
}
