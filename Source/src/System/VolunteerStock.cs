using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

internal static class VolunteerStock
{
    private static bool Eligible(Thing item, Map map)
    {
        return item.Spawned && item.Map == map && !item.IsForbidden(Faction.OfPlayer)
            && !item.IsBurning() && !item.Fogged() && !map.reservationManager.IsReserved(item)
            && item.GetRotStage() == RotStage.Fresh
            && StoreUtility.CurrentStoragePriorityOf(item, forced: true) != StoragePriority.Unstored;
    }

    public static int Count(Map map, ThingDef def)
    {
        int count = 0;
        foreach (Thing item in map.listerThings.ThingsOfDef(def))
            if (Eligible(item, map)) count += item.stackCount;
        return count;
    }

    // 确认时重新选堆。凑齐完整的一种交付方案后才修改地图库存。
    public static bool TryConsume(Map map, ThingDefCountClass option)
    {
        if (option.count <= 0) return false;
        var chosen = new List<ThingCount>();
        int remaining = option.count;
        foreach (Thing item in map.listerThings.ThingsOfDef(option.thingDef))
        {
            if (!Eligible(item, map)) continue;
            int take = System.Math.Min(remaining, item.stackCount);
            chosen.Add(new ThingCount(item, take));
            remaining -= take;
            if (remaining == 0) break;
        }
        if (remaining != 0) return false;
        foreach (var stack in chosen)
            stack.Thing.SplitOff(stack.Count).Destroy(DestroyMode.Vanish);
        return true;
    }
}
