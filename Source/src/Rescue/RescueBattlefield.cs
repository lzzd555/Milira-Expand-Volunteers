using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>公路贯穿两端，营救对象位于路旁掩体内。侧路与撤退近路分开，不预设玩家入口。</summary>
internal sealed class RescueBattlefield
{
    private readonly Map map;
    private readonly int scene;
    private readonly int range;
    private readonly Rot4 facing;
    private readonly ThingDef stone = ThingDef.Named("BlocksSandstone");

    public RescueBattlefield(Map map, int scene)
    {
        this.map = map;
        this.scene = scene;
        facing = new Rot4(map.uniqueID & 3);
        range = Math.Min(80, Math.Min(map.Size.x, map.Size.z) / 2 - 19);
    }

    private IntVec3 At(int x, int z) => map.Center + new IntVec3(x, 0, z).RotatedBy(facing);
    internal IntVec3 Road => At(9, -10);
    internal IntVec3 Side => At(-12, 12);
    internal IntVec3 Blockade => At(-Math.Min(36, range - 5), -12);

    internal void Build()
    {
        if (range < 30) return;
        var yard = CellRect.CenteredOn(map.Center, 16);
        MapGenerator.UsedRects.Add(yard);
        MapGenerator.rootsToUnfog.Add(map.Center);
        // 只清理现场、道路与三支队伍需要的地格，外围仍使用当地地形。
        foreach (var cell in yard) Clear(cell);
        for (int x = -range; x <= range; x++)
        for (int z = -12; z <= -8; z++)
        {
            var c = At(x, z);
            Clear(c);
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
        }
        for (int z = 12; z <= range; z++)
        for (int x = -13; x <= -11; x++) Clear(At(x, z));

        foreach (var center in Staging())
            foreach (var c in CellRect.CenteredOn(center, 4)) Clear(c);

        // 西侧实墙切断后队到倒地者的直射线。留出两端缺口和少掩体的北侧近路。
        for (int z = -5; z <= 4; z++)
        {
            Place(-5, z, ThingDefOf.Wall, stone);
            if (z <= 2) Place(5, z, ThingDefOf.Wall, stone);
        }
        foreach (var x in new[] { -14, -13, -12, 9, 10, 11, 12 })
            Place(x, -7, ThingDefOf.Sandbags, ThingDefOf.Cloth);
        for (int x = -4; x <= 4; x++)
            if (x != 0 && x != 1) Place(x, -5, ThingDefOf.Wall, stone);

        switch (scene)
        {
            case 0:
                Floor(TerrainDefOf.TileSandstone);
                Place(-3, -3, ThingDefOf.Bed, ThingDefOf.WoodLog);
                Place(3, -3, ThingDefOf.Bed, ThingDefOf.WoodLog);
                Place(-3, 3, ThingDefOf.Stool, ThingDefOf.WoodLog);
                Place(0, -3, ThingDef.Named("MedicineHerbal")).stackCount = 3;
                break;
            case 1:
                Floor(TerrainDefOf.WoodPlankFloor);
                for (int x = -4; x <= 4; x++)
                {
                    if (x is 0 or 1) continue;
                    Place(x, 4, ThingDefOf.Wall, ThingDefOf.WoodLog);
                    Place(x, -3, ThingDef.Named("Hay")).stackCount = 15;
                }
                // 粮堆起火，北侧木墙可拆，两侧仍有绕行路线。
                FireUtility.TryStartFireIn(At(3, -3), map, 0.45f, null);
                FireUtility.TryStartFireIn(At(-3, -3), map, 0.45f, null);
                break;
            case 2:
                Place(-9, -10, ThingDef.Named("AncientRustedTruck"));
                Place(11, -10, ThingDef.Named("AncientRustedJeep"));
                Place(0, -9, ThingDef.Named("AncientRustedCar"));
                // 第二组在翻倒的车队东侧。救援者可绕过车阵或分队接人。
                for (int z = -4; z < 3; z++)
                    Place(14, z, ThingDefOf.Wall, stone);
                foreach (int x in new[] { 9, 10, 11 }) Place(x, -4, ThingDefOf.Sandbags, ThingDefOf.Cloth);
                break;
            case 3:
                // 坍塌的正门可掘开，或从北边绕过。无悬空山顶。
                var rock = ThingDef.Named("Granite");
                for (int x = -1; x <= 2; x++) Place(x, -6, rock);
                for (int z = -4; z <= 3; z++)
                {
                    Place(-6, z, rock);
                    Place(6, z, rock);
                }
                foreach (var x in new[] { -3, 2, 3 }) Place(x, -3, ThingDef.Named("ChunkGranite"));
                break;
        }

        // 山地或深水完全封住出路时，保留一条从后门直达地图边缘的救援通道。
        if (!map.reachability.CanReachMapEdge(map.Center, TraverseParms.For(TraverseMode.NoPassClosedDoors)))
            for (int z = 17; At(0, z).InBounds(map); z++) Clear(At(0, z));
    }

    private void Clear(IntVec3 c)
    {
        if (c.Roofed(map)) map.roofGrid.SetRoof(c, null);
        var things = c.GetThingList(map);
        for (int i = things.Count - 1; i >= 0; i--)
        {
            var t = things[i];
            if (t.def.destroyable && (t is Building or Plant || t.def.category == ThingCategory.Item))
                t.Destroy(DestroyMode.Vanish);
        }
        if (!c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy)) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
    }

    private void Floor(TerrainDef floor)
    {
        for (int x = -4; x <= 4; x++)
        for (int z = -4; z <= 3; z++) map.terrainGrid.SetTerrain(At(x, z), floor);
    }

    private Thing Place(int x, int z, ThingDef def, ThingDef stuff = null) =>
        GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), At(x, z), map, facing);

    private IntVec3[] Staging() => new[] { At(range - 4, -10), At(-12, range - 4), At(-range + 4, -10) };

    internal List<IntVec3> AssignSpots(RescuePlan plan)
    {
        if (range < 30) return null;
        int east = scene == 2 ? 10 : 2;
        var cells = new List<IntVec3>(plan.Count + 4) { At(-2, 2), At(east, 2), At(east, -1), At(-1, 0) };
        var traversal = TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Deadly);
        if (!map.reachability.CanReachMapEdge(map.Center, traversal) || cells.Any(c => !Usable(c))) return null;
        var groups = new[] { plan.Front, plan.Flank, plan.Rear };
        var staging = Staging();
        for (int i = 0; i < groups.Length; i++)
        {
            int needed = groups[i].Count;
            foreach (var c in GenRadial.RadialCellsAround(staging[i], 10f, true))
            {
                if (!c.InBounds(map) || c.DistanceToEdge(map) < 14 || !Usable(c) || cells.Contains(c)) continue;
                if (i == 2 && GenSight.LineOfSight(c, cells[3], map)) continue;
                if (map.mapPawns.FreeColonistsSpawned.Any(p => p.Position.InHorDistOf(c, 20f))) continue;
                cells.Add(c);
                if (--needed == 0) break;
            }
            if (needed != 0) return null;
        }
        return cells;

        bool Usable(IntVec3 c) => c.Standable(map) && c.GetFirstPawn(map) == null && !c.ContainsStaticFire(map)
            && map.reachability.CanReach(c, map.Center, PathEndMode.OnCell, traversal);
    }
}
