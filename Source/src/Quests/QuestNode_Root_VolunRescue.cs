using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 任务根节点（PLAN §2.1）：玩家家附近生成遇袭营地 Site + 挂胜利监听 QuestPart + 发求救信。
/// 由 QuestGen.Generate 驱动（Q1Rescue.Start）。
/// </summary>
public class QuestNode_Root_VolunRescue : QuestNode
{
    protected override bool TestRunInt(Slate slate)
    {
        return true;
    }

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;

        Faction milira = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Milira_Faction"));
        if (milira == null)
        {
            Log.Error("[MiliraVolunteers] Milira_Faction missing — Q1 site cannot be created");
            return;
        }

        // 玩家家附近 7~27 格找营地 tile（原版 QuestNode_GetSiteTile 同款距离）
        Map homeMap = Find.AnyPlayerHomeMap;
        PlanetTile tile = PlanetTile.Invalid;
        if (homeMap != null && TileFinder.TryFindNewSiteTile(out tile, homeMap.Tile, 7, 27))
        {
        }
        else if (!TileFinder.TryFindNewSiteTile(out tile))
        {
            Log.Error("[MiliraVolunteers] failed to find a tile for Q1 site");
            return;
        }

        Site site = SiteMaker.MakeSite(VolunDefOf.Volun_RaidSite, tile, milira);
        Find.WorldObjects.Add(site);
        // Site 的 AllEnemiesDefeated 信号按 questTags 路由（Site tick 检查对玩家威胁清零）：
        // target tag 形如 "Quest{id}.site"，监听端拼 ".AllEnemiesDefeated"
        string siteTag = QuestGen.GenerateNewTargetQuestTag("site");
        QuestUtility.AddQuestTag(site, siteTag);
        slate.Set("site", site);

        // 胜利监听 + 任务面板 lookTarget
        var part = new QuestPart_VolunQ1
        {
            site = site,
            inSignal = siteTag + ".AllEnemiesDefeated",
        };
        quest.AddPart(part);

        // 求救信（ChoiceLetter：标记遇袭地点 / 稍后处理——均只关信）
        ChoiceLetter letter = LetterMaker.MakeLetter(
            "Volunteers.Q1.LetterTitle".Translate(),
            "Volunteers.Q1.LetterText".Translate(),
            VolunDefOf.Volun_Q1Letter,
            site,
            milira);
        Find.LetterStack.ReceiveLetter(letter);

        var story = VolunteersStoryComponent.GetOrCreate();
        story?.SetFlag(StoryFlags.Q1Stage, 1);
        story?.SetFlag(StoryFlags.Q1Contacted, 0);
        story?.SetFlag(StoryFlags.Q1Cleared, 0);
        story?.SetFlag(StoryFlags.Q1SpeakerId, 0);
        story?.SetFlag(StoryFlags.Q1Outcome, 0);
        Log.Message($"[MiliraVolunteers] Q1 started: site at tile {tile}");
    }
}
