using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>生成时预留十字路基，得知伏击队真实入口后选定横穿地图的押运方向。</summary>
public sealed class ManifestRoute : IExposable
{
    public IntVec3 Start = IntVec3.Invalid;
    public IntVec3 Checkpoint = IntVec3.Invalid;
    public IntVec3 Bend = IntVec3.Invalid;
    public IntVec3 Exit = IntVec3.Invalid;
    public Rot4 Direction = Rot4.Invalid;

    private const int TurnLength = 24;
    private const int TurnWidth = 14;

    public void ExposeData()
    {
        Scribe_Values.Look(ref Start, "start", IntVec3.Invalid);
        Scribe_Values.Look(ref Checkpoint, "checkpoint", IntVec3.Invalid);
        Scribe_Values.Look(ref Bend, "bend", IntVec3.Invalid);
        Scribe_Values.Look(ref Exit, "exit", IntVec3.Invalid);
        Scribe_Values.Look(ref Direction, "direction", Rot4.Invalid);
    }

    private static int Edge(Map map, Rot4 dir) => dir.AsInt switch
    {
        Rot4.NorthInt => map.Size.z - 1 - map.Center.z,
        Rot4.SouthInt => map.Center.z,
        Rot4.EastInt => map.Size.x - 1 - map.Center.x,
        _ => map.Center.x
    };

    // 只在 GenStep 铺设路基。主路从另一边出发，穿过中心哨卡，在末段绕向出口。
    internal void Build(Map map)
    {
        if (MapGenerator.mapBeingGenerated != map) return;
        var yard = CellRect.CenteredOn(map.Center, 14);
        MapGenerator.UsedRects.Add(yard);
        MapGenerator.rootsToUnfog.Add(map.Center);
        foreach (var c in yard) Grade(map, c);
        foreach (var dir in Rot4.AllRotations)
        {
            int edge = Edge(map, dir);
            for (int i = 15; i <= edge; i++)
            {
                var center = map.Center + dir.FacingCell * i;
                int shift = TurnOffset(i, edge);
                for (int j = -4; j <= 4; j++)
                {
                    Grade(map, center + dir.RighthandCell * j);
                    if (shift > 0 && shift + j > 4)
                        Grade(map, center + dir.RighthandCell * (shift + j));
                }
            }
        }
        // 四个残破的岗亭留出两条贯通的侧路，避免只有正面一道缺口可用。
        var sandstone = ThingDef.Named("BlocksSandstone");
        foreach (var dir in Rot4.AllRotations)
        {
            var corner = map.Center + dir.FacingCell * 6 + dir.RighthandCell * 6;
            for (int i = 0; i < 5; i++)
            {
                Place(map, corner + dir.FacingCell * i, ThingDefOf.Wall, sandstone);
                if (i is 1 or 2 or 4)
                    Place(map, corner + dir.RighthandCell * i, ThingDefOf.Wall, sandstone);
            }
        }
    }

    private static int TurnOffset(int along, int edge) =>
        Math.Max(0, along - (edge - TurnLength)) * TurnWidth / TurnLength;

