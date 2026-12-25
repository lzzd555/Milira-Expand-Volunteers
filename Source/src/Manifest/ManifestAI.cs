using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

internal static class ManifestAI
{
    internal static void Start(Map map, List<Pawn> front, List<Pawn> middle, List<Pawn> rear,
        Pawn courier, Pawn captain, Thing manifest, Thing orders, IntVec3 checkpoint, IntVec3 bend, IntVec3 exit)
    {
        var column = new List<Pawn>(front.Count + middle.Count + rear.Count);
        column.AddRange(front);
        column.AddRange(middle);
        column.AddRange(rear);
        foreach (var pawn in column) pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
        var job = new LordJob_ManifestColumn(front, rear, courier, captain, manifest, orders, checkpoint, bend, exit);
        LordMaker.MakeNewLord(courier.Faction, job, map, column);
    }
}

/// <summary>同一押运队内各自推进。前卫开路，中队护送名册，后卫护送调令。</summary>
public sealed class LordJob_ManifestColumn : LordJob
{
    private Pawn courier, captain;
    private Thing manifest, orders;
    private IntVec3 checkpoint, bend, exit;
    private HashSet<int> vanguard = new(), rearguard = new();
    private Dictionary<int, int> stage = new();
    private IntVec3 lastDrop = IntVec3.Invalid;

    public LordJob_ManifestColumn() { }

