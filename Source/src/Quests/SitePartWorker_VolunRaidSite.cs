using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 营地地图卸载安全网（PLAN §3.2 规范5）：地图移除前把未入队的二人
/// DeSpawn + 回世界持有（KeepForever），防止随临时地图一起 Discard。
/// </summary>
public class SitePartWorker_VolunRaidSite : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart sitePart)
    {
        Map map = sitePart?.site?.Map;
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (map == null || story == null)
        {
            return;
        }
        Reclaim(map, story, NpcIdentity.GunnerTag);
        Reclaim(map, story, NpcIdentity.ResearcherTag);
    }

    private static void Reclaim(Map map, VolunteersStoryComponent story, string tag)
    {
        if (!story.TryGetRegisteredNpc(tag, out Pawn pawn))
        {
            return;
        }
        // 已入玩家派系：由玩家派系持有（随队/随殖民地存档），无需世界层接管
        if (pawn.Faction == Faction.OfPlayer)
        {
            return;
        }
        if (pawn.Destroyed || pawn.Dead)
        {
            return;
        }
        if (pawn.MapHeld == map && pawn.Spawned)
        {
            pawn.DeSpawn();
        }
        // RegisterStoryNpc 幂等：写回字典并 PassToWorld(KeepForever) 双保险
        story.RegisterStoryNpc(tag, pawn);
    }
}
