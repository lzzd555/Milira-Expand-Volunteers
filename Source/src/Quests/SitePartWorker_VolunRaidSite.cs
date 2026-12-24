using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>未完成的营地卸图时仅收回仍留在这里的三名守军，重访时按原身份和派系落图。</summary>
public class SitePartWorker_VolunRaidSite : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart sitePart)
    {
        Map map = sitePart?.site?.Map;
        var story = VolunteersStoryComponent.GetOrCreate();
        if (map == null || story == null || story.GetFlag(StoryFlags.Q1Stage) != 2) return;

        bool gunnerHere = Reclaim(NpcIdentity.GunnerTag);
        bool researcherHere = Reclaim(NpcIdentity.ResearcherTag);
        // 原版会先卸图，再由任务检查两人已撤出。此时不永久保留被玩家单独遗弃的机体。
        if (gunnerHere || researcherHere) Reclaim(Q1Guard.ScrapTag);

        bool Reclaim(string tag)
        {
            if (!story.TryGetRegisteredNpc(tag, out var pawn) || pawn.Dead || pawn.Map != map) return false;

            // 已入队也保留派系和监督关系。直接交给 MapDeiniter 会触发俘获或移除监督关系。
            pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ExitedMap);
            pawn.DeSpawn();
            if (!pawn.IsWorldPawn()) Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            story.SetFlag(Q1Guard.StoredKey(tag), pawn.thingIDNumber);
            return true;
        }
    }
}
