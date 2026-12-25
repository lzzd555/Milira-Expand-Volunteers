using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using static MiliraVolunteers.ManifestUnit;

namespace MiliraVolunteers;

internal enum ManifestUnit
{
    PawnI, PawnII, PawnIII, PawnIV, KnightI, KnightII, KnightIII, KnightIV,
    BishopI, BishopII, BishopIII, RookI, RookII, RookIII
}

/// <summary>「过境名单」入池时锁定三组兵力与报价。士兵Ⅱ和百夫长已包括在编制中。</summary>
public sealed class ManifestPlan : IExposable
{
    private const int BasePower = 2424;
    private const string Prefix = "Milian_Mechanoid_";
    private sealed record Tier(int Wealth, ManifestUnit[] Front, ManifestUnit[] Middle, ManifestUnit[] Rear);

    private static readonly Tier[] Tiers =
    {
        new(30000,
            [PawnI, KnightI, KnightI],
            [PawnII, PawnIII, BishopII, KnightII, PawnI],
            [PawnIV, PawnIII, PawnIII, PawnI]),
        new(100000,
            [KnightI, KnightII, PawnIII],
            [PawnII, BishopII, KnightII, PawnIII, BishopI, PawnI],
            [PawnIV, PawnIII, PawnIII, PawnIII, PawnI]),
        new(200000,
            [KnightI, KnightIII, RookI],
            [PawnII, RookII, KnightII, BishopII, PawnIII, PawnIII, BishopI],
            [PawnIV, PawnIII, PawnIII, KnightII, PawnI]),
        new(400000,
            [RookI, KnightIII, KnightIV, PawnIII],
            [PawnII, RookII, RookII, KnightII, BishopII, BishopI, BishopIII],
            [PawnIV, PawnIII, PawnIII, PawnIII, PawnIII, KnightII]),
        new(700000,
            [RookIII, RookI, KnightIII, KnightIV],
            [PawnII, RookII, RookII, RookII, KnightII, BishopII, PawnIII, BishopI, BishopIII],
            [PawnIV, PawnIII, PawnIII, KnightII, KnightI, PawnI, BishopIII]),
        new(1000000,
            [RookIII, RookIII, RookI, KnightIII, KnightIV],
            [PawnII, RookII, RookII, KnightII, KnightIV, BishopII, PawnIII, PawnIII, BishopI, BishopIII, PawnI],
            [PawnIV, PawnIII, PawnIII, PawnIII, PawnIII, KnightII, KnightI, PawnI, BishopIII])
    };

    public float Wealth, Multiplier, Budget;
    public int Count, Power, Variant;
    public List<PawnKindDef> Front, Middle, Rear;
    private int manifestReward, bothReward;

    public bool Valid => Variant is >= 0 and <= 2 && Power > 0 && Power <= Budget
        && manifestReward > 0 && bothReward == manifestReward + 50
        && Usable(Front, null) && Usable(Middle, Prefix + nameof(PawnII)) && Usable(Rear, Prefix + nameof(PawnIV))
        && Count == Front.Count + Middle.Count + Rear.Count;

    private static bool Usable(List<PawnKindDef> group, string expectedCarrier)
    {
        if (group.NullOrEmpty()) return false;
        foreach (var kind in group)
        {
            if (kind?.race?.race == null || kind.combatPower <= 0) return false;
            if (kind.defName != Prefix + nameof(PawnII) && kind.defName != Prefix + nameof(PawnIV)) continue;
            if (kind.defName != expectedCarrier) return false;
            expectedCarrier = null;
        }
        return expectedCarrier == null;
    }

    // 仅在名册成功带出时调用。可选调令固定加 50 点，不随财富缩放。
    public int Reward(bool withOrders) => withOrders ? bothReward : manifestReward;

    private static PawnKindDef Kind(ManifestUnit unit) => DefDatabase<PawnKindDef>.GetNamedSilentFail(Prefix + unit);
    private static int Strength(PawnKindDef kind) => (int)Math.Ceiling(kind.combatPower);

