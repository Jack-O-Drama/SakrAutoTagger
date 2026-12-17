namespace Sakr.Classification;

/// <param name="Upper">De 0 (vestida) a 100 (nua), da cintura para cima.</param>
/// <param name="Lower">O mesmo, da cintura para baixo.</param>
public readonly record struct SakrScore(int Upper, int Lower)
{
    /// <summary>Nota geral do SAKR: a parte mais exposta pesa quatro vezes mais.</summary>
    public int Overall => (Math.Max(Upper, Lower) * 4 + Math.Min(Upper, Lower)) / 5;
}

/// <summary>
/// Nota que o SAKR 1.1.2 daria a um conjunto de keywords com os valores padrão do MCM. Segue SAKR_Player.psc passo a passo,
/// porque a ordem dos testes do script decide o resultado.
/// </summary>
public static class SakrRating
{
    public static SakrScore Of(IEnumerable<string> names)
    {
        var worn = names.ToHashSet(StringComparer.Ordinal);
        return new(Limit(Upper(worn)), Limit(Lower(worn)));

        // O script corta em 99 tudo que tem alguma roupa. Só a nudez chega a 100.
        static int Limit(int value) => value == Naked ? 100 : Math.Clamp(value, 0, 99);
    }

    private const int Naked = -1;

    private static int Upper(HashSet<string> worn)
    {
        bool Has(string name) => worn.Contains(name);
        if (Has("armorTopFull")) return 0;

        bool full = Has("topFull"), cleavage = !full && Has("topCleavage"), low = !full && !cleavage && Has("topLowCutCleavage");
        bool top = full || cleavage || low;
        // Sem base, o script nem lê as tags de top.
        bool side = top && Has("topTagSideBoob"), belly = top && Has("topTagCropTop"), shoulder = top && Has("topTagTankTop");
        bool back = top && Has("topTagHalterTop"), sheer = top && Has("topTagSheer"), tight = top && Has("topTagTight");
        double weight = 1;
        if (sheer)
        {
            weight = full ? .8 : cleavage ? .92 : .96;
            foreach (bool exposed in (ReadOnlySpan<bool>)[side, belly, shoulder, back]) if (!exposed) weight *= .98;
        }

        int Top(bool full, bool cleavage, bool side) => (full ? 5 : cleavage ? 20 : 40) + (side ? 15 : 0) + (belly ? 10 : 0)
            + (shoulder ? 10 : 0) + (back ? 10 : 0) + (tight ? 20 : 0);
        int Bra(int value) => value + (Has("braTagSheer") ? 10 : 0);

        if (Has("armorTopBreast"))
            return !top || belly && shoulder && back ? 70 : sheer ? (int)(70 * weight) : Top(true, false, false);
        if (Has("braNormal"))
            return !top ? Bra(80) : sheer ? (int)(Bra(80) * weight) : Top(full, cleavage || low, false);
        if (Has("armorTopLewd"))
            return !top || low && side && belly && shoulder && back ? 90 : sheer ? (int)(90 * weight) : Top(full, cleavage, side);
        if (top && !sheer) return Top(full, cleavage, side);
        if (Has("braBikini")) return (int)(Bra(88) * weight);
        if (Has("braMicroBikini")) return (int)(Bra(95) * weight);
        return weight == 1 ? Naked : (int)(100 * weight);
    }

    private static int Lower(HashSet<string> worn)
    {
        bool Has(string name) => worn.Contains(name);
        int value = Has("shoesHighHeels") ? 3 : Has("shoesKillerHeels") ? 15 : 0;
        if (Has("armorBottomFull")) return value;

        bool skirtSheer = false, pantsSheer = false;
        bool longSkirt = Has("skirtLong"), longPants = Has("pantsLong");
        int SkirtTight() => Has("skirtTagTight") ? 15 : 0;
        int PantsTight() => Has("pantsTagTight") ? 25 : 0;
        if (longSkirt)
        {
            skirtSheer = Has("skirtTagSheer");
            if (!skirtSheer) return value + 10 + SkirtTight();
        }
        if (longPants)
        {
            pantsSheer = Has("pantsTagSheer");
            if (!pantsSheer) return value + 5 + PantsTight();
        }
        if (Has("stockingsLong")) value += 2 + (Has("stockingsTagSheer") ? 12 : 0) + (Has("stockingsTagShiny") ? 10 : 0);

        bool shortSkirt = !longSkirt && Has("skirtShort"), shorts = !longPants && Has("pantsShorts");
        if (shortSkirt)
        {
            skirtSheer = Has("skirtTagSheer");
            if (!skirtSheer) return value + 40 + SkirtTight();
        }
        if (shorts)
        {
            pantsSheer = Has("pantsTagSheer");
            if (!pantsSheer) return value + 35 + PantsTight();
        }
        bool legs = skirtSheer && (longSkirt || shortSkirt) || pantsSheer && (longPants || shorts);
        bool butt = false;
        double Multiplier(bool half) => legs ? .8 : butt ? .92 : half ? .96 : 1;

        if (Has("armorBottomButt")) return value + (int)(70 * Multiplier(false));
        bool mini = !longSkirt && !shortSkirt && Has("skirtMini"), hot = !longPants && !shorts && Has("pantsHotPants");
        if (mini)
        {
            skirtSheer = Has("skirtTagSheer");
            if (!skirtSheer) return value + (int)(55 * Multiplier(false)) + SkirtTight();
        }
        if (hot)
        {
            pantsSheer = Has("pantsTagSheer");
            if (!pantsSheer) return value + (int)(45 * Multiplier(false)) + PantsTight();
        }
        butt = mini && skirtSheer || hot && pantsSheer;
        int Panty(int rating) => rating + (Has("pantyTagSheer") ? 10 : 0);

        if (Has("pantyNormal")) return value + (int)(Panty(80) * Multiplier(false));
        if (Has("armorBottomLewd")) return value + (int)(90 * Multiplier(false));
        if (!longSkirt && !shortSkirt && !mini && Has("skirtMicro"))
        {
            skirtSheer = Has("skirtTagSheer");
            if (!skirtSheer) return value + (int)(70 * Multiplier(false)) + SkirtTight();
        }
        if (!longPants && !shorts && !hot && Has("pantsThong"))
        {
            pantsSheer = Has("pantsTagSheer");
            if (!pantsSheer) return value + (int)(62 * Multiplier(skirtSheer)) + PantsTight();
        }
        bool any = skirtSheer || pantsSheer;
        if (Has("pantyThong")) return value + (int)(Panty(88) * Multiplier(any));
        if (Has("pantyGString")) return value + (int)(Panty(95) * Multiplier(any));
        return Multiplier(any) == 1 ? Naked : value + (int)(100 * Multiplier(any));
    }
}
