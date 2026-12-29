using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>只追踪本次生成的守军和固定炮塔。不落要塞展开后，原机兵仍保存在炮塔容器里。</summary>
public sealed partial class FortressDefense : IExposable
{
    private List<Pawn> guards = new(), alpha = new(), beta = new();
    private List<Building_Turret> turrets = new();
    private Pawn rook, first, second;
    private bool deployed, crossed;

    internal static int Radius(IntVec3 center, IntVec3 cell) =>
        Math.Max(Math.Abs(cell.x - center.x), Math.Abs(cell.z - center.z));

    internal bool Secured(Map map)
    {
        if (!deployed || map == null) return false;
        foreach (var p in guards)
        {
            if (p == null || p.Dead || p.Destroyed || p.Downed || p.IsPrisoner || p.Faction == Faction.OfPlayer)
                continue;
            // 停战、跃击离图、进入不落要塞容器均不算击破。
            if (p.MapHeld == map || MissionEnemy.IsActive(p)) return false;
        }
        foreach (var t in turrets)
            if (t?.Map == map && t.Faction != Faction.OfPlayer && t.IsEverThreat) return false;
        return true;
    }

    internal void Tick(Map map)
    {
        if (!deployed) return;
        int now = GenTicks.TicksGame;
        if (now % 120 == 0) TryDeployArtillery(map);
        // 越线之前每 tick 只看本图的玩家队伍；首次突入当刻同时给两组下令。
        if (crossed && now % 30 != 0) return;
        var party = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (!Intruder(first, map))
        {
            first = null;
            foreach (var p in party)
                if (Intruder(p, map)) { first = p; break; }
        }
        if (first == null)
        {
            if (crossed)
            {
                second = null;
                Guide(alpha, null, false);
                Guide(beta, null, false);
            }
            return;
        }
        if (!crossed)
        {
            crossed = true;
            Messages.Message("Volunteers.Q3.Intercept".Translate(), first, MessageTypeDefOf.ThreatSmall, false);
        }

        // 同一处破口挤入多名队员算一路。远处分兵才分派乙组，保持原目标直至离开或倒下。
        if (!Intruder(second, map) || first.Position.InHorDistOf(second.Position, 12f))
        {
            second = null;
            int best = 12 * 12;
            foreach (var p in party)
            {
                if (!Intruder(p, map)) continue;
                int d = (p.Position - first.Position).LengthHorizontalSquared;
                if (d <= best) continue;
                second = p;
                best = d;
            }
        }
        Guide(alpha, first, false);
        Guide(beta, second ?? first, second == null);
    }

    private static bool Intruder(Pawn p, Map map) =>
        p is { Spawned: true, Dead: false, Downed: false } && p.Map == map && p.Faction == Faction.OfPlayer
        && ((p.IsColonist && !p.IsQuestLodger()) || p.IsColonyMechPlayerControlled)
        && Radius(map.Center, p.Position) <= 44;

    private static void Guide(List<Pawn> squad, Pawn target, bool flank)
    {
        foreach (var p in squad)
            if (p is { Spawned: true, Downed: false } && p.GetLord()?.LordJob is LordJob_FortressGuard guard)
                guard.Intercept(p, target, flank);
    }

    private void TryDeployArtillery(Map map)
    {
        if (rook?.Map != map || rook.Downed || rook.Dead ||
            rook.GetLord()?.LordJob is not LordJob_FortressGuard guard || !guard.AtPost(rook.Position)) return;
        foreach (var target in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
        {
            if (target.Downed || !rook.HostileTo(target) || !target.Position.InHorDistOf(rook.Position, 67.9f)
                || target.Position.InHorDistOf(rook.Position, 4.9f) || !SafeShot(map, target.Position)) continue;
            var ability = rook.abilities?.GetAbility(DefDatabase<AbilityDef>.GetNamed("Milira_Fortress"), true);
            if (ability == null || !ability.CanCast || rook.CurJob?.ability == ability ||
                rook.TryGetComp<AncotLibrary.CompThingCarrier_Custom>()?.IngredientCount < 400) return;
            foreach (IntVec3 c in CellRect.CenteredOn(rook.Position, 1))
                if (c.Roofed(map) || !c.Walkable(map) || c.GetEdifice(map) != null) return;
            rook.jobs.StartJob(ability.GetJob(rook, LocalTargetInfo.Invalid), JobCondition.InterruptForced);
            return;
        }
    }

    // 3.2 格强制散布和 3.9 格爆炸半径之外再留余量，不用经过内院的人引火炸牢房。
    internal static bool SafeShot(Map map, IntVec3 target) =>
        target.IsValid && target.InBounds(map) && Radius(map.Center, target) > 28;

    public void ExposeData()
    {
        Scribe_Values.Look(ref deployed, "deployed");
        Scribe_Values.Look(ref crossed, "crossed");
        Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
        Scribe_Collections.Look(ref turrets, "turrets", LookMode.Reference);
        Scribe_Collections.Look(ref alpha, "alpha", LookMode.Reference);
        Scribe_Collections.Look(ref beta, "beta", LookMode.Reference);
        Scribe_References.Look(ref rook, "rook");
        Scribe_References.Look(ref first, "first");
        Scribe_References.Look(ref second, "second");
    }
}
