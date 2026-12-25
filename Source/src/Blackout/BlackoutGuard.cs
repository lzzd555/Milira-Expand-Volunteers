using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>防区取最近目标和外墙的交集。守点均为地图格，建筑损毁不触发换防。</summary>
public sealed class LordJob_BlackoutGuard : LordJob_DefendPoint
{
    private IntVec3 center, objective, other, post;
    private int radius;
    public LordJob_BlackoutGuard() { }

    internal LordJob_BlackoutGuard(IntVec3 center, IntVec3 tower, IntVec3 objective, IntVec3 post, int radius)
        : base(post, wanderRadius: 1.5f, defendRadius: 8f, addFleeToil: false)
    {
        this.center = center;
        this.objective = objective;
        other = tower;
        this.post = post;
        this.radius = radius;
    }

    public override bool CanAutoAddPawns => false;
    internal bool Inside(IntVec3 c)
    {
        if (!c.IsValid || !post.InHorDistOf(c, 10f) || c.x <= center.x - radius || c.x >= center.x + radius
            || c.z <= center.z - radius || c.z >= center.z + radius) return false;
        int d = (c - objective).LengthHorizontalSquared;
        if (objective != center) return d < (c - center).LengthHorizontalSquared;
        return d <= (c - other).LengthHorizontalSquared && d <= (c - (center + center - other)).LengthHorizontalSquared;
    }

    public override bool ValidateAttackTarget(Pawn searcher, Thing target) =>
        searcher.equipment?.Primary?.def.IsRangedWeapon == true || Inside(target.Position);

    public override void LordJobTick()
    {
        // 每次前进都复核下一格，防止原版为绕路或追逐移动目标穿出防区。
        for (int i = lord.ownedPawns.Count - 1; i >= 0; i--)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (!pawn.Spawned || pawn.Downed || pawn.pather == null) continue;
            if (!Inside(pawn.Position))
            {
                // 外力拖出时允许自行回防，禁止继续向外追击。
                if (pawn.pather.Moving && pawn.pather.Destination.Cell == post) continue;
                if (lord.ticksInToil % 30 == 0 && pawn.CanReach(post, PathEndMode.OnCell, Danger.Deadly))
                    pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, post), JobCondition.InterruptForced);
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
        Scribe_Values.Look(ref center, "fieldCenter");
        Scribe_Values.Look(ref objective, "objective");
        Scribe_Values.Look(ref other, "tower");
        Scribe_Values.Look(ref post, "post");
        Scribe_Values.Look(ref radius, "fieldRadius");
    }
}

// 本体 MilianConstant 的移动技能在普通 Defend 职责以外独立触发，发射前再查真实落点。
[HarmonyPatch(typeof(Milira.Verb_CastAbilityMiliraFly_KnightCharge), "TryCastShot")]
internal static class Patch_BlackoutKnight
{
    internal static bool Prefix(Verb __instance) => __instance.CasterPawn?.GetLord()?.LordJob is not LordJob_BlackoutGuard g
        || g.Inside(__instance.CurrentTarget.Cell);
}

[HarmonyPatch(typeof(Milira.Verb_CastAbilityMiliraFly_Rook), "TryCastShot")]
internal static class Patch_BlackoutRook
{
    private static bool Prefix(Verb __instance) => Patch_BlackoutKnight.Prefix(__instance);
}
