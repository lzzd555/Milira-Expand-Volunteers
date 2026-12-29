using System;
using AncotLibrary;
using HarmonyLib;
using Milira;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

internal enum FortZone { Wall, Artillery, Watch, Archive, Mobile }

/// <summary>每个岗哨只认自己的防区。中央骑士在入侵时将防守点改到突破口，不重建 Lord。</summary>
public sealed class LordJob_FortressGuard : LordJob_DefendPoint
{
    private IntVec3 center, post, rally;
    private FortZone zone;
    private bool responding;
    public LordJob_FortressGuard() { }

    internal LordJob_FortressGuard(IntVec3 center, IntVec3 post, FortZone zone)
        : base(post, wanderRadius: zone is FortZone.Artillery or FortZone.Mobile ? 0f : 1.5f,
            defendRadius: zone == FortZone.Mobile ? 14f : 11f, addFleeToil: false)
    {
        this.center = center;
        this.post = rally = post;
        this.zone = zone;
    }

    public override bool CanAutoAddPawns => false;
    public override bool ShouldRemovePawn(Pawn p, PawnLostCondition reason) => reason != PawnLostCondition.Incapped;
    internal bool AtPost(IntVec3 c) => c == post;

    internal bool Inside(IntVec3 cell)
    {
        if (!cell.IsValid) return false;
        var delta = cell - center;
        int r = FortressDefense.Radius(center, cell);
        return zone switch
        {
            FortZone.Mobile => responding ? r <= 44 : cell == post,
            FortZone.Artillery => cell == post,
            FortZone.Watch => delta.x is >= -14 and <= -4 && delta.z is >= 3 and <= 8,
            FortZone.Archive => delta.x is >= 4 and <= 14 && delta.z is >= -13 and <= -3,
            _ => r is >= 21 and <= 44 && cell.InHorDistOf(post, 13f)
        };
    }

    public override bool ValidateAttackTarget(Pawn searcher, Thing target)
    {
        if (target is Pawn { IsPrisoner: true } || zone == FortZone.Mobile && !responding) return false;
        if (Inside(target.Position)) return true;
        if (zone == FortZone.Mobile || searcher.equipment?.Primary?.def.IsRangedWeapon != true) return false;
        // 室内驻军可以守着门向外开火，不能向隔墙北侧囚室开火。
        return zone == FortZone.Wall ? FortressDefense.Radius(center, target.Position) > 20 :
            zone == FortZone.Watch ? target.Position.z < center.z + 9 :
            zone == FortZone.Archive && FortressDefense.Radius(center, target.Position) < 20;
    }

