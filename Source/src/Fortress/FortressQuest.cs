using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

internal static class FortressQuest
{
    internal static bool TryStart()
    {
        Faction enemy = VolunteersStoryComponent.HostileMilira;
        if (enemy == null || QuestPart_VolunQ3.Active != null) return false;
        // 上次行动已失败但仍有人在战场。保留离场机会，避免同时出现两座监押要塞。
        foreach (var obj in Find.WorldObjects.AllWorldObjects)
            if (obj is Site old && old.parts.Count != 0 && old.MainSitePartDef == VolunDefOf.Volun_PrisonFortress)
            {
                Messages.Message("Volunteers.Q3.Leave".Translate(), old, MessageTypeDefOf.RejectInput, false);
                return false;
            }

        Map home = Find.AnyPlayerHomeMap;
        if (home == null || !TileFinder.TryFindNewSiteTile(out var tile, home.Tile, 7, 27,
                selectLandmarkChance: 0f, validator: t => FieldExpedition.Eligible(home, t)))
        {
            Messages.Message("Volunteers.Q3.NoSite".Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
        }
        Site site = null;
        Quest quest = null;
        try
        {
            site = SiteMaker.MakeSite(VolunDefOf.Volun_PrisonFortress, tile, null, threatPoints: 0f);
            var slate = new Slate();
            slate.Set("site", site);
            slate.Set("fortressEnemy", enemy);
            slate.Set<string>("resolvedQuestName", "Volunteers.Q3.LetterTitle".Translate());
            slate.Set<string>("resolvedQuestDescription", "Volunteers.Q3.Description".Translate());
            quest = QuestGen.Generate(VolunDefOf.Volun_Q3_Fortress, slate);
            var part = quest?.GetFirstPartOfType<QuestPart_VolunQ3>();
            if (part?.Site != site || !quest.initiallyAccepted)
                throw new InvalidOperationException("Missing Q3 site or auto-accept flag.");
            Find.QuestManager.Add(quest);
            if (part.State != QuestPartState.Enabled)
                throw new InvalidOperationException("Q3 was not activated.");
            Find.WorldObjects.Add(site);
        }
        catch (Exception ex)
        {
            if (quest != null && Find.QuestManager.Contains(quest)) Find.QuestManager.Remove(quest);
            if (site?.Spawned == true) Find.WorldObjects.Remove(site);
            Log.Error($"[MiliraVolunteers] Could not create Assault at Dawn: {ex}");
            Messages.Message("Volunteers.Q3.NoSite".Translate(), MessageTypeDefOf.RejectInput, false);
            return false;
        }
        Find.LetterStack.ReceiveLetter("Volunteers.Q3.LetterTitle".Translate(),
            "Volunteers.Q3.LetterText".Translate(), LetterDefOf.NeutralEvent, site, quest: quest);
        return true;
    }
}

public sealed class QuestNode_Root_VolunFortress : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Site>("site") != null && slate.Get<Faction>("fortressEnemy") != null;

    protected override void RunInt()
    {
        var part = QuestGen.quest.AddPart<QuestPart_VolunQ3>();
        part.Site = QuestGen.slate.Get<Site>("site");
        part.Enemy = QuestGen.slate.Get<Faction>("fortressEnemy");
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        FortressRescue.AddGuestPart(QuestGen.quest);
    }
}

public sealed class GenStep_VolunFortress : GenStep
{
    public override int SeedPart => 19460317;
    public override void Generate(Map map, GenStepParams parms) => QuestPart_VolunQ3.For(map)?.Deploy(map);
}

// 保留任务尚未结束的同一张战场。已结算地图仍由原版判断队伍及载具何时撤完。
[HarmonyPatch(typeof(Site), nameof(Site.ShouldRemoveMapNow))]
internal static class Patch_KeepVolunteerFortress
{
    private static void Postfix(Site __instance, ref bool alsoRemoveWorldObject, ref bool __result)
    {
        if (!__result || __instance.parts.Count == 0 || __instance.MainSitePartDef != VolunDefOf.Volun_PrisonFortress) return;
        if (QuestPart_VolunQ3.For(__instance.Map) == null) return;
        alsoRemoveWorldObject = false;
        __result = false;
    }
}
