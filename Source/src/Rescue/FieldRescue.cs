using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

public sealed class QuestNode_Root_VolunFieldRescue : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerOffer>("volunOffer")?.rescue?.Valid == true && slate.Get<Site>("site") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var site = slate.Get<Site>("site");
        string tag = QuestGen.GenerateNewTargetQuestTag("rescue");
        QuestUtility.AddQuestTag(site, tag);
        var part = QuestGen.quest.AddPart<QuestPart_VolunFieldRescue>();
        part.Initialize(site, slate.Get<VolunteerOffer>("volunOffer"), slate.Get<Map>("map").uniqueID,
            tag + ".AllEnemiesDefeated");
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volun.Rescue.Time".Translate();
        part.expiryInfoPartTip = "Volun.Rescue.Due".Translate();
    }
}

public sealed class SitePartWorker_VolunFieldRescue : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart sitePart)
    {
        base.Notify_SiteMapAboutToBeRemoved(sitePart);
        if (sitePart.site.Map is Map map) QuestPart_VolunFieldRescue.For(map)?.BeforeRemoval(map);
    }
}

public sealed class GenStep_VolunFieldRescue : GenStep
{
    public override int SeedPart => 53571209;

    public override void Generate(Map map, GenStepParams parms) =>
        QuestPart_VolunFieldRescue.For(map)?.Deploy(map);
}

internal static class FieldRescue
{
    internal static string Scene(RescuePlan plan) => ("Volun.Rescue.Scene" + plan.Scene).Translate();

    internal static string Brief(RescuePlan plan)
    {
        if (plan?.Valid != true) return "Volun.Rescue.Unavailable".Translate();
        return "Volun.Rescue.Brief".Translate(Scene(plan).Named("SITE"),
            ("Volun.Rescue.Hazard" + plan.Scene).Translate().Named("HAZARD"),
            plan.Count.Named("COUNT"), plan.Power.Named("POWER"), plan.Reward(4).Named("PAY"));
    }

    internal static string Detail(RescuePlan plan)
    {
        return "Volun.Rescue.Groups".Translate(FieldExpedition.Roster(plan.Front).Named("FRONT"),
            FieldExpedition.Roster(plan.Flank).Named("FLANK"), FieldExpedition.Roster(plan.Rear).Named("REAR")) + "\n\n" +
            "Volun.Rescue.Rules".Translate(string.Join(" / ", Enumerable.Range(0, 5).Select(plan.Reward)).Named("PAY"));
    }

    internal static bool TryStart(Thing hq, VolunteerOffer offer, PlanetTile tile)
    {
        if (!QuestPart_VolunSupply.ValidHQ(hq) || offer.mission?.IsRescue != true || offer.rescue?.Valid != true
            || VolunteerSystemComponent.GetOrCreate()?.Q2Completed != true || !FieldExpedition.CanOffer
            || QuestPart_VolunFieldRescue.Active != null || !FieldExpedition.Eligible(hq.Map, tile)) return false;
        var plan = offer.rescue;
        return FieldExpedition.TryCreate<QuestPart_VolunFieldRescue>(hq, offer, tile,
            VolunDefOf.Volun_FieldRescueSite, VolunDefOf.Volun_FieldRescue,
            Scene(plan), Brief(plan) + "\n\n" + Detail(plan), "Volun.Rescue.Accepted", part => part.Site);
    }
}
