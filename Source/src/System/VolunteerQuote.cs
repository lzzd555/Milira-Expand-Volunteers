using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>卡片入池时报价。只在第一次报价时读取财富，接取、开工和交付均沿用已存结果。</summary>
public sealed class VolunteerQuote : IExposable
{
    private static readonly (int wealth, decimal factor)[] Curve =
    {
        (30000, 1m), (100000, 1.25m), (200000, 1.6m),
        (400000, 2m), (700000, 2.5m), (1000000, 3m)
    };

    public float Wealth;
    public float Multiplier = 1f;
    public int Reward;
    public List<ThingDefCountClass> Supplies;
    public int Hours;
    public float HourlyExperience;
    public int Experience;
    // 2 级及以下、3～17 级、18 级及以上。开工时才知道使用哪档，独立保存各档避免读档后重算。
    private List<int> dispatchPoints;

    public static float RichestWealth()
    {
        var maps = Current.Game?.Maps;
        if (maps == null) return 0f;
        float richest = 0f;
        foreach (var map in maps)
        {
            if (map?.wealthWatcher == null || !map.IsPlayerHome) continue;
            float wealth = map.wealthWatcher.WealthTotal;
            if (wealth > richest && float.IsFinite(wealth)) richest = wealth;
        }
        return richest;
    }

    // 物资、外派和远征共用同一财富曲线，预算和件数取整前保留小数。
    internal static decimal Scale(float wealth, int amount)
    {
        decimal value = float.IsFinite(wealth) ? (decimal)(double)Math.Min(wealth, Curve[^1].wealth) : 0m;
        if (value <= Curve[0].wealth) return amount;
        for (int i = 1; i < Curve.Length; i++)
        {
            var (end, upper) = Curve[i];
            if (value > end) continue;
            var (start, lower) = Curve[i - 1];
            return amount * lower + amount * (upper - lower) * (value - start) / (end - start);
        }
        return amount * Curve[^1].factor;
    }

    public static VolunteerQuote Create(VolunteerMissionDef mission, float wealth, bool tutorial = false)
    {
        var quote = new VolunteerQuote { Wealth = float.IsFinite(wealth) ? Math.Max(0f, wealth) : 0f };
        decimal Scale(int amount) => VolunteerQuote.Scale(tutorial ? 0f : quote.Wealth, amount);
        static int Round5(decimal points) => 5 * (int)decimal.Floor(points / 5 + 0.5m);
        decimal DispatchScale(int amount) => amount + (Scale(amount) - amount) / 4;

        quote.Multiplier = (float)Scale(1);
        if (mission.kind == VolunteerMissionKind.Supply)
        {
            quote.Reward = Round5(Scale(mission.reward));
            quote.Supplies = new List<ThingDefCountClass>(mission.supplies.Count);
            foreach (var option in mission.supplies)
                quote.Supplies.Add(new ThingDefCountClass(option.thingDef, (int)decimal.Ceiling(Scale(option.count))));
            if (mission.defName == "Volun_Mission_Medicine")
            {
                // 先对工业医药取整，再按 1:2 折成草药。两种替代方案不能分别取整。
                var industrial = quote.Supplies.Find(o => o.thingDef.defName == "MedicineIndustrial");
                var herbal = quote.Supplies.Find(o => o.thingDef.defName == "MedicineHerbal");
                if (industrial != null && herbal != null) herbal.count = 2 * industrial.count;
            }
        }
        else if (mission.kind == VolunteerMissionKind.Dispatch)
        {
            quote.Hours = (int)decimal.Ceiling(DispatchScale(mission.hours));
            quote.HourlyExperience = (float)(50 + Scale(50));
            quote.Experience = (int)decimal.Round(50 * quote.Hours + Scale(50 * quote.Hours),
                MidpointRounding.AwayFromZero);
            quote.dispatchPoints = new List<int>(17);
            for (int level = 2; level <= 18; level++)
                quote.dispatchPoints.Add(Round5(DispatchScale(10 + 5 * level)));
        }
        return quote;
    }

    public int DispatchPoints(int level) => dispatchPoints[Math.Clamp(level, 2, 18) - 2];

    public static int Rations(int level) => level < 8 ? 2 : level < 12 ? 3 : level < 18 ? 4 : 5;

    public string Requirements(VolunteerMissionDef mission) => mission.kind switch
    {
        VolunteerMissionKind.Dispatch => "Volunteers.Mission.Work".Translate(
            mission.skill.LabelCap.Named("SKILL"), Hours.Named("HOURS")),
        VolunteerMissionKind.Supply => string.Join(" / ", Supplies.ConvertAll(VolunteerMissionDef.OptionLabel)),
        _ => mission.description
    };

    public void ExposeData()
    {
        Scribe_Values.Look(ref Wealth, "wealth");
        Scribe_Values.Look(ref Multiplier, "multiplier", 1f);
        Scribe_Values.Look(ref Reward, "reward");
        Scribe_Collections.Look(ref Supplies, "supplies", LookMode.Deep);
        Scribe_Values.Look(ref Hours, "hours");
        Scribe_Values.Look(ref HourlyExperience, "hourlyExperience");
        Scribe_Values.Look(ref Experience, "experience");
        Scribe_Collections.Look(ref dispatchPoints, "dispatchPoints", LookMode.Value);
    }
}
