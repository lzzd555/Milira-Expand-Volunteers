using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

public sealed class GenStep_VolunTransmission : GenStep
{
    public override int SeedPart => 19867004;

    public override void Generate(Map map, GenStepParams parms)
    {
        var part = QuestPart_VolunTransmission.For(map);
        if (part == null || part.Relay != null) return;
        var center = map.Center;
        var stone = ThingDef.Named("BlocksSandstone");
        var compound = CellRect.CenteredOn(center, 14);
        MapGenerator.UsedRects.Add(compound);
        MapGenerator.rootsToUnfog.Add(center);
        foreach (var c in compound) Grade(c);

        // 山地地图也预留四面进场通道与可展开的空地，不在玩家布防后强拆障碍。
        foreach (Rot4 side in Rot4.AllRotations)
        {
            IntVec3 along = side.FacingCell;
            IntVec3 across = side.RighthandCell;
            for (int i = 15; (center + along * i).InBounds(map); ++i)
            {
                var p = center + along * i;
                int width = p.DistanceToEdge(map) <= 10 ? 6 : 2;
                for (int j = -width; j <= width; j++) Grade(p + across * j);
            }
            for (int i = -5; i <= -2; i++)
                Spawn(center + along * 8 + across * i, ThingDefOf.Sandbags, ThingDefOf.Cloth);
            for (int i = 3; i <= 5; i++)
                Spawn(center + along * 10 + across * i, ThingDefOf.Wall, stone);
        }

        foreach (var p in CellRect.CenteredOn(center, 2)) map.terrainGrid.SetTerrain(p, TerrainDefOf.PavedTile);
        foreach (var p in new CellRect(center.x + 7, center.z + 7, 6, 6))
        {
            map.terrainGrid.SetTerrain(p, TerrainDefOf.Concrete);
            int x = p.x - center.x, z = p.z - center.z;
            if ((x == 12 && z != 9) || (z == 12 && x != 8) || (x == 7 && z <= 9))
                Spawn(p, ThingDefOf.Wall, stone);
        }
        Spawn(center + new IntVec3(9, 0, 9), ThingDef.Named("AncientGenerator"), null);
        var relay = (Building)ThingMaker.MakeThing(ThingDef.Named("Volun_TransmissionRelay"));
        relay.SetFactionDirect(Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction));
        GenSpawn.Spawn(relay, center, map, Rot4.South);
        part.Install(relay);

        void Grade(IntVec3 c)
        {
            if (c.Roofed(map)) map.roofGrid.SetRoof(c, null);
            var things = c.GetThingList(map);
            for (int j = things.Count - 1; j >= 0; j--)
            {
                var thing = things[j];
                if (thing.Faction == null && thing.def.destroyable && thing is Building or Plant)
                    thing.Destroy(DestroyMode.Vanish);
            }
            if (!c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy)) map.terrainGrid.SetTerrain(c, TerrainDefOf.Gravel);
        }

        void Spawn(IntVec3 cell, ThingDef def, ThingDef stuff) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), cell, map);
    }

}

internal static class RelayBattle
{
    internal static Rot4 Direction(IntVec3 cell, Map map)
    {
        if (cell.z == 0) return Rot4.South;
        if (cell.z == map.Size.z - 1) return Rot4.North;
        return cell.x == 0 ? Rot4.West : Rot4.East;
    }

    internal static void Forecast(Building relay, TransmissionWave wave, List<IntVec3> entries)
    {
        var map = relay.Map;
        var sides = Rot4.AllRotations.ToList();
        sides.Shuffle();
        for (int i = 0; i < wave.GroupCount; i++)
        {
            var group = wave.Group(i);
            var origin = IntVec3.Invalid;
            for (int pass = 0; pass < 2 && !origin.IsValid; pass++)
            {
                foreach (var side in sides)
                {
                    if (entries.Any(e => Direction(e, map) == side) != (pass == 1)) continue;
                    if (CellFinder.TryFindRandomEdgeCellWith(c => Candidate(c, group), map, side, 0f, out var cell))
                    {
                        origin = cell;
                        break;
                    }
                }
            }
            if (!origin.IsValid)
            {
                entries.Clear();
                return;
            }
            entries.Add(origin);
        }

        bool Candidate(IntVec3 cell, List<PawnKindDef> group)
        {
            if (!cell.InBounds(map) || !cell.Standable(map) || cell.InHorDistOf(relay.Position, 50)) return false;
            if (Math.Min(cell.x, map.Size.x - 1 - cell.x) < 10 &&
                Math.Min(cell.z, map.Size.z - 1 - cell.z) < 10) return false;
            if (entries.Any(p => p.InHorDistOf(cell, 28f))) return false;
            return Positions(relay, cell, group) != null;
        }
    }

