using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>只在任务地图落地时生成四名营救对象，敌人逐组读取本单已锁定的编制。</summary>
internal static class RescueBattle
{
    // 外勤不改世界外交。和平时期仍使用同一批米莉安型号，由敌对机械族承载。
    internal static Faction Attackers(Faction allies)
    {
        var player = Faction.OfPlayer;
        if (allies == null || allies.defeated || player == null || allies == player ||
            allies.RelationWith(player, allowNull: true)?.kind is not (FactionRelationKind.Ally or FactionRelationKind.Neutral))
            return null;

        bool Enemy(Faction faction) => faction != null && !faction.defeated && faction != player && faction != allies
            && faction.RelationWith(player, allowNull: true)?.kind == FactionRelationKind.Hostile
            && faction.RelationWith(allies, allowNull: true)?.kind == FactionRelationKind.Hostile;

        var milira = VolunteersStoryComponent.HostileMilira;
        if (Enemy(milira)) return milira;
        var mechanoids = Faction.OfMechanoids;
        return Enemy(mechanoids) ? mechanoids : null;
    }

    internal static bool TryGenerate(Map map, RescuePlan plan, List<Pawn> targets, List<Pawn> enemies)
    {
        if (map == null || plan?.Valid != true) return false;
        if (targets.Count != 0 || enemies.Count != 0)
            return targets.Count == 4 && enemies.Count == plan.Count;

        var allies = Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction);
        var attackers = Attackers(allies);
        if (attackers == null) return false;

        var field = new RescueBattlefield(map, plan.Scene);
        var prepared = new List<Pawn>();
        try
        {
            if (MapGenerator.mapBeingGenerated == map) field.Build();
            var cells = field.AssignSpots(plan);
            if (cells == null) return false;

            // 在任何人落地前备齐所有单位。失败不留下半支队伍，不给清场信号提供空阵地。
            for (int i = 0; i < 4; i++)
            {
                Pawn volunteer = MakeVolunteer(map, allies, i);
                if (volunteer == null) return false;
                prepared.Add(volunteer);
                DistinguishName(volunteer, prepared);
            }
            foreach (var kind in plan.Front.Concat(plan.Flank).Concat(plan.Rear))
            {
                var request = new PawnGenerationRequest(kind, attackers, PawnGenerationContext.NonPlayer, map.Tile,
                    forceGenerateNewPawn: true, mustBeCapableOfViolence: true, canGeneratePawnRelations: false);
                var pawn = PawnGenerator.GeneratePawn(request);
                if (pawn == null) return false;
                prepared.Add(pawn);
            }

            for (int i = 0; i < prepared.Count; i++)
            {
                Pawn pawn = prepared[i];
                GenSpawn.Spawn(pawn, cells[i], map);
                if (pawn.Map != map || pawn.Dead) return false;
                pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
            }
            var survivors = prepared.GetRange(0, 4);
            var front = prepared.GetRange(4, plan.Front.Count);
            var flank = prepared.GetRange(4 + front.Count, plan.Flank.Count);
            var rear = prepared.GetRange(4 + front.Count + flank.Count, plan.Rear.Count);
            LordMaker.MakeNewLord(allies, new LordJob_RescueEscape(), map, survivors);
            LordMaker.MakeNewLord(attackers, new LordJob_RescueAdvance(field.Road, false), map, front);
            LordMaker.MakeNewLord(attackers, new LordJob_RescueAdvance(field.Side, true), map, flank);
            LordMaker.MakeNewLord(attackers, new LordJob_DefendPoint(field.Blockade, defendRadius: 13f,
                wanderRadius: 4f, addFleeToil: false), map, rear);
            targets.AddRange(survivors);
            enemies.AddRange(prepared.GetRange(4, plan.Count));
            return true;
        }
        catch (Exception ex)
        {
            Log.ErrorOnce($"[MiliraVolunteers] Rescue deployment failed on map {map.uniqueID}: {ex}",
                Gen.HashCombineInt(map.uniqueID, 517931));
            return false;
        }
        finally
        {
            if (targets.Count == 0)
            {
                foreach (Pawn pawn in prepared)
                {
                    pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.Vanished);
                    if (pawn.Spawned) pawn.DeSpawn();
                    Discard(pawn);
                }
            }
        }
    }

    // 预生成时本批成员尚未落图，原版 NameUseChecker 查不到他们。
    // 使用原版同名判定（同昵称或同名同姓），只调整本次新生成的重复姓名。
    private static void DistinguishName(Pawn pawn, List<Pawn> group)
    {
        bool Used(Name name) => name == null || group.Any(p => p != pawn && name.ConfusinglySimilarTo(p.Name));
        if (!Used(pawn.Name)) return;
        Name old = pawn.Name;
        for (int i = 0; i < 16; i++)
        {
            Name candidate = PawnBioAndNameGenerator.GeneratePawnName(pawn);
            if (Used(candidate)) continue;
            pawn.Name = candidate;
            if (old is NameTriple previous && candidate is NameTriple next &&
                pawn.story?.birthLastName == previous.Last)
                pawn.story.birthLastName = next.Last;
            return;
        }
        // 即便其他模组的姓名生成器只提供一个固定名字，也能在地图上分辨四人。
        pawn.Name = new NameSingle($"{old?.ToStringShort ?? pawn.KindLabel} {pawn.thingIDNumber}");
    }

    private static void Discard(Pawn pawn)
    {
        if (!pawn.Dead && !pawn.Destroyed && !pawn.Discarded && !pawn.IsWorldPawn())
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
    }

    private static Pawn MakeVolunteer(Map map, Faction faction, int index)
    {
        var request = new PawnGenerationRequest(VolunDefOf.Volun_Soldier, faction,
            PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false,
            dontGiveWeapon: true, allowAddictions: false, forbidAnyTitle: true, forceBaselinerChance: 1f,
            validatorPreGear: p => p.health.capacities.GetLevel(PawnCapacityDefOf.Moving) >= 0.95f
                && p.health.hediffSet.BleedRateTotal == 0f && Legs(p).Count() == 2);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null) return null;
            if (index < 2 || Wound(pawn, index == 3)) return pawn;
            Discard(pawn);
        }
        return null;
    }

    private static IEnumerable<BodyPartRecord> Legs(Pawn pawn) => pawn.health.hediffSet.GetNotMissingParts()
        .Where(p => p.def == BodyPartDefOf.Leg && !pawn.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(p)
            && pawn.health.hediffSet.GetPartHealth(p) >= 20f);

    private static bool Wound(Pawn pawn, bool severe)
    {
        var health = pawn.health;
        var legs = Legs(pawn).ToList();
        if (legs.Count != 2) return false;
        var bruise = HediffDef.Named("Bruise");
        // 生还由救援与实际受伤决定，避免非玩家角色的随机倒地即死。
        health.overrideDeathOnDownedChance = 0f;
        if (!severe)
        {
            Injury(bruise, legs[0], 16f);
            return !pawn.Dead && !pawn.Downed && health.capacities.GetLevel(PawnCapacityDefOf.Moving) < 0.95f;
        }
        // 一道小腿割伤持续失血，其余是自然可愈的挫伤。不给致残或永久倒地标记。
        Injury(HediffDefOf.Cut, legs[0], 6f);
        foreach (var leg in legs)
            Injury(bruise, leg, health.hediffSet.GetPartHealth(leg) - 4f);
        return !pawn.Dead && pawn.Downed && health.hediffSet.BleedRateTotal > 0f;

        void Injury(HediffDef def, BodyPartRecord part, float amount)
        {
            if (amount <= 0f) return;
            var wound = HediffMaker.MakeHediff(def, pawn, part);
            wound.Severity = amount;
            if (!health.WouldDieAfterAddingHediff(wound)) health.AddHediff(wound);
        }
    }
}