    private static void Grade(Map map, IntVec3 c)
    {
        if (c.Roofed(map)) map.roofGrid.SetRoof(c, null);
        var things = c.GetThingList(map);
        for (int i = things.Count - 1; i >= 0; i--)
        {
            var t = things[i];
            if (t.def.destroyable && t.Faction == null && t is Building or Plant)
                t.Destroy(DestroyMode.Vanish);
        }
        if (!c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy))
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Gravel);
    }

    private static void Place(Map map, IntVec3 c, ThingDef def, ThingDef stuff)
    {
        if (c.GetThingList(map).Count == 0 && c.Standable(map) &&
            c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy))
            GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), c, map);
    }

    internal bool Prepare(Map map, IntVec3 entry)
    {
        if (Direction.IsValid) return true;
        if (!entry.InBounds(map) || !map.CanEverExit || Math.Min(map.Size.x, map.Size.z) < 80) return false;
        IntVec3 offset = entry - map.Center;
        // 从南、北侧入图则走东西向道路，反之亦然。优先远离实际入口的一端出兵。
        Rot4 horizontal = offset.x >= 0 ? Rot4.East : Rot4.West;
        Rot4 vertical = offset.z >= 0 ? Rot4.North : Rot4.South;
        bool northSouth = Math.Abs(offset.z) * map.Size.x >= Math.Abs(offset.x) * map.Size.z;
        Rot4 first = northSouth ? horizontal : vertical;
        Rot4 fallback = northSouth ? vertical : horizontal;
        foreach (var dir in new[] { first, first.Opposite, fallback, fallback.Opposite })
        foreach (int lane in new[] { 0, 1, -1, 2, -2 })
        {
            // 后续地图生成步骤可能在预留路基留下残骸，哨卡与弯道可在路宽内平移。
            int edge = Edge(map, dir);
            IntVec3 crossing = map.Center + dir.RighthandCell * lane;
            IntVec3 start = crossing - dir.FacingCell * (Edge(map, dir.Opposite) - 9);
            IntVec3 bend = crossing + dir.FacingCell * (edge - TurnLength);
            IntVec3 end = crossing + dir.FacingCell * edge + dir.RighthandCell * TurnWidth;
            if (entry.InHorDistOf(start, 28f) || entry.InHorDistOf(end, 24f)) continue;
            if (!Passable(start, crossing) || !Passable(crossing, bend)) continue;
            foreach (int delta in new[] { 0, 1, -1, 2, -2, 3, -3 })
            {
                var exit = end + dir.RighthandCell * delta;
                if (!Passable(bend, exit)) continue;
                Direction = dir;
                Start = start;
                Checkpoint = crossing;
                Bend = bend;
                Exit = exit;
                MarkRoad(map);
                return true;
            }
        }
        return false;

        bool Passable(IntVec3 a, IntVec3 b) => a.Standable(map) && b.Standable(map) &&
            map.reachability.CanReach(a, b, PathEndMode.OnCell, TraverseMode.NoPassClosedDoors, Danger.Deadly);
    }

    // 玩家已到场时仅在空格铺路、摆放残障，不清理任何物品或移动人员。
    private void MarkRoad(Map map)
    {
        IntVec3 along = Direction.FacingCell, side = Direction.RighthandCell;
        int edge = Edge(map, Direction);
        for (int i = -Edge(map, Direction.Opposite); i <= edge; i++)
        {
            var axis = Checkpoint + along * i + side * TurnOffset(i, edge);
            for (int j = -2; j <= 2; j++)
            {
                var c = axis + side * j;
                if (c.GetThingList(map).Count == 0 && c.Standable(map))
                    map.terrainGrid.SetTerrain(c, Math.Abs(i) <= 5 ? TerrainDefOf.PavedTile : TerrainDefOf.Concrete);
            }
        }
        var barricade = ThingDef.Named("Barricade");
        foreach (int sign in new[] { -1, 1 })
        {
            for (int j = 2; j <= 5; j++)
            {
                Place(map, Checkpoint + (along * 9 + side * j) * sign, barricade, ThingDefOf.WoodLog);
                Place(map, Checkpoint + (along * j - side * 4) * sign, ThingDefOf.Sandbags, ThingDefOf.Cloth);
            }
            for (int i = -2; i <= 1; i++)
                Place(map, Bend + along * i + side * (5 * sign), ThingDefOf.Sandbags, ThingDefOf.Cloth);
        }
    }

    private List<IntVec3> EntryCells(Map map, ManifestPlan plan)
    {
        var players = map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer);
        var heading = Direction.FacingCell;
        var side = Direction.RighthandCell;
        var cells = new List<IntVec3>(plan.Count);
        // 同一批人沿同侧边缘横移，不能在玩家封路后穿过堵点或改从出口生成。
        int reach = (Direction.IsHorizontal ? map.Size.z : map.Size.x) / 2 - 8;
        for (int i = 0; i <= reach; i += 5)
        foreach (int shift in i == 0 ? new[] { 0 } : new[] { i, -i })
        {
            var origin = Start + side * shift;
            if (!Usable(origin)) continue;
            if (!map.reachability.CanReach(origin, Checkpoint, PathEndMode.Touch,
                    TraverseMode.PassAllDestroyableThings, Danger.Deadly)) continue;
            cells.Clear();
            if (Fill(origin + heading * 5, plan.Front.Count) &&
                Fill(origin, plan.Middle.Count) &&
                Fill(origin - heading * 5, plan.Rear.Count)) return cells;

            bool Fill(IntVec3 center, int count)
            {
                foreach (var c in GenRadial.RadialCellsAround(center, 4f, true))
                {
                    var offset = c - center;
                    if (Math.Abs(offset.x * heading.x + offset.z * heading.z) > 2 ||
                        !Usable(c) || !map.reachability.CanReach(c, origin, PathEndMode.OnCell,
                            TraverseMode.NoPassClosedDoors, Danger.Deadly)) continue;
                    cells.Add(c);
                    if (--count == 0) return true;
                }
                return false;
            }
        }
        return null;

        bool Usable(IntVec3 c) => c.InBounds(map, 2) && c.Standable(map) && c.GetFirstPawn(map) == null
            && !c.ContainsStaticFire(map) && !players.Any(p => p.Position.InHorDistOf(c, 21f));
    }

    internal bool TrySpawn(Map map, ManifestPlan plan, out Pawn courier, out Pawn captain,
        out Thing manifest, out Thing orders)
    {
        courier = captain = null;
        manifest = orders = null;
        if (!Direction.IsValid || plan?.Valid != true) return false;
        var faction = RescueBattle.Attackers(Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction));
        if (faction == null) return false;
        var cells = EntryCells(map, plan);
        if (cells == null) return false;
        var batch = new List<Pawn>(plan.Count);
        bool success = false;
        try
        {
            foreach (var kind in plan.Front.Concat(plan.Middle).Concat(plan.Rear))
            {
                var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction,
                    PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                    canGeneratePawnRelations: false, mustBeCapableOfViolence: true));
                if (pawn == null) return false;
                batch.Add(pawn);
            }
            var front = batch.GetRange(0, plan.Front.Count);
            var middle = batch.GetRange(front.Count, plan.Middle.Count);
            var rear = batch.GetRange(front.Count + middle.Count, plan.Rear.Count);
            courier = middle.Single(p => p.kindDef.defName == "Milian_Mechanoid_PawnII");
            captain = rear.Single(p => p.kindDef.defName == "Milian_Mechanoid_PawnIV");
            manifest = Give(courier, VolunDefOf.Volun_TransitManifest);
            orders = Give(captain, VolunDefOf.Volun_TransitOrders);
            for (int i = 0; i < batch.Count; i++)
            {
                Pawn pawn = batch[i];
                GenSpawn.Spawn(pawn, cells[i], map, Direction);
                if (pawn.Map != map || pawn.Dead || pawn.Downed) return false;
            }
            ManifestAI.Start(map, front, middle, rear, courier, captain, manifest, orders, Checkpoint, Bend, Exit);
            success = true;
            return true;
        }
        catch (Exception ex)
        {
            Log.ErrorOnce($"[MiliraVolunteers] Convoy deployment failed on map {map.uniqueID}: {ex}",
                Gen.HashCombineInt(map.uniqueID, 76623));
            return false;
        }
        finally
        {
            if (!success)
            {
                courier = captain = null;
                manifest = orders = null;
                foreach (var pawn in batch)
                {
                    pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.Vanished);
                    if (pawn.Spawned) pawn.DeSpawn();
                    if (!pawn.Dead && !pawn.Destroyed && !pawn.Discarded && !pawn.IsWorldPawn())
                        Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
                }
            }
        }

        static Thing Give(Pawn pawn, ThingDef def)
        {
            Thing item = ThingMaker.MakeThing(def);
            pawn.inventory.TryAddItemNotForSale(item);
            if (!pawn.inventory.innerContainer.Contains(item))
                throw new InvalidOperationException("Could not load convoy documents.");
            return item;
        }
    }
}
