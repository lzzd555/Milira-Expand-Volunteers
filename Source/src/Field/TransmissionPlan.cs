using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using static MiliraVolunteers.FieldUnit;

namespace MiliraVolunteers;

/// <summary>只有待接电文能追加第四段。任务接取后独占这份快照。</summary>
public sealed class TransmissionPlan : IExposable
{
    public float Wealth;
    public List<TransmissionWave> Waves = new();
    public int Reward => Waves.Sum(w => w.Reward);
    public int Count => Waves.Sum(w => w.Count);
    public int Power => Waves.Sum(w => w.Power);
    public int Budget => Waves.Sum(w => w.Budget);
    public bool Valid
    {
        get
        {
            if (Waves?.Count is not (3 or 4)) return false;
            for (int i = 0; i < Waves.Count; i++)
                if (Waves[i]?.Valid != true || Waves[i].Number != i + 1) return false;
            return true;
        }
    }

    public static TransmissionPlan Create(float wealth, bool fourth)
    {
        var plan = new TransmissionPlan { Wealth = float.IsFinite(wealth) ? Math.Max(0f, wealth) : 0f };
        for (int i = 1; i <= 3; i++) plan.Waves.Add(TransmissionWave.Create(plan.Wealth, i));
        if (fourth) plan.UnlockFourth();
        return plan;
    }

    internal void UnlockFourth()
    {
        if (Waves?.Count == 3) Waves.Add(TransmissionWave.Create(Wealth, 4));
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Wealth, "wealth");
        Scribe_Collections.Look(ref Waves, "waves", LookMode.Deep);
    }
}

public sealed class TransmissionWave : IExposable
{
    private sealed record Formation(FieldUnit[] First, FieldUnit[] Second = null, FieldUnit[] Third = null);
    private sealed record Segment(int Basis, int Points, int Seconds, int[] Weights, Formation[] Tiers);
    private static readonly Segment[] Segments =
    [
        new(504, 35, 45, [100],
        [
            new([PawnII, PawnII, PawnIII]),
            new([PawnII, PawnIII, PawnIII]),
            new([PawnII, PawnIII, PawnIII, BishopII]),
            new([PawnII, PawnIII, PawnIII, PawnIII, BishopII]),
            new([PawnII, PawnIII, PawnIII, PawnIII, BishopII, BishopI]),
            new([PawnII, PawnIII, PawnIII, PawnIII, BishopII, BishopI, PawnIV])
        ]),
        new(1488, 100, 60, [49,51],
        [
            new([PawnI, PawnI, PawnIII, PawnIII], [KnightIII, KnightIII]),
            new([PawnI, PawnI, PawnIII, PawnIV], [KnightIII, KnightIII, KnightII]),
            new([PawnI, PawnI, PawnIII, PawnIII, PawnIII, BishopII], [KnightIII, KnightIII, KnightIII]),
            new([PawnI, PawnI, PawnIII, PawnIII, RookI, BishopIII], [KnightIII, KnightIII, KnightI, KnightI, KnightII]),
            new([PawnI, PawnI, PawnIII, PawnIII, RookIII, RookI, BishopIII], [KnightIII, KnightIII, KnightIII, KnightII, KnightII]),
            new([PawnI, PawnI, PawnIII, PawnIII, PawnIII, RookI, RookIII, BishopIII], [KnightIII, KnightIII, KnightIII, KnightIII, KnightI, KnightII, KnightII])
        ]),
        new(2496, 165, 75, [66,34],
        [
            new([BishopIV, BishopIV, PawnIV, PawnIII, PawnIII, PawnIII], [KnightII, KnightII, KnightII]),
            new([BishopIV, BishopIV, PawnIV, PawnIII, PawnIII, PawnIII, BishopII, PawnII], [KnightII, KnightII, KnightII, KnightI]),
            new([BishopIV, BishopIV, PawnIV, PawnIII, PawnIII, PawnIII, BishopI, BishopII, RookII], [KnightII, KnightII, KnightII, KnightI, KnightIII]),
            new([BishopIV, BishopIV, PawnIV, PawnIV, PawnIII, PawnIII, PawnIII, BishopI, BishopII, BishopIII, BishopIII], [KnightII, KnightII, KnightII, KnightI, KnightIII, KnightIV]),
            new([BishopIV, BishopIV, BishopIV, PawnIV, PawnIII, PawnIII, PawnIII, BishopI, BishopII, BishopII, BishopIII, BishopIII, RookII, PawnII],
                [KnightII, KnightII, KnightII, KnightI, KnightIII, KnightIII, KnightIV]),
            new([BishopIV, BishopIV, BishopIV, PawnIV, PawnIII, PawnIII, PawnIII, BishopI, BishopII, BishopII, BishopII, RookI, RookI, BishopIII, BishopIII, RookII],
                [KnightII, KnightII, KnightII, KnightI, KnightIII, KnightIII, KnightIII, KnightIV])
        ]),
        new(4008, 200, 90, [40,38,22],
        [
            new([BishopIII, BishopIII, BishopIV, PawnIII, PawnIII], [RookIII, KnightIII, KnightIII, KnightIV], [RookI, RookII]),
            new([BishopIII, BishopIII, BishopIV, PawnIII, PawnIII, PawnII, BishopII], [RookIII, KnightIII, KnightIII, KnightIV, KnightI, PawnI], [RookI, RookII, PawnIII]),
            new([BishopIII, BishopIII, BishopIII, BishopIV, BishopIV, PawnIII, PawnIII, PawnII, BishopII],
                [RookIII, KnightIII, KnightIII, KnightIV, KnightIV, KnightI, KnightI], [RookI, RookII, PawnIII, BishopI]),
            new([BishopIII, BishopIII, BishopIII, BishopIV, BishopIV, BishopIV, PawnIII, PawnIII, PawnII, BishopII],
                [RookIII, RookIII, KnightIII, KnightIII, KnightIV, KnightIV, KnightI, KnightII, PawnI], [RookI, RookI, RookII, RookII, BishopI]),
            new([BishopIII, BishopIII, BishopIII, BishopIII, BishopIV, BishopIV, BishopIV, PawnIII, PawnIII, PawnIII, PawnII, BishopII, BishopII],
                [RookIII, RookIII, KnightIII, KnightIII, KnightIII, KnightIV, KnightIV, KnightIV, KnightI, KnightII], [RookI, RookI, RookII, BishopI, RookIII, RookIV]),
            new([BishopIII, BishopIII, BishopIII, BishopIII, BishopIII, BishopIV, BishopIV, BishopIV, PawnIII, PawnIII, PawnII, BishopII, BishopII, PawnIV, PawnIV],
                [RookIII, RookIII, RookIII, KnightIII, KnightIII, KnightIII, KnightIII, KnightIV, KnightIV, KnightIV, KnightI, KnightII],
                [RookI, RookI, RookII, RookII, BishopI, RookIII, RookIV])
        ])
    ];

