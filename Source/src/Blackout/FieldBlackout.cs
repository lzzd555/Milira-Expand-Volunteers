using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

internal static class FieldBlackout
{
    internal static string Description(BlackoutPlan plan) =>
        FieldBriefing.Blackout(plan) + "\n\n" + FieldBriefing.BlackoutDetails(plan);

    internal static bool TryStart(Thing hq, VolunteerOffer offer, PlanetTile tile)
    {
        if (!QuestPart_VolunSupply.ValidHQ(hq) || offer.mission?.IsBlackout != true || offer.blackout?.Valid != true
            || VolunteerSystemComponent.GetOrCreate()?.Q3Completed != true || !FieldExpedition.CanOffer
            || QuestPart_VolunBlackout.Active != null || !FieldExpedition.Eligible(hq.Map, tile)) return false;
        return FieldExpedition.TryCreate<QuestPart_VolunBlackout>(hq, offer, tile,
            VolunDefOf.Volun_BlackoutSite, VolunDefOf.Volun_FieldBlackout, VolunDefOf.Volun_BlackoutSite.LabelCap,
            Description(offer.blackout), "Volun.Blackout.Accepted", part => part.Site);
    }
}

public sealed class QuestNode_Root_VolunBlackout : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerOffer>("volunOffer")?.blackout?.Valid == true && slate.Get<Site>("site") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_VolunBlackout>();
        part.Initialize(slate.Get<Site>("site"), slate.Get<VolunteerOffer>("volunOffer"), slate.Get<Map>("map").uniqueID);
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volun.Blackout.Left".Translate();
        part.expiryInfoPartTip = "Volun.Blackout.Due".Translate();
    }
}

public sealed class SitePartWorker_VolunBlackout : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart sitePart)
    {
        base.Notify_SiteMapAboutToBeRemoved(sitePart);
        if (sitePart.site.Map is Map map) QuestPart_VolunBlackout.For(map)?.BeforeRemoval();
    }
}

public sealed class GenStep_VolunBlackout : GenStep
{
    public override int SeedPart => 49302987;
    public override void Generate(Map map, GenStepParams parms) =>
        QuestPart_VolunBlackout.For(map)?.Deploy(map);
}