    public static ManifestPlan Create(float wealth)
    {
        wealth = float.IsFinite(wealth) ? Math.Max(0f, wealth) : 0f;
        int index = Math.Max(0, Array.FindLastIndex(Tiers, tier => wealth >= tier.Wealth));
        var tier = Tiers[index];
        decimal budget = VolunteerQuote.Scale(wealth, BasePower);
        var plan = new ManifestPlan
        {
            Wealth = wealth,
            Multiplier = (float)VolunteerQuote.Scale(wealth, 1),
            Budget = (float)budget,
            Front = tier.Front.Select(Kind).ToList(),
            Middle = tier.Middle.Select(Kind).ToList(),
            Rear = tier.Rear.Select(Kind).ToList()
        };
        if (!Usable(plan.Front, null) || !Usable(plan.Middle, Prefix + nameof(PawnII))
            || !Usable(plan.Rear, Prefix + nameof(PawnIV))) return plan;

        plan.Power = plan.Front.Sum(Strength) + plan.Middle.Sum(Strength) + plan.Rear.Sum(Strength);
        if (index < Tiers.Length - 1 && wealth > tier.Wealth)
            plan.Reinforce(Tiers[index + 1], (int)budget);

        // 仅在区间补兵后换一台。同一财富的标准、甲、乙始终同价。
        int roll = Rand.Range(0, 5);
        if (roll == 3 && Swap(plan.Middle, BishopII, BishopI)) plan.Variant = 1;
        if (roll == 4 && (wealth < 200000 ? Swap(plan.Front, KnightI, PawnIII)
                                         : Swap(plan.Front, RookI, RookII))) plan.Variant = 2;
        plan.Count = plan.Front.Count + plan.Middle.Count + plan.Rear.Count;
        // R5(250 × (1 + A/B) / 2)，只在最后取整。
        const int denominator = 2 * BasePower * 5;
        plan.manifestReward = 5 * ((250 * (BasePower + plan.Power) + denominator / 2) / denominator);
        plan.bothReward = plan.manifestReward + 50;
        return plan;
    }

    private static bool Swap(List<PawnKindDef> group, ManifestUnit from, ManifestUnit to)
    {
        int slot = group.IndexOf(Kind(from));
        var replacement = Kind(to);
        if (slot < 0 || replacement?.race?.race == null || replacement.combatPower != group[slot].combatPower)
            return false;
        group[slot] = replacement;
        return true;
    }

    private void Reinforce(Tier next, int budget)
    {
        var groups = new[] { Front, Middle, Rear };
        var targets = new[] { 26, 43, 31 };
        var upper = new[] { next.Front, next.Middle, next.Rear };
        int nextPower = upper.SelectMany(row => row).Select(Kind).Where(k => k != null).Sum(Strength);
        int limit = Math.Min(budget, nextPower);

        // 各档标准编制已用满骑士、战车名额。禁止重复携带者，执政官只在 40 万后补充。
        var options = upper.Select(row => row
            .Where(u => u is PawnI or PawnIII or BishopI or BishopII || u == BishopIII && Wealth >= 400000)
            .Select(Kind).Where(k => k?.race?.race != null && k.combatPower > 0).ToList()).ToArray();
        while (Power < limit)
        {
            int chosen = -1;
            int deficit = int.MinValue;
            PawnKindDef recruit = null;
            for (int i = 0; i < groups.Length; i++)
            {
                var group = groups[i];
                int gap = targets[i] * Power - group.Sum(Strength) * 100;
                if (gap <= deficit) continue;
                var candidates = options[i];
                var candidate = candidates.Where(k => Strength(k) <= limit - Power)
                    .OrderByDescending(k => candidates.Count(x => x == k) - group.Count(x => x == k))
                    .FirstOrDefault();
                if (candidate == null) continue;
                chosen = i;
                deficit = gap;
                recruit = candidate;
            }
            if (chosen < 0) break;
            groups[chosen].Add(recruit);
            Power += Strength(recruit);
        }
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Wealth, "wealth");
        Scribe_Values.Look(ref Multiplier, "multiplier");
        Scribe_Values.Look(ref Budget, "budget");
        Scribe_Values.Look(ref Variant, "variant");
        Scribe_Values.Look(ref Count, "count");
        Scribe_Values.Look(ref Power, "power");
        Scribe_Values.Look(ref manifestReward, "manifestReward");
        Scribe_Values.Look(ref bothReward, "bothReward");
        Scribe_Collections.Look(ref Front, "front", LookMode.Def);
        Scribe_Collections.Look(ref Middle, "middle", LookMode.Def);
        Scribe_Collections.Look(ref Rear, "rear", LookMode.Def);
    }
}
