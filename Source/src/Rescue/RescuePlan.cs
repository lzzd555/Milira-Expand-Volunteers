using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using static MiliraVolunteers.RescueUnit;

namespace MiliraVolunteers;

internal enum RescueUnit
{
    PawnI, PawnII, PawnIII, PawnIV, KnightI, KnightII, KnightIII, KnightIV, BishopI, BishopII, BishopIII, BishopIV
}

/// <summary>「一个都别落下」在入池时生成一次。地图、预览和结算共用同一份三路编制。</summary>
public sealed class RescuePlan : IExposable
{
    private const int BasePower = 1920;
    private const string Prefix = "Milian_Mechanoid_";
    private sealed record Tier(int Wealth, RescueUnit[] Front, RescueUnit[] Flank, RescueUnit[] Rear);

    // 对应 PLAN §2.2。必带单位已在各组内，骑士和枢机主教均已达到本档上限。
    private static readonly Tier[] Tiers =
    {
        new(30000,
            [PawnI, PawnI, PawnIII, PawnIII],
            [KnightI, KnightII],
            [PawnII, PawnII, PawnIII, BishopI]),
        new(100000,
            [PawnI, PawnI, PawnIII, PawnIII, PawnIV],
            [KnightI, KnightII, PawnII],
            [PawnI, PawnII, PawnIII, BishopII]),
        new(200000,
            [PawnI, PawnI, PawnIII, PawnIII, PawnIV, BishopII],
            [KnightI, KnightII, KnightIII],
            [PawnII, PawnII, PawnIII, PawnIII, BishopI]),
        new(400000,
            [PawnI, PawnI, PawnIII, PawnIII, PawnIV, BishopII, BishopI],
            [KnightI, KnightII, KnightIII, KnightIV],
            [BishopIV, PawnII, PawnII, PawnIII, BishopII]),
        new(700000,
            [PawnI, PawnI, PawnIII, PawnIII, PawnIII, PawnIV, BishopII, BishopI],
            [KnightI, KnightII, KnightIII, KnightIII, PawnII],
            [BishopIV, BishopIV, BishopIII, PawnII, PawnIII, BishopII]),
        new(1000000,
            [PawnI, PawnI, PawnIII, PawnIII, PawnIII, PawnIV, PawnIV, BishopII, BishopI],
            [KnightI, KnightII, KnightIII, KnightIII, KnightIV, PawnII],
            [BishopIV, BishopIV, BishopIII, PawnII, PawnII, PawnI, PawnIII, BishopI])
    };

    public float Wealth;
    public float Multiplier;
    public float Budget;
    public int Scene;
    public int Variant;
    public int Power;
    public List<PawnKindDef> Front, Flank, Rear;
    private int count;
    private List<int> rewards;

    public int Count => count;
    public bool Valid => Scene is >= 0 and <= 3 && Variant is >= 0 and <= 2
        && Power > 0 && Power <= Budget && rewards?.Count == 5
        && Usable(Front) && Usable(Flank) && Usable(Rear) && Front.Count + Flank.Count + Rear.Count == count;

    private static bool Usable(List<PawnKindDef> group) =>
        group is { Count: > 0 } && group.TrueForAll(kind => kind?.race?.race != null && kind.combatPower > 0);

    // 只对成功结算调用。零人生还时由任务另行判定是否清场。
    public int Reward(int survivors) => rewards[Math.Clamp(survivors, 0, 4)];

    private static PawnKindDef Kind(RescueUnit unit) => DefDatabase<PawnKindDef>.GetNamedSilentFail(Prefix + unit);
    private static int Strength(PawnKindDef kind) => (int)Math.Ceiling(kind.combatPower);

    public static RescuePlan Create(float wealth, bool first)
    {
        var plan = new RescuePlan
        {
            Wealth = float.IsFinite(wealth) ? Math.Max(0f, wealth) : 0f,
            Scene = first ? 0 : Rand.Range(0, 4)
        };
        plan.Multiplier = (float)VolunteerQuote.Scale(plan.Wealth, 1);
        decimal budget = VolunteerQuote.Scale(plan.Wealth, BasePower);
        plan.Budget = (float)budget;

        int index = Math.Max(0, Array.FindLastIndex(Tiers, tier => plan.Wealth >= tier.Wealth));
        var tier = Tiers[index];
        plan.Front = tier.Front.Select(Kind).ToList();
        plan.Flank = tier.Flank.Select(Kind).ToList();
        plan.Rear = tier.Rear.Select(Kind).ToList();
        if (!Usable(plan.Front) || !Usable(plan.Flank) || !Usable(plan.Rear)) return plan;

        plan.Power = plan.Front.Sum(Strength) + plan.Flank.Sum(Strength) + plan.Rear.Sum(Strength);
        if (index < Tiers.Length - 1 && plan.Wealth > tier.Wealth)
            plan.Reinforce(Tiers[index + 1], (int)budget);

        int roll = Rand.Range(0, 5);
        if (roll == 3 && Swap(plan.Front, PawnIII, BishopII)) plan.Variant = 1;
        if (roll == 4 && Swap(plan.Rear, PawnII, PawnI)) plan.Variant = 2;
        plan.count = plan.Front.Count + plan.Flank.Count + plan.Rear.Count;
        plan.rewards = new List<int>(5);
        for (int n = 0; n <= 4; n++)
        {
            // R5(100 + 65 × n × (1 + A/B)/2)，只在最终单笔上取整。
            int denominator = 2 * BasePower * 5;
            int bonus = (65 * n * (BasePower + plan.Power) + denominator / 2) / denominator;
            plan.rewards.Add(100 + 5 * bonus);
        }
        return plan;
    }

    private static bool Swap(List<PawnKindDef> group, RescueUnit from, RescueUnit to)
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
        var groups = new[] { Front, Flank, Rear };
        var targets = new[] { 40, 27, 33 };
        var upper = new[] { next.Front, next.Flank, next.Rear };
        // 上限按下一节点的实配计算，避免跨档后实际战力下降。
        int nextPower = upper.SelectMany(row => row).Select(Kind).Where(k => k != null).Sum(Strength);
        int limit = Math.Min(budget, nextPower);
        // 只补下一档同组的常规单位。骑士系、执政官和枢机主教留到对应节点。
        var options = upper.Select(row => row
            .Where(u => u is PawnI or PawnII or PawnIII or PawnIV or BishopI or BishopII)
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
        Scribe_Values.Look(ref Scene, "scene");
        Scribe_Values.Look(ref Variant, "variant");
        Scribe_Values.Look(ref Power, "power");
        Scribe_Values.Look(ref count, "count");
        Scribe_Collections.Look(ref Front, "front", LookMode.Def);
        Scribe_Collections.Look(ref Flank, "flank", LookMode.Def);
        Scribe_Collections.Look(ref Rear, "rear", LookMode.Def);
        Scribe_Collections.Look(ref rewards, "rewards", LookMode.Value);
    }
}
