using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using static MiliraVolunteers.FieldUnit;

namespace MiliraVolunteers;

/// <summary>每翼炮位和驻军各生成两份。只计一次中央守军，双塔失守不回算初始战力。</summary>
public sealed class BlackoutPlan : IExposable
{
    internal const string LightDef = "MiliraTurret_Plasma";
    internal const string HeavyDef = "MiliraTurret_HeavyRailGun";
    private const int Basis = 2872;
    private sealed record Layout(int Small, int Large, FieldUnit[] Guards, FieldUnit[] Terminal);
    private static readonly Layout[] Layouts =
    [
        new(2, 1, [RookII, PawnI, PawnII], [BishopIII, PawnIII]),
        new(3, 1, [RookII, PawnI, PawnII, BishopI], [BishopIII, PawnIV]),
        new(4, 1, [RookII, BishopI, PawnII, PawnIII, PawnIII], [PawnIV, KnightII, BishopIII]),
        new(4, 2, [RookII, BishopI, PawnII, PawnIII, PawnIII, BishopII], [BishopIII, KnightIV, KnightI, PawnII]),
        new(5, 2, [RookII, BishopI, PawnII, PawnIII, PawnIII, BishopII, RookI], [BishopIII, KnightIV, PawnIV, KnightII, PawnIII]),
        new(6, 2, [RookII, BishopI, PawnII, PawnIII, PawnIII, BishopII, RookI, RookIII], [BishopIII, BishopIV, KnightIV, PawnIV, KnightII, KnightI])
    ];

    public float Wealth;
    public int Budget, Power, Count, Variant, Light, Heavy, TowerPower;
    public List<PawnKindDef> Wing, Center;
    private int reward;

    public bool Valid => TowerPower > 0 && Power > TowerPower && Power <= Budget && reward > 0
        && Light is >= 2 and <= 6 && Heavy is >= 1 and <= 2
        && !Wing.NullOrEmpty() && !Center.NullOrEmpty() && Count == Wing.Count * 2 + Center.Count
        && Wing.TrueForAll(FieldRosters.Usable) && Center.TrueForAll(FieldRosters.Usable);

    public int Reward(bool copied) => reward + (copied ? 50 : 0);

    public static BlackoutPlan Create(float wealth)
    {
        wealth = float.IsFinite(wealth) ? Math.Max(0f, wealth) : 0;
        int tier = FieldRosters.Tier(wealth);
        var layout = Layouts[tier];
        var plan = new BlackoutPlan
        {
            Wealth = wealth, Budget = (int)VolunteerQuote.Scale(wealth, Basis),
            Light = layout.Small, Heavy = layout.Large,
            Wing = layout.Guards.Select(FieldRosters.Kind).ToList(),
            Center = layout.Terminal.Select(FieldRosters.Kind).ToList()
        };
        if (!plan.Wing.TrueForAll(FieldRosters.Usable) || !plan.Center.TrueForAll(FieldRosters.Usable)) return plan;
        var small = DefDatabase<ThingDef>.GetNamedSilentFail(LightDef)?.building;
        var large = DefDatabase<ThingDef>.GetNamedSilentFail(HeavyDef)?.building;
        if (small == null || large == null || small.combatPower <= 0 || large.combatPower <= 0) return plan;
        int Turrets(Layout l) => 2 * (int)Math.Ceiling(l.Small * (double)small.combatPower + l.Large * large.combatPower);
        plan.TowerPower = Turrets(layout);

        if (tier < 5 && wealth > FieldRosters.Thresholds[tier])
        {
            // 炮位按六档成对解锁，区间内按两翼 51%、中央 21% 的缺口补充常规守军。
            var next = Layouts[tier+1];
            int GroupPower(FieldUnit[] roster) =>
                roster.Select(FieldRosters.Kind).Where(FieldRosters.Usable).Sum(FieldRosters.Power);
            int upper = Turrets(next) + 2 * GroupPower(next.Guards) + GroupPower(next.Terminal);
            FieldRosters.Fill(plan.Budget, upper, plan.TowerPower,
                new FieldRosters.Group(plan.Wing, next.Guards, 51, 2),
                new FieldRosters.Group(plan.Center, next.Terminal, 21));
        }

        plan.Variant = Rand.Range(0, 5) switch
        {
            3 => FieldRosters.Swap(plan.Wing, PawnII, PawnI, 1),
            4 => FieldRosters.Swap(plan.Wing, RookII, RookI, 2),
            _ => 0
        };
        plan.Count = plan.Wing.Count * 2 + plan.Center.Count;
        plan.Power = plan.TowerPower + 2 * plan.Wing.Sum(FieldRosters.Power) + plan.Center.Sum(FieldRosters.Power);
        plan.reward = FieldRosters.Price(300, Basis, plan.Power);
        return plan;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Wealth, "wealth");
        Scribe_Values.Look(ref Budget, "budget");
        Scribe_Values.Look(ref Power, "power");
        Scribe_Values.Look(ref TowerPower, "turretPower");
        Scribe_Values.Look(ref Count, "count");
        Scribe_Values.Look(ref Variant, "variant");
        Scribe_Values.Look(ref Light, "lightPerWing");
        Scribe_Values.Look(ref Heavy, "heavyPerWing");
        Scribe_Values.Look(ref reward, "reward");
        Scribe_Collections.Look(ref Wing, "wing", LookMode.Def);
        Scribe_Collections.Look(ref Center, "center", LookMode.Def);
    }
}
