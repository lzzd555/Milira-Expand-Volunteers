using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

public sealed class QuestNode_Root_VolunRuins : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        VolunteersStoryComponent.HostileMilira != null && slate.Get<Site>("site") != null;

    protected override void RunInt()
    {
        var part = QuestGen.quest.AddPart<QuestPart_VolunQ2>();
        part.Site = QuestGen.slate.Get<Site>("site");
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
    }
}

internal static class Q2Ruins
{
    internal static bool TryStart()
    {
        if (VolunteersStoryComponent.HostileMilira == null) return false;
        // 即使调试时重置了故事标记，也不可给同一个剧情角色再建一座遗址。
        foreach (Quest active in Find.QuestManager.ActiveQuestsListForReading)
            if (active?.root == VolunDefOf.Volun_Q2_Ruins && active.State == QuestState.Ongoing)
                return true;
        var home = Find.AnyPlayerHomeMap;
        if (home == null || !TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 7, 27))
        {
            Messages.Message("Volunteers.Q2.NoSite".Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
        }

        // 先确认已自动接受，再把遗址加入世界。失败时下次开窗可重试。
        var site = SiteMaker.MakeSite(VolunDefOf.Volun_ChurchRuins, tile, null, threatPoints: 0f);
        var slate = new Slate();
        slate.Set("site", site);
        slate.Set<string>("resolvedQuestName", "Volunteers.Q2.LetterTitle".Translate());
        slate.Set<string>("resolvedQuestDescription", "Volunteers.Q2.Description".Translate());
        Quest quest = null;
        try
        {
            quest = QuestGen.Generate(VolunDefOf.Volun_Q2_Ruins, slate);
            var part = quest?.GetFirstPartOfType<QuestPart_VolunQ2>();
            if (part?.Site != site || !quest.initiallyAccepted)
                throw new InvalidOperationException("Missing Q2 part or auto-accept flag");
            Find.QuestManager.Add(quest);
            if (part.State != QuestPartState.Enabled)
                throw new InvalidOperationException("Q2 did not start");
            Find.WorldObjects.Add(site);
        }
        catch (Exception e)
        {
            if (quest != null && Find.QuestManager.Contains(quest)) Find.QuestManager.Remove(quest);
            if (site.Spawned) Find.WorldObjects.Remove(site);
            Log.Error($"[MiliraVolunteers] Could not start Hymn in the Ruins: {e}");
            return false;
        }
        Find.LetterStack.ReceiveLetter("Volunteers.Q2.LetterTitle".Translate(),
            "Volunteers.Q2.LetterText".Translate(), LetterDefOf.NeutralEvent, site, quest: quest);
        return true;
    }
}

// 原版销毁母图时会连带清除地下图和仍在舱内的角色。只保留未结算的这一个遗址。
// 任务完成后立即恢复原版规则，包括地面及子图尚有玩家角色时不能销图。
[HarmonyPatch(typeof(Site), nameof(Site.ShouldRemoveMapNow))]
internal static class Patch_KeepVolunteerRuins
{
    private static void Postfix(Site __instance, ref bool alsoRemoveWorldObject, ref bool __result)
    {
        if (!__result || __instance.parts.Count == 0 || __instance.MainSitePartDef != VolunDefOf.Volun_ChurchRuins) return;
        if (QuestPart_VolunQ2.For(__instance.Map) == null) return;
        alsoRemoveWorldObject = false;
        __result = false;
    }
}
