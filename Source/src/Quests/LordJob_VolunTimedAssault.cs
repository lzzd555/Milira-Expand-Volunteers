using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>
/// Q1 遇袭营地敌军 AI（用户定制：先原地待机一段时间，再总攻）。
/// 两段式状态机（原版 Lord 系统）：
///   待机（LordToil_DefendPoint 于集结点）──时间到（Trigger_TicksPassed）──► 总攻（LordToil_AssaultThings 围攻二人）
///   总攻后目标受创过半 → 撤退（LordToil_ExitMapAndDefendSelf，原版 AssaultThings 同款行为）
/// 待机期被玩家先手：DefendPoint 的默认反应会还击，不破坏状态机。
/// </summary>
public class LordJob_VolunTimedAssault : LordJob
{
    private Faction assaulterFaction;
    private List<Thing> targets;
    private float damageFraction = 1f;
    private int waitTicks;
    private IntVec3 stagingPoint;

    public LordJob_VolunTimedAssault()
    {
    }

    public LordJob_VolunTimedAssault(Faction assaulterFaction, List<Thing> targets, IntVec3 stagingPoint, int waitTicks, float damageFraction = 1f)
    {
        this.assaulterFaction = assaulterFaction;
        this.targets = targets;
        this.stagingPoint = stagingPoint;
        this.waitTicks = waitTicks;
        this.damageFraction = damageFraction;
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();

        // 阶段1：集结待机（守集结点，小范围游走——"压着阵脚"的观感）
        var wait = new LordToil_DefendPoint(stagingPoint, 8f, 5f);
        graph.AddToil(wait);

        // 阶段2：总攻（围攻目标；结构照抄原版 LordJob_AssaultThings）
        var assault = new LordToil_AssaultThings(targets);
        graph.AddToil(assault);

        var exit = new LordToil_ExitMapAndDefendSelf { useAvoidGrid = true };
        graph.AddToil(exit);

        // 待机 --时间到--> 总攻
        var toAssault = new Transition(wait, assault);
        toAssault.AddTrigger(new Trigger_TicksPassed(waitTicks));
        graph.AddTransition(toAssault);

        // 总攻后目标受创过半 --> 撤离（原版行为）
        var toExit = new Transition(assault, exit);
        toExit.AddTrigger(new Trigger_ThingsDamageTaken(targets, damageFraction));
        graph.AddTransition(toExit);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref assaulterFaction, "assaulterFaction");
        Scribe_Collections.Look(ref targets, "targets", LookMode.Reference);
        Scribe_Values.Look(ref damageFraction, "damageFraction", 1f);
        Scribe_Values.Look(ref waitTicks, "waitTicks");
        Scribe_Values.Look(ref stagingPoint, "stagingPoint");
    }
}
