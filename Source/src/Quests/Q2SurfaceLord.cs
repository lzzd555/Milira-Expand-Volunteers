using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>待命后从南门压进。转入原版总攻后不再锁定坐标。</summary>
public sealed class LordJob_Q2Advance : LordJob
{
    private IntVec3 staging;
    private IntVec3 entrance;
    private int attackTick;

    public LordJob_Q2Advance() { }

    public LordJob_Q2Advance(IntVec3 staging, IntVec3 entrance, int attackTick)
    {
        this.staging = staging;
        this.entrance = entrance;
        this.attackTick = attackTick;
    }

    public override bool AddFleeToil => false;

    internal void SyncAttackTick(int tick)
    {
        if (lord.CurLordToil is LordToil_DefendPoint) attackTick = tick;
    }

    // 原版 Defend 的射位会受据点半径约束，但近战工作可直接追逐 65 格内的目标。
    // 限制待命骑士的索敌范围，避免布防期提前冲出；防守集结点仍能还击。
    public override bool ValidateAttackTarget(Pawn searcher, Thing target)
    {
        if (lord.CurLordToil is not LordToil_DefendPoint) return true;
        return staging.InHorDistOf(target.Position, searcher.equipment?.Primary?.def.IsMeleeWeapon == false ? 32f : 8f);
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var wait = new LordToil_DefendPoint(staging, 7f, 3f);
        var advance = new LordToil_Q2Advance(entrance);
        var assault = new LordToil_AssaultColony();
        graph.AddToil(wait);
        graph.AddToil(advance);
        graph.AddToil(assault);
        var depart = new Transition(wait, advance);
        depart.AddTrigger(new Trigger_Memo("Volun.Q2.Depart"));
        depart.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(depart);
        var engage = new Transition(advance, assault);
        engage.AddTrigger(new Trigger_Memo("Volun.Q2.Engage"));
        graph.AddTransition(engage);
        return graph;
    }

    public override void LordJobTick()
    {
        if (Find.TickManager.TicksGame < attackTick) return;
        if (lord.CurLordToil is LordToil_DefendPoint)
        {
            lord.ReceiveMemo("Volun.Q2.Depart");
        }
        else if (lord.CurLordToil is LordToil_Q2Advance && lord.ticksInToil % 60 == 0)
        {
            // 入口被临时封死时取消途经点，让原版 AI 自行寻找目标或破障。
            if (lord.ticksInToil >= 2400 || !entrance.Walkable(Map)
                || lord.ownedPawns.Any(p => p.Spawned && (p.Position.InHorDistOf(entrance, 4f)
                    || !p.CanReach(entrance, PathEndMode.OnCell, Danger.Deadly))))
                lord.ReceiveMemo("Volun.Q2.Engage");
        }
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref staging, "staging");
        Scribe_Values.Look(ref entrance, "entrance");
        Scribe_Values.Look(ref attackTick, "attackTick");
    }
}

internal sealed class LordToil_Q2Advance : LordToil
{
    private readonly IntVec3 entrance;
    public LordToil_Q2Advance(IntVec3 entrance) => this.entrance = entrance;
    public override bool ForceHighStoryDanger => true;
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef duty = DefDatabase<DutyDef>.GetNamed("Volun_Q2Advance");
        foreach (Pawn pawn in lord.ownedPawns)
        {
            pawn.mindState.duty = new PawnDuty(duty, entrance);
            pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
        }
    }
}
