using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

internal static class DispatchWorld
{
    private const int MaxDistance = 5;

    private static bool CanDepart(Map map) => map?.IsPlayerHome == true && !map.IsPocketMap &&
        map.Tile.Valid && map.Tile.LayerDef.canFormCaravans && map.Tile.LayerDef.SurfaceTiles &&
        !Find.World.Impassable(map.Tile);

    private static bool Vacant(PlanetTile tile) => !Find.WorldObjects.AnyWorldObjectAt(tile)
        && !tile.Tile.WaterCovered && (!ModsConfig.OdysseyActive || Find.World.landmarks[tile] == null);

    internal static bool TryFind(Map home, out PlanetTile tile, out int distance)
    {
        tile = PlanetTile.Invalid;
        distance = 0;
        if (!CanDepart(home)) return false;

        // 在 5 步后结束广搜。先退出 FloodFill 再调用原版寻路，防止重入世界层的填充器。
        var nearby = new List<PlanetTile>();
        var adjacent = new List<PlanetTile>();
        home.Tile.Layer.Filler.FloodFill(home.Tile, t => !Find.World.Impassable(t), (t, steps) =>
        {
            if (steps > MaxDistance) return true;
            if (steps > 0) (steps == 1 ? adjacent : nearby).Add(t);
            return false;
        });
        nearby.Shuffle();
        adjacent.Shuffle();
        nearby.AddRange(adjacent);
        foreach (var candidate in nearby)
        {
            // 实际最省时的路径有时会绕行公路，不能直接采用遍历步数作距离。
            if (!Valid(home, candidate, out distance)) continue;
            tile = candidate;
            return true;
        }
        return false;
    }

    internal static bool Valid(Map home, PlanetTile tile, out int distance)
    {
        distance = 0;
        if (!CanDepart(home) || !tile.Valid || tile.Layer != home.Tile.Layer || tile == home.Tile
            || Find.World.Impassable(tile) || !Vacant(tile)) return false;
        using WorldPath path = tile.Layer.Pather.FindPath(home.Tile, tile, null);
        if (!path.Found || path.NodeCount < 2 || path.NodeCount > MaxDistance + 1) return false;
        distance = path.NodeCount - 1;
        return true;
    }

    internal static int EstimateTravel(Map home, PlanetTile tile)
    {
        if (!CanDepart(home) || !tile.Valid || tile.Layer != home.Tile.Layer || tile == home.Tile
            || Find.World.Impassable(tile)) return -1;
        int ticks = CaravanArrivalTimeEstimator.EstimatedTicksToArrive(home.Tile, tile, null);
        return ticks > 0 ? ticks : -1;
    }

    internal static VolunDispatchSite Create(PlanetTile tile, VolunteerMissionDef mission)
    {
        if (mission?.kind != VolunteerMissionKind.Dispatch || !tile.Valid
            || Find.World.Impassable(tile) || !Vacant(tile)) return null;
        var def = DefDatabase<WorldObjectDef>.GetNamed("Volun_DispatchSite");
        var site = (VolunDispatchSite)WorldObjectMaker.MakeWorldObject(def);
        site.Mission = mission;
        site.Tile = tile;
        try
        {
            Find.WorldObjects.Add(site);
            return site;
        }
        catch
        {
            Remove(site);
            throw;
        }
    }

    internal static void Remove(VolunDispatchSite site)
    {
        if (site == null || site.Destroyed || !site.Spawned) return;
        // 仅撤销仍以此地点为目标的到达动作，切勿清除正执行其他行程的队伍。
        foreach (var caravan in Find.WorldObjects.Caravans)
            if (caravan.pather.ArrivalAction is CaravanArrivalAction_VolunWork action && action.Site == site)
                caravan.pather.StopDead();
        site.Destroy();
    }

    internal static bool ReturnHome(Caravan caravan, int mapId)
    {
        if (caravan?.Spawned != true || !caravan.IsPlayerControlled || !caravan.Tile.Valid
            || Find.World.Impassable(caravan.Tile)) return false;
        foreach (var home in Find.Maps)
        {
            if (home.uniqueID != mapId || !CanDepart(home) || caravan.Tile.Layer != home.Tile.Layer) continue;
            if (!CaravanArrivalAction_Enter.CanEnter(caravan, home.Parent) || !caravan.CanReach(home.Tile))
                return false;
            return caravan.pather.StartPath(home.Tile, new CaravanArrivalAction_Enter(home.Parent), repathImmediately: true);
        }
        return false;
    }

    internal static void ChooseBase(VolunDispatchSite site)
    {
        var bases = new List<Map>();
        foreach (var map in Find.Maps)
            if (CanDepart(map) && map.mapPawns.AnyFreeColonistSpawned && map.Tile.Layer == site.Tile.Layer
                && Find.WorldReachability.CanReach(map.Tile, site.Tile))
                bases.Add(map);

        if (bases.Count == 0)
        {
            Messages.Message("Volun.Work.NoBase".Translate(), site, MessageTypeDefOf.RejectInput, false);
            return;
        }
        if (bases.Count == 1)
        {
            Send(bases[0]);
            return;
        }
        var options = new List<FloatMenuOption>();
        foreach (var home in bases)
            options.Add(new FloatMenuOption(home.Parent.LabelCap, () => Send(home)));
        Find.WindowStack.Add(new FloatMenu(options));

        void Send(Map origin)
        {
            if (!site.Spawned || !CanDepart(origin) || CaravanExitMapUtility.AvailableExitTilesAt(origin).Count == 0)
            {
                Messages.Message("Volun.Work.NoBase".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            // 原版组队窗口在 PostOpen 进入路线界面并添加起点。预填终点后仍由玩家确认路线和人员。
            var dialog = new Dialog_FormCaravan(origin);
            Find.WindowStack.Add(dialog);
            if (dialog.choosingRoute && Find.WorldRoutePlanner.Active)
                Find.WorldRoutePlanner.TryAddWaypoint(site.Tile);
        }
    }
}
