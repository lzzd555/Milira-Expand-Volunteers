using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

internal readonly struct GeneralSupportState(int humanTier, bool orbitalUnlocked, bool miliraUnlocked)
{
    internal int HumanTier { get; } = humanTier;
    internal bool OrbitalUnlocked { get; } = orbitalUnlocked;
    internal bool MiliraUnlocked { get; } = miliraUnlocked;
}

/// <summary>将军身份以头衔为准。仅缓存持有人，三条支援线各自独立存档冷却。</summary>
internal sealed class GeneralProgress
{
    private Pawn general;
    private int reinforcementsReadyAt;
    private int strikeReadyAt;
    private int miliraReinforcementsReadyAt;

    internal Pawn General => HasRank(general) ? general : null;

    private static bool HasRank(Pawn pawn) =>
        pawn != null && !pawn.Destroyed && !pawn.Dead
        && pawn.health.hediffSet.HasHediff(VolunDefOf.Volun_GeneralRank);

    private static bool CanAppoint(Pawn pawn) =>
        pawn != null && !pawn.Destroyed && !pawn.Dead && pawn.IsFreeColonist && !pawn.IsQuestLodger()
        && pawn.abilities != null && pawn.skills != null && !DevelopmentalStageExtensions.Baby(pawn.DevelopmentalStage)
        && pawn.kindDef != VolunDefOf.Volun_Gunner && pawn.kindDef != VolunDefOf.Volun_Researcher
        && VolunteersStoryComponent.GetOrCreate()?.IsRescueVolunteer(pawn) != true;

    internal static List<Pawn> Candidates(Pawn current = null) =>
        PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists
            .Where(p => p != current && CanAppoint(p)).OrderBy(p => p.LabelShortCap).ToList();

    internal static void Appoint(Pawn pawn)
    {
        if (CanAppoint(pawn) && !HasRank(pawn))
            pawn.health.AddHediff(VolunDefOf.Volun_GeneralRank);
    }

    internal void ExposeData()
    {
        Scribe_References.Look(ref general, "volunGeneral");
        Scribe_Values.Look(ref reinforcementsReadyAt, "volunReinforcementsReadyAt");
        Scribe_Values.Look(ref strikeReadyAt, "volunStrikeReadyAt");
        Scribe_Values.Look(ref miliraReinforcementsReadyAt, "volunMiliraReinforcementsReadyAt");
    }

    internal void Restore(GeneralSupportState state)
    {
        // 旧档只有头衔和 LeaderPawnId。等地图和远行队恢复完毕再补能力，不重发晋升信。
        if (!HasRank(general))
            general = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists
                .FirstOrDefault(HasRank);
        Sync(state);
    }

    internal void Register(Pawn pawn, GeneralSupportState state)
    {
        if (General != null && general != pawn)
        {
            var oldRank = general.health.hediffSet.GetFirstHediffOfDef(VolunDefOf.Volun_GeneralRank);
            general.health.RemoveHediff(oldRank);
        }
        general = pawn;
        VolunteersStoryComponent.GetOrCreate()?.SetFlag(StoryFlags.LeaderPawnId, pawn.thingIDNumber);
        Sync(state);
    }

    internal void Unregister(Pawn pawn)
    {
        ApplyState(pawn, default);
        if (general != pawn) return;
        general = null;
        VolunteersStoryComponent.GetOrCreate()?.SetFlag(StoryFlags.LeaderPawnId, 0);
    }

    internal void Sync(GeneralSupportState state)
    {
        var pawn = General;
        if (pawn?.abilities == null) return;
        ApplyState(pawn, state);
    }

    internal void Notify(string bodyKey)
    {
        var pawn = General;
        if (pawn?.abilities == null) return;
        Find.LetterStack.ReceiveLetter(
            "Volunteers.General.Promoted".Translate(pawn.LabelShortCap.Named("GENERAL")),
            bodyKey.Translate(), LetterDefOf.PositiveEvent, pawn);
    }

    private void ApplyState(Pawn pawn, GeneralSupportState state)
    {
        var tracker = pawn.abilities;
        if (tracker == null) return;
        AbilityDef wanted = state.HumanTier switch
        {
            1 => VolunDefOf.Volun_Ability_CallVolunteers4,
            2 => VolunDefOf.Volun_Ability_CallVolunteers8,
            _ => null
        };
        // 先回收旧档位（含旧版 12 人档），再授予新档位。已存在的技能保留原实例与冷却。
        RemoveOther(VolunDefOf.Volun_Ability_CallVolunteers4);
        RemoveOther(VolunDefOf.Volun_Ability_CallVolunteers8);
        RemoveOther(VolunDefOf.Volun_Ability_CallVolunteers12);
        Grant(wanted, reinforcementsReadyAt);

        var strike = VolunDefOf.Volun_Ability_VolunteerOrbitalStrike;
        if (state.OrbitalUnlocked) Grant(strike, strikeReadyAt);
        else Remove(strike, ref strikeReadyAt);

        var milira = VolunDefOf.Volun_Ability_CallMiliraVolunteers;
        if (state.MiliraUnlocked) Grant(milira, miliraReinforcementsReadyAt);
        else Remove(milira, ref miliraReinforcementsReadyAt);

        void RemoveOther(AbilityDef def)
        {
            if (def != wanted) Remove(def, ref reinforcementsReadyAt);
        }

        void Remove(AbilityDef def, ref int readyAt)
        {
            Ability ability = tracker.GetAbility(def);
            if (ability == null) return;
            readyAt = Math.Max(readyAt, GenTicks.TicksGame + ability.CooldownTicksRemaining);
            tracker.RemoveAbility(def);
        }

        void Grant(AbilityDef def, int readyAt)
        {
            if (def == null || tracker.GetAbility(def) != null) return;
            tracker.GainAbility(def);
            int remaining = readyAt - GenTicks.TicksGame;
            if (remaining > 0) tracker.GetAbility(def).StartCooldown(remaining);
        }
    }
}

public sealed class HediffCompProperties_VolunGeneral : HediffCompProperties
{
    public HediffCompProperties_VolunGeneral() => compClass = typeof(HediffComp_VolunGeneral);
}

public sealed class HediffComp_VolunGeneral : HediffComp
{
    private int nextCheck;

    public override void CompPostPostAdd(DamageInfo? dinfo)
    {
        var system = VolunteerSystemComponent.GetOrCreate();
        if (system != null) system.Command.Register(Pawn, system.GeneralState);
    }

    public override void CompPostPostRemoved()
    {
        VolunteerSystemComponent.GetOrCreate()?.Command.Unregister(Pawn);
    }

    public override void CompPostTickInterval(ref float severityAdjustment, int delta)
    {
        int now = GenTicks.TicksGame;
        if (now < nextCheck) return;
        nextCheck = now + 2500;
        var system = VolunteerSystemComponent.GetOrCreate();
        if (system == null || Pawn.Dead) return;
        if (system.Command.General == Pawn)
            system.Command.Sync(system.GeneralState);
        else if (system.Command.General == null && Pawn.IsFreeColonist)
            system.Command.Register(Pawn, system.GeneralState);
    }
}
