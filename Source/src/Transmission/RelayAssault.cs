using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

public sealed class LordJob_TransmissionAttack : LordJob
{
    internal const string Withdraw = "Volun.Relay.Withdraw";
    internal int QuestId;
    private Building target;

    public LordJob_TransmissionAttack() { }
    internal LordJob_TransmissionAttack(Building relay, int questId)
    {
        target = relay;
        QuestId = questId;
    }

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;
    public override bool ShouldRemovePawn(Pawn pawn, PawnLostCondition reason) => reason != PawnLostCondition.Incapped;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var attack = new Attack();
        var exit = new LordToil_ExitMapAndDefendSelf();
        graph.AddToil(attack);
        graph.AddToil(exit);
        var end = new Transition(attack, exit);
        end.AddTrigger(new Trigger_Memo(Withdraw));
        end.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(end);
        return graph;
    }

    private sealed class Attack : LordToil
    {
        public override bool ForceHighStoryDanger => true;
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            var tower = ((LordJob_TransmissionAttack)lord.LordJob).target;
            var duty = DefDatabase<DutyDef>.GetNamed("Volun_RelayAssault");
            foreach (var p in lord.ownedPawns) p.mindState.duty = new PawnDuty(duty, tower);
        }
    }

    public override void LordJobTick()
    {
        if (lord.CurLordToil is Attack && target?.Spawned != true) lord.ReceiveMemo(Withdraw);
    }

    public override bool ValidateAttackTarget(Pawn searcher, Thing enemy) =>
        lord.CurLordToil is not Attack || enemy == target || searcher.Position.InHorDistOf(enemy.Position, 16f)
        || (target != null && enemy.Position.InHorDistOf(target.Position, 12f));

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref target, "relay");
        Scribe_Values.Look(ref QuestId, "transmissionQuest");
    }
}

/// <summary>接敌范围内允许还击。没有近敌时强制推进、破障或直接射击电台。</summary>
public sealed class JobGiver_RelayAssault : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn.mindState.duty?.focus.Thing is not Building_VolunRelay { Spawned: true } relay
            || pawn.Map != relay.Map || !pawn.HostileTo(relay)) return null;
        var verb = pawn.TryGetAttackVerb(relay);
        if (verb != null && !verb.verbProps.IsMeleeAttack)
        {
            if (verb.CanHitTargetFrom(pawn.Position, relay))
            {
                Job fire = JobMaker.MakeJob(JobDefOf.AttackStatic, relay);
                fire.maxNumStaticAttacks = 2;
                fire.endIfCantShootTargetFromCurPos = true;
                return fire;
            }
            if (pawn.Position.InHorDistOf(relay.Position, verb.EffectiveRange + 12f) &&
                CastPositionFinder.TryFindCastPosition(new CastPositionRequest
                {
                    caster = pawn,
                    target = relay,
                    verb = verb,
                    maxRangeFromTarget = verb.EffectiveRange
                }, out var spot) && spot != pawn.Position)
                return Advance(spot);
        }

        if (pawn.CanReach(relay, PathEndMode.Touch, Danger.Deadly))
        {
            if (verb == null || !verb.verbProps.IsMeleeAttack)
                foreach (var c in GenAdj.CellsAdjacent8Way(relay))
                    if (c.Standable(pawn.Map) && c.GetFirstPawn(pawn.Map) == null &&
                        pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly) &&
                        !pawn.CanReachImmediate(relay, PathEndMode.Touch))
                        return Advance(c);
            var job = JobMaker.MakeJob(JobDefOf.AttackMelee, relay);
            job.maxNumMeleeAttacks = 3;
            job.expiryInterval = 150;
            job.checkOverrideOnExpire = true;
            return job;
        }

        var traversal = TraverseParms.For(pawn, Danger.Deadly, TraverseMode.PassAllDestroyableThings);
        using var path = pawn.Map.pathFinder.FindPathNow(pawn.Position, relay, traversal, peMode: PathEndMode.Touch);
        if (!path.Found) return null;
        var blocker = path.FirstBlockingBuilding(out var before, pawn);
        return blocker == null ? null : DigUtility.PassBlockerJob(pawn, blocker, before, false, false);
    }

    private static Job Advance(IntVec3 spot)
    {
        var job = JobMaker.MakeJob(JobDefOf.Goto, spot);
        job.locomotionUrgency = LocomotionUrgency.Jog;
        job.expiryInterval = 100;
        return job;
    }
}