    internal LordJob_ManifestColumn(List<Pawn> front, List<Pawn> rear, Pawn courier, Pawn captain,
        Thing manifest, Thing orders, IntVec3 checkpoint, IntVec3 bend, IntVec3 exit)
    {
        this.courier = courier;
        this.captain = captain;
        this.manifest = manifest;
        this.orders = orders;
        this.checkpoint = checkpoint;
        this.bend = bend;
        this.exit = exit;
        foreach (var pawn in front) vanguard.Add(pawn.thingIDNumber);
        foreach (var pawn in rear) rearguard.Add(pawn.thingIDNumber);
    }

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;
    public override bool ShouldRemovePawn(Pawn p, PawnLostCondition reason) => reason != PawnLostCondition.Incapped;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.AddToil(new ColumnToil());
        return graph;
    }

    private sealed class ColumnToil : LordToil
    {
        public override bool ForceHighStoryDanger => true;
        public override bool AllowSatisfyLongNeeds => false;
        public override void UpdateAllDuties() => ((LordJob_ManifestColumn)lord.LordJob).Assign(false);
    }

    public override void LordJobTick()
    {
        if (lord.ticksInToil % 15 == 0) Assign(true);
    }

    private bool OnMap(Thing file) => file != null && !file.Destroyed && (file.SpawnedParentOrMe?.Map ?? file.MapHeld) == Map;

    private static bool Carrying(Pawn pawn, Thing file) =>
        pawn is { Dead: false, Downed: false } && pawn.inventory?.innerContainer.Contains(file) == true;

    private void Assign(bool interrupt)
    {
        bool hasManifest = OnMap(manifest);
        bool hasOrders = OnMap(orders);
        bool escorted = hasManifest && Carrying(courier, manifest);
        if (hasManifest && !escorted && (manifest.Spawned || !lastDrop.IsValid)) lastDrop = manifest.PositionHeld;
        foreach (Pawn p in lord.ownedPawns)
        {
            if (p.mindState == null || p.Dead || p.Downed || !p.Spawned) continue;
            if (p == courier)
                Set(p, DefDatabase<DutyDef>.GetNamed("Volun_ManifestRunner"), exit);
            else if (p == captain)
                Set(p, DefDatabase<DutyDef>.GetNamed("Volun_ManifestAdvance"), exit);
            else if (!escorted && hasManifest)
            {
                // 玩家拿到名册后只在掉落处周边追击，不穿越全图追人。
                var hold = lastDrop.InHorDistOf(manifest.PositionHeld, 14f) ? manifest.PositionHeld : lastDrop;
                Set(p, DutyDefOf.Defend, hold, 10f);
            }
            else if (rearguard.Contains(p.thingIDNumber) && hasOrders)
                Guard(p, captain, orders, 6f);
            else if (vanguard.Contains(p.thingIDNumber) || !hasManifest)
                Set(p, DefDatabase<DutyDef>.GetNamed("Volun_ManifestAdvance"), exit);
            else
                Guard(p, courier, manifest, 4f);
        }

        void Guard(Pawn p, Pawn leader, Thing item, float radius)
        {
            if (Carrying(leader, item) && leader.Spawned)
                Set(p, DutyDefOf.Escort, leader, radius);
            else
                Set(p, DutyDefOf.Defend, item.PositionHeld, 9f);
        }

        void Set(Pawn pawn, DutyDef def, LocalTargetInfo focus, float radius = -1f)
        {
            var old = pawn.mindState.duty;
            if (old?.def == def && (old.focus == focus ||
                (def == DutyDefOf.Defend && old.focus.Cell.InHorDistOf(focus.Cell, 4f)))) return;
            pawn.mindState.duty = new PawnDuty(def, focus, radius);
            if (def == DutyDefOf.Defend) pawn.mindState.duty.wanderRadius = 4f;
            if (interrupt && pawn.CurJob != null) pawn.jobs.CheckForJobOverride();
        }
    }

    public override bool ValidateAttackTarget(Pawn searcher, Thing target)
    {
        if (searcher == courier) return false;
        var duty = searcher.mindState.duty;
        if (duty?.def == DutyDefOf.Defend || duty?.def == DutyDefOf.Escort)
            return duty.focus.Cell.InHorDistOf(target.Position, searcher.equipment?.Primary?.def.IsMeleeWeapon == false ? 29f : 13f);
        return true;
    }

    internal Job March(Pawn pawn)
    {
        if (pawn.Downed || !pawn.Spawned) return null;
        int id = pawn.thingIDNumber;
        int leg = stage.GetValueOrDefault(id);
        if (leg == 0 && pawn.Position.InHorDistOf(checkpoint, 3f)) stage[id] = leg = 1;
        if (leg == 1 && pawn.Position.InHorDistOf(bend, 3f)) stage[id] = leg = 2;
        if (leg < 2)
        {
            var destination = leg == 0 ? checkpoint : bend;
            foreach (var c in GenRadial.RadialCellsAround(destination, 3f, true))
                if (Reachable(pawn, c)) return Move(c);
            return Breach(pawn, destination);
        }

        // 原版 Goto 在行进中一碰撤离带就会离场。只在抵达目标边缘时启用，
        // 避免出生、被拉回起点或绕障经过别的边界时从错误方向离图。
        var along = exit.x == 0 || exit.x == Map.Size.x - 1 ? IntVec3.North : IntVec3.East;
        for (int i = 0; i <= 32; i++)
        {
            int offset = (i + 1) / 2;
            var spot = exit + along * (i % 2 == 0 ? offset : -offset);
            if (Reachable(pawn, spot))
                return Move(spot, pawn.Position.AdjacentTo8WayOrInside(spot));
        }
        return Breach(pawn, exit);
    }

    private static bool Reachable(Pawn pawn, IntVec3 cell) =>
        cell.InBounds(pawn.Map) && cell.Standable(pawn.Map) && pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly);

    private static Job Move(IntVec3 target, bool leave = false)
    {
        var job = JobMaker.MakeJob(JobDefOf.Goto, target);
        job.locomotionUrgency = LocomotionUrgency.Jog;
        job.expiryInterval = 100;
        job.exitMapOnArrival = leave;
        return job;
    }

    private static Job Breach(Pawn pawn, IntVec3 target)
    {
        var traversal = TraverseParms.For(pawn, Danger.Deadly, TraverseMode.PassAllDestroyableThings);
        using var path = pawn.Map.pathFinder.FindPathNow(pawn.Position, target, traversal);
        if (!path.Found) return null;
        Thing obstacle = path.FirstBlockingBuilding(out var before, pawn);
        return obstacle == null ? null : DigUtility.PassBlockerJob(pawn, obstacle, before, false, false);
    }

    public override void ExposeData()
    {
        Scribe_References.Look(ref courier, "courier");
        Scribe_References.Look(ref captain, "captain");
        Scribe_References.Look(ref manifest, "manifest");
        Scribe_References.Look(ref orders, "orders");
        Scribe_Values.Look(ref checkpoint, "checkpoint");
        Scribe_Values.Look(ref bend, "bend");
        Scribe_Values.Look(ref exit, "exit");
        Scribe_Values.Look(ref lastDrop, "lastDrop", IntVec3.Invalid);
        Scribe_Collections.Look(ref stage, "legs", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref vanguard, "front", LookMode.Value);
        Scribe_Collections.Look(ref rearguard, "rear", LookMode.Value);
    }
}

public sealed class JobGiver_ManifestRoute : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn) =>
        (pawn.GetLord()?.LordJob as LordJob_ManifestColumn)?.March(pawn);
}