    internal static bool StillValid(Building relay, TransmissionWave wave, List<IntVec3> entries)
    {
        if (entries.Count != wave.GroupCount) return false;
        for (int i = 0; i < entries.Count; i++)
            if (Positions(relay, entries[i], wave.Group(i)) == null) return false;
        return true;
    }

    private static List<IntVec3> Positions(Building relay, IntVec3 edge, List<PawnKindDef> group)
    {
        var map = relay.Map;
        var players = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
        var direction = Direction(edge, map);
        var center = edge - direction.FacingCell * 5;
        var spots = new List<IntVec3>(group.Count);
        var path = TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Deadly);
        bool Clear(IntVec3 c) => c.InBounds(map, 2) && !c.InHorDistOf(relay.Position, 60f) && c.Standable(map) && c.GetFirstPawn(map) == null
            && !c.ContainsStaticFire(map) && !players.Any(p => p.Position.InHorDistOf(c, 20f));
        if (!edge.Standable(map) || !map.reachability.CanReach(edge, relay, PathEndMode.Touch, path)) return null;
        int fortress = group.FindIndex(k => k.defName == "Milian_Mechanoid_RookIV");
        IntVec3 spread = IntVec3.Invalid;
        if (fortress >= 0)
        {
            foreach (var c in GenRadial.RadialCellsAround(center, 7f, true))
            {
                if (!Clear(c) || c.InHorDistOf(relay.Position, 70f) || !CellRect.CenteredOn(c, 1).All(p =>
                    Clear(p) && !p.Roofed(map) && p.GetEdifice(map) == null) ||
                    !map.reachability.CanReach(c, edge, PathEndMode.OnCell, path)) continue;
                spread = c;
                break;
            }
            if (!spread.IsValid) return null;
        }
        foreach (var c in GenRadial.RadialCellsAround(center, 7f, true))
        {
            if (spots.Count == group.Count - (fortress >= 0 ? 1 : 0)) break;
            if (!Clear(c) || (spread.IsValid && spread.AdjacentTo8WayOrInside(c)) ||
                !map.reachability.CanReach(c, edge, PathEndMode.OnCell, path)) continue;
            spots.Add(c);
        }
        if (fortress >= 0 && spots.Count >= fortress) spots.Insert(fortress, spread);
        return spots.Count == group.Count ? spots : null;
    }

    internal static bool Deploy(Building relay, TransmissionWave wave, List<IntVec3> entries,
        int first, int end, List<Pawn> attackers, int questId)
    {
        Map map = relay.Map;
        var faction = RescueBattle.Attackers(relay.Faction);
        if (faction == null || end > entries.Count) return false;
        var cells = new List<IntVec3>();
        var roster = new List<PawnKindDef>();
        for (int i = first; i < end; ++i)
        {
            var group = wave.Group(i);
            var spots = Positions(relay, entries[i], group);
            if (spots == null)
            {
                // 迟到批次只能在原方向另找安全入口，不在玩家头顶强行生成。
                var dir = Direction(entries[i], map);
                bool Valid(IntVec3 c)
                {
                    if (Direction(c, map) != dir || entries.Any(p => p != entries[i] && c.InHorDistOf(p, 28f))) return false;
                    spots = Positions(relay, c, group);
                    return spots != null;
                }
                if (!CellFinder.TryFindRandomEdgeCellWith(Valid, map, dir, 0f, out var fallback)) return false;
                entries[i] = fallback;
            }
            cells.AddRange(spots);
            roster.AddRange(group);
        }

        var batch = new List<Pawn>();
        bool success = false;
        try
        {
            foreach (var kind in roster)
            {
                var p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer,
                    map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true));
                if (p == null) return false;
                batch.Add(p);
            }
            for (int i = 0; i < batch.Count; i++)
            {
                var pawn = batch[i];
                GenSpawn.Spawn(pawn, cells[i], map);
                if (!pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Map != map) return false;
                pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
            }
            LordMaker.MakeNewLord(faction, new LordJob_TransmissionAttack(relay, questId), map, batch);
            attackers.AddRange(batch);
            success = true;
            return true;
        }
        catch (Exception ex)
        {
            Log.ErrorOnce($"[MiliraVolunteers] Relay wave {wave.Number} could not deploy: {ex}", questId ^ 782301);
            return false;
        }
        finally
        {
            if (!success)
                foreach (var p in batch)
                {
                    p.GetLord()?.Notify_PawnLost(p, PawnLostCondition.Vanished);
                    if (p.Spawned) p.DeSpawn();
                    if (!p.Dead && !p.Destroyed && !p.Discarded && !p.IsWorldPawn())
                        Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Discard);
                }
        }
    }
}