    internal void Intercept(Pawn pawn, Pawn target, bool flank)
    {
        bool canAttack = target != null && pawn.HostileTo(target);
        if (!canAttack && !responding) return;
        bool initial = !responding;
        responding = canAttack;
        var goal = post;
        if (responding)
        {
            // 机动队可以在内院尚未揭雾时出发，不依靠玩家开门唤醒。
            pawn.mindState.Active = true;
            var delta = target.Position - center;
            int x = delta.x, z = delta.z;
            if (flank)
            {
                if (Math.Abs(x) >= Math.Abs(z)) z += z >= 0 ? -7 : 7;
                else x += x >= 0 ? -7 : 7;
            }
            goal = center + new IntVec3(x, 0, z);
            // 给近战跟随者留出相邻落脚格。目标会移动，约半秒才重新选点一次。
            foreach (var c in GenRadial.RadialCellsAround(goal, 4.9f, true))
                if (Inside(c) && c.Standable(Map) && c.GetFirstPawn(Map) == null &&
                    Map.pawnDestinationReservationManager.CanReserve(c, pawn, false) &&
                    pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                {
                    goal = c;
                    break;
                }
        }
        if (rally != goal && lord.CurLordToil is LordToil_DefendPoint duty)
        {
            rally = goal;
            duty.SetDefendPoint(goal);
            duty.UpdateAllDuties();
        }
        if (!responding)
        {
            pawn.mindState.enemyTarget = null;
            Return(pawn);
            return;
        }

        if (pawn.CurJob?.def == JobDefOf.CastJump) return;
        if (pawn.kindDef == FieldRosters.Kind(FieldUnit.KnightIII) && TryJump(pawn, target)) return;
        if (!initial && (pawn.Position.InHorDistOf(target.Position, 9f) ||
            pawn.pather.Moving && pawn.pather.Destination.Cell.InHorDistOf(goal, 4f))) return;
        if (goal.Standable(Map) && pawn.CanReach(goal, PathEndMode.OnCell, Danger.Deadly))
        {
            var job = JobMaker.MakeJob(JobDefOf.Goto, goal);
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            job.expiryInterval = 180;
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }
    }

    private bool TryJump(Pawn pawn, Pawn target)
    {
        int d = (pawn.Position - target.Position).LengthHorizontalSquared;
        if (d < 16 || d > 141) return false;
        var jump = pawn.abilities?.GetAbility(DefDatabase<AbilityDef>.GetNamed("Milira_GuardKnightJump"), true);
        if (jump == null || !jump.CanCast) return false;
        foreach (var c in GenAdj.CellsAdjacent8Way(target))
        {
            if (!Inside(c) || c.GetFirstPawn(Map) != null || !c.Standable(Map)
                || !jump.verb.ValidateTarget(c, showMessages: false)) continue;
            pawn.jobs.StartJob(jump.GetJob(c,c), JobCondition.InterruptForced);
            return true;
        }
        return false;
    }

    private void Return(Pawn pawn)
    {
        if (pawn.Position == post || pawn.pather.Moving && pawn.pather.Destination.Cell == post) return;
        if (pawn.CanReach(post, PathEndMode.OnCell, Danger.Deadly))
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, post), JobCondition.InterruptForced);
    }

    public override void LordJobTick()
    {
        foreach (Pawn pawn in lord.ownedPawns)
        {
            if (!pawn.Spawned || pawn.Downed || pawn.pather == null) continue;
            if (!Inside(pawn.Position))
            {
                if (lord.ticksInToil % 30 == 0) Return(pawn);
                continue;
            }
            if (!pawn.pather.Moving || Inside(pawn.pather.nextCell) && Inside(pawn.pather.Destination.Cell)) continue;
            pawn.pather.StopDead();
            pawn.mindState.enemyTarget = null;
            pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_Combat, 45), JobCondition.InterruptForced);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref center, "center");
        Scribe_Values.Look(ref post, "post");
        Scribe_Values.Look(ref rally, "rally");
        Scribe_Values.Look(ref zone, "zone");
        Scribe_Values.Look(ref responding, "responding");
    }
}

// 米莉安恒定思维树能独立发起跃击。落地前再限制本要塞的骑士，防止追出外墙。
[HarmonyPatch(typeof(Verb_CastAbilityMiliraFly_KnightCharge), "TryCastShot")]
internal static class Patch_FortressKnight
{
    private static bool Prefix(Verb __instance) =>
        __instance.CasterPawn?.GetLord()?.LordJob is not LordJob_FortressGuard guard ||
        guard.Inside(__instance.CurrentTarget.Cell);
}

// 展开的不落要塞由米莉拉模组另行创建。限本地点和原机体，其他任务与玩家机体照旧。
[HarmonyPatch(typeof(Building_SpinTurretGun), nameof(Building_SpinTurretGun.TryFindNewTarget))]
internal static class Patch_FortressTarget
{
    internal static bool IsDefender(Thing gun) =>
        gun is Building_TurretGunFortress && gun.Faction != Faction.OfPlayer &&
        gun.Map?.Parent is Site site && site.parts.Count > 0 && site.MainSitePartDef == VolunDefOf.Volun_PrisonFortress &&
        gun.TryGetComp<CompThingContainer_Milian>()?.innerPawn?.GetLord()?.LordJob is LordJob_FortressGuard;

    private static bool Prefix(Building_SpinTurretGun __instance, ref LocalTargetInfo __result)
    {
        if (!IsDefender(__instance)) return true;
        var flags = TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable | TargetScanFlags.NeedNotUnderThickRoof;
        __result = (Thing)AttackTargetFinder.BestShootTargetFromCurrentPosition(__instance, flags,
            t => t is not Pawn { IsPrisoner: true } && FortressDefense.SafeShot(__instance.Map, t.Position));
        return false;
    }
}

[HarmonyPatch(typeof(Verb_Shoot_Fortress), "TryCastShot")]
internal static class Patch_FortressShot
{
    private static bool Prefix(Verb __instance) => !Patch_FortressTarget.IsDefender(__instance.Caster) ||
        FortressDefense.SafeShot(__instance.Caster.Map, __instance.CurrentTarget.Cell);
}
