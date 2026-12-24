using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

internal static class Q1Camp
{
    // 图纸的低 z 端为北侧沙袋。人物与建筑共用原版旋转及偶数尺寸的锚点规则。
    private static readonly Rot4 Facing = Rot4.South;

    internal static IntVec3 LocalToWorld(IntVec3 anchor, IntVec3 local) =>
        PrefabUtility.GetRoot(VolunDefOf.Volun_RaidCamp, anchor, Facing)
        + PrefabUtility.GetAdjustedLocalPosition(local, Facing);

    internal static IntVec3 Place(Map map)
    {
        PrefabDef prefab = VolunDefOf.Volun_RaidCamp;
        IntVec3 anchor = map.Center;
        CellRect area = GenAdj.OccupiedRect(anchor, Facing, prefab.size);
        MapGenerator.UsedRects.Add(area);
        MapGenerator.rootsToUnfog.Add(anchor);

        // 只整备营地占地，先揭山顶再移岩，保留可用的原地表。
        foreach (var cell in area)
            if (cell.Roofed(map)) map.roofGrid.SetRoof(cell, null);
        foreach (var cell in area)
        {
            if (cell.GetEdifice(map) is { def.destroyable: true } obstacle) obstacle.Destroy();
            if (!cell.Walkable(map) || !cell.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy))
                map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
        }

        PrefabUtility.SpawnPrefab(prefab, map, anchor, Facing);
        EnsureAccess(map, anchor);
        return anchor;
    }

    // 仅当营地被山体或深水完全封闭时，打通到最近可达地图边缘的区域。
    private static void EnsureAccess(Map map, IntVec3 anchor)
    {
        var traversal = TraverseParms.For(TraverseMode.NoPassClosedDoors);
        if (map.reachability.CanReachMapEdge(anchor, traversal)) return;

        IntVec3 exit = IntVec3.Invalid;
        map.floodFiller.FloodFill(anchor,
            c => c.GetEdifice(map) switch
            {
                null or Mineable => true,
                Building_Door => false,
                _ => c.Walkable(map),
            },
            c =>
            {
                if (!c.Walkable(map) || !map.reachability.CanReachMapEdge(c, traversal)) return false;
                exit = c;
                return true;
            }, rememberParents: true);
        if (!exit.IsValid) return;

        var path = new List<IntVec3>();
        map.floodFiller.ReconstructLastFloodFillPath(exit, path);
        foreach (var cell in path)
        {
            if (cell.Walkable(map)) continue;
            if (cell.GetEdifice(map) is Mineable rock)
            {
                map.roofGrid.SetRoof(cell, null);
                rock.Destroy(DestroyMode.Vanish);
            }
            if (!cell.Walkable(map)) map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
        }
    }
}