/// <summary>沿用原版寻路撤离。倒地不解散队伍，恢复行走后原版会重新分配离场职责。</summary>
public sealed class LordJob_RescueEscape : LordJob_ExitMapBest
{
    public LordJob_RescueEscape() : base(LocomotionUrgency.Jog) { }
    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;
    public override bool ShouldRemovePawn(Pawn pawn, PawnLostCondition reason) => reason != PawnLostCondition.Incapped;

    public override void LordJobTick()
    {
        // 背负、装载期间保留职责，实际离图时解除。运输舱离场未必经过 Pawn.ExitMap。
        for (int i = lord.ownedPawns.Count - 1; i >= 0; i--)
        {
            var p = lord.ownedPawns[i];
            if (p.MapHeld != Map && (p.IsWorldPawn() || p.GetCaravan() != null || p.MapHeld != null
                || ThingOwnerUtility.GetAnyParent<TravellingTransporters>(p)?.Spawned == true))
                lord.Notify_PawnLost(p, PawnLostCondition.ExitedMap);
        }
    }
}

/// <summary>沿公路或侧路立即前进，途中可以接战。接近拦截点或通路受阻后总攻，不使用绑架、劫掠和逃跑状态。</summary>
public sealed class LordJob_RescueAdvance : LordJob
{
    private IntVec3 waypoint;
    private bool flank;

    public LordJob_RescueAdvance() { }
    internal LordJob_RescueAdvance(IntVec3 point, bool flank)
    {
        waypoint = point;
        this.flank = flank;
    }

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var advance = new LordToil_Q2Advance(waypoint);
        var engage = new LordToil_AssaultColony();
        graph.AddToil(advance);
        graph.AddToil(engage);
        var transition = new Transition(advance, engage);
        transition.AddTrigger(new Trigger_Memo("Volun.Rescue.Engage"));
        transition.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(transition);
        return graph;
    }

    public override bool ValidateAttackTarget(Pawn searcher, Thing target) =>
        !flank || lord.CurLordToil is not LordToil_Q2Advance || searcher.Position.InHorDistOf(target.Position, 15f);

    public override void LordJobTick()
    {
        if (lord.CurLordToil is not LordToil_Q2Advance || lord.ticksInToil % 60 != 0) return;
        if (lord.ticksInToil >= 2400 || !waypoint.Walkable(Map) || lord.ownedPawns.Any(p => p.Spawned &&
            (p.Position.InHorDistOf(waypoint, 4f) || !p.CanReach(waypoint, PathEndMode.OnCell, Danger.Deadly))))
            lord.ReceiveMemo("Volun.Rescue.Engage");
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref waypoint, "waypoint");
        Scribe_Values.Look(ref flank, "flank");
    }
}
