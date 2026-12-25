using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace MiliraVolunteers;

internal enum FieldUnit
{
    PawnI, PawnII, PawnIII, PawnIV,
    KnightI, KnightII, KnightIII, KnightIV,
    BishopI, BishopII, BishopIII, BishopIV,
    RookI, RookII, RookIII, RookIV
}

/// <summary>按入池财富从低档向下一档补兵。先锁定常驻组、特种单位与炮位，再做等战力替换。</summary>
internal static class FieldRosters
{
    internal static readonly int[] Thresholds = [30000, 100000, 200000, 400000, 700000, 1000000];

    internal static int Tier(float wealth) =>
        Math.Max(0, Array.FindLastIndex(Thresholds, floor => wealth >= floor));

    internal static PawnKindDef Kind(FieldUnit unit) =>
        DefDatabase<PawnKindDef>.GetNamedSilentFail("Milian_Mechanoid_" + unit);

    internal static bool Usable(PawnKindDef kind) => kind?.race?.race != null && kind.combatPower > 0;
    internal static int Power(PawnKindDef kind) => (int)Math.Ceiling(kind.combatPower);

    internal static int Price(int points, int basis, int actual)
    {
        int denominator = 2 * basis * 5;
        return 5 * ((points * (basis + actual) + denominator / 2) / denominator);
    }

    internal static int Swap(List<PawnKindDef> group, FieldUnit from, FieldUnit to, int variant)
    {
        int slot = group.IndexOf(Kind(from));
        var replacement = Kind(to);
        if (slot < 0 || !Usable(replacement) || replacement.combatPower != group[slot].combatPower) return 0;
        group[slot] = replacement;
        return variant;
    }

    internal sealed class Group
    {
        internal readonly List<PawnKindDef> Units;
        internal readonly int Weight;
        internal readonly int Copies;
        internal int Strength;
        private readonly List<PawnKindDef> options = new();

        internal Group(List<PawnKindDef> units, FieldUnit[] next, int weight, int copies = 1)
        {
            Units = units;
            Weight = weight;
            Copies = copies;
            Strength = units.Sum(Power) * copies;
            // 各节点已配满骑士上限。区间仅补普通兵和基础主教，避免特种单位提前解锁。
            foreach (var unit in next)
            {
                if (unit is not (FieldUnit.PawnI or FieldUnit.PawnII or FieldUnit.PawnIII or FieldUnit.PawnIV
                    or FieldUnit.BishopI or FieldUnit.BishopII)) continue;
                var def = Kind(unit);
                if (Usable(def)) options.Add(def);
            }
        }

        internal PawnKindDef Choose(int space)
        {
            PawnKindDef choice = null;
            int best = int.MinValue;
            foreach (var def in options)
            {
                if (Power(def) * Copies > space) continue;
                int gap = options.Count(k => k == def) - Units.Count(k => k == def);
                if (gap <= best) continue;
                choice = def;
                best = gap;
            }
            return choice;
        }
    }

    internal static void Fill(int budget, int nextPower, int towers, params Group[] groups)
    {
        int current = towers + groups.Sum(g => g.Strength);
        // 依次确定补充顺序。预算尚不足下一整组时，最多补到该步之前，避免财富增加反而少兵。
        while (current < budget && current < nextPower)
        {
            Group chosen = null;
            PawnKindDef unit = null;
            int deficit = int.MinValue;
            foreach (var group in groups)
            {
                int gap = current * group.Weight - 100 * group.Strength;
                if (gap <= deficit) continue;
                var candidate = group.Choose(nextPower - current);
                if (candidate == null) continue;
                chosen = group;
                unit = candidate;
                deficit = gap;
            }
            if (unit == null) break;
            int cost = Power(unit) * chosen.Copies;
            if (current + cost > budget)
            {
                // 用较轻的整组填充余量，不能预支下一步的战力。
                var lighter = chosen.Choose(budget - current);
                if (lighter != null) chosen.Units.Add(lighter);
                break;
            }
            chosen.Units.Add(unit);
            chosen.Strength += cost;
            current += cost;
        }
    }
}
