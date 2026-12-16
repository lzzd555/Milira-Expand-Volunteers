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
        if (pawn.Destroyed || pawn.Dead)
        {
            return;
        }
        // 玩家派系且不在本地图上（已随远征队离开/已接回殖民地）：由玩家侧持有，无需世界层接管
        if (pawn.Faction == Faction.OfPlayer && pawn.MapHeld != map)
        {
            return;
        }
        // 战斗中临时入队但被留在这张将销毁的地图上（弃守）：降回义勇军派系，
        // 交还世界层持有；任务地点仍在，再次进入会重新围攻并重新临时入队
        if (pawn.Faction == Faction.OfPlayer && pawn.MapHeld == map && pawn.Spawned)
        {
            Faction volun = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Volun_Faction"));
            if (volun != null)
            {
                pawn.SetFaction(volun);
            }
        }
        if (pawn.MapHeld == map && pawn.Spawned)
        {
            pawn.DeSpawn();
        }
        // RegisterStoryNpc 幂等：写回字典并 PassToWorld(KeepForever) 双保险
        story.RegisterStoryNpc(tag, pawn);
    }
}