    public int Number, Duration, Budget, Power, Reward, Count, Variant;
    public List<PawnKindDef> First, Second, Third;
    public int GroupCount => Number == 1 ? 1 : Number == 4 ? 3 : 2;
    public List<PawnKindDef> Group(int index) => index switch
    {
        0 => First, 1 => Second, 2 => Third, _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
    public int At(int index) => Number == 4 ? index switch { 1 => 1800, 2 => 2700, _ => 0 } : 0;
    public bool Valid
    {
        get
        {
            if (Number < 1 || Number > 4 || Power <= 0 || Power > Budget || Reward <= 0 || Duration <= 0) return false;
            int count = 0;
            for (int i = 0; i < GroupCount; i++)
            {
                var g = Group(i);
                if (g.NullOrEmpty() || !g.TrueForAll(FieldRosters.Usable)) return false;
                count += g.Count;
            }
            return count == Count;
        }
    }

    internal static TransmissionWave Create(float wealth, int number)
    {
        var spec = Segments[number - 1];
        int tier = FieldRosters.Tier(wealth);
        var row = spec.Tiers[tier];
        var wave = new TransmissionWave
        {
            Number = number, Duration = spec.Seconds * 60, Budget = (int)VolunteerQuote.Scale(wealth, spec.Basis),
            First = row.First.Select(FieldRosters.Kind).ToList(),
            Second = row.Second?.Select(FieldRosters.Kind).ToList() ?? new(),
            Third = row.Third?.Select(FieldRosters.Kind).ToList() ?? new()
        };
        if (!FieldRosters.Usable(FieldRosters.Kind(RookIV)))
            wave.Third.RemoveAll(p => p == null || p.defName == "Milian_Mechanoid_RookIV");
        var groups = new[] { wave.First, wave.Second, wave.Third };
        if (groups.Any(g => !g.TrueForAll(FieldRosters.Usable))) return wave;
        if (tier < 5 && wealth > FieldRosters.Thresholds[tier])
        {
            var next = spec.Tiers[tier+1];
            FieldUnit[][] nextGroups = [next.First, next.Second ?? [], next.Third ?? []];
            var upper = nextGroups.SelectMany(g => g).Select(FieldRosters.Kind).Where(FieldRosters.Usable).Sum(FieldRosters.Power);
            var expansion = new FieldRosters.Group[wave.GroupCount];
            for (int i = 0; i < expansion.Length; i++)
                expansion[i] = new FieldRosters.Group(groups[i], nextGroups[i], spec.Weights[i]);
            FieldRosters.Fill(wave.Budget, upper, 0, expansion);
        }
        wave.Variant = Rand.Range(0, 5) switch
        {
            3 when number == 4 => FieldRosters.Swap(wave.Second, KnightIII, KnightIV, 1),
            3 when number == 2 => FieldRosters.Swap(wave.First, PawnI, PawnII, 1),
            3 => FieldRosters.Swap(wave.First, PawnIII, BishopI, 1),
            4 => FieldRosters.Swap(wave.First, PawnIII, BishopII, 2),
            _ => 0
        };
        wave.Power = groups.Sum(g => g.Sum(FieldRosters.Power));
        wave.Count = groups.Sum(g => g.Count);
        wave.Reward = FieldRosters.Price(spec.Points, spec.Basis, wave.Power);
        return wave;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref Number, "wave");
        Scribe_Values.Look(ref Duration, "duration");
        Scribe_Values.Look(ref Budget, "budget");
        Scribe_Values.Look(ref Power, "power");
        Scribe_Values.Look(ref Reward, "reward");
        Scribe_Values.Look(ref Count, "count");
        Scribe_Values.Look(ref Variant, "variant");
        Scribe_Collections.Look(ref First, "first", LookMode.Def);
        Scribe_Collections.Look(ref Second, "second", LookMode.Def);
        Scribe_Collections.Look(ref Third, "third", LookMode.Def);
    }
}
