using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

public sealed class QuestNode_Root_VolunManifest : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerOffer>("volunOffer")?.manifest?.Valid == true && slate.Get<Site>("site") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_VolunManifest>();
        part.Initialize(slate.Get<Site>("site"), slate.Get<VolunteerOffer>("volunOffer"),
            slate.Get<Map>("map").uniqueID, QuestGen.GenerateNewTargetQuestTag("convoy"));
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volun.Manifest.Time".Translate();
        part.expiryInfoPartTip = "Volun.Manifest.Due".Translate();
    }
}

public sealed class SitePartWorker_VolunManifest : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart sitePart)
    {
        base.Notify_SiteMapAboutToBeRemoved(sitePart);
        if (sitePart.site.Map is Map map) QuestPart_VolunManifest.For(map)?.BeforeRemoval(map);
    }
}

public sealed class GenStep_VolunManifest : GenStep
{
    public override int SeedPart => 35241773;
    public override void Generate(Map map, GenStepParams parms) =>
        QuestPart_VolunManifest.For(map)?.Route.Build(map);
}

internal static class FieldManifest
{
    internal static string Price(ManifestPlan plan) => plan?.Valid == true
        ? $"{plan.Reward(false)}–{plan.Reward(true)}" : "—";

    internal static string Brief(ManifestPlan plan) => plan?.Valid == true
        ? "Volun.Manifest.Brief".Translate(plan.Count.Named("COUNT"), plan.Power.Named("POWER"),
            plan.Reward(false).Named("PAY"))
        : "Volun.Manifest.Unavailable".Translate();

    internal static string Detail(ManifestPlan plan) =>
        "Volun.Manifest.Groups".Translate(FieldExpedition.Roster(plan.Front).Named("FRONT"),
            FieldExpedition.Roster(plan.Middle).Named("MIDDLE"), FieldExpedition.Roster(plan.Rear).Named("REAR"))
        + "\n\n" + "Volun.Manifest.Rules".Translate(plan.Reward(true).Named("BOTH"));

    internal static string Description(ManifestPlan plan) => Brief(plan) + "\n\n" + Detail(plan);

    internal static bool TryStart(Thing hq, VolunteerOffer offer, PlanetTile tile)
    {
        if (!QuestPart_VolunSupply.ValidHQ(hq) || offer.mission?.IsManifest != true || offer.manifest?.Valid != true
            || VolunteerSystemComponent.GetOrCreate()?.Q2Completed != true || !FieldExpedition.CanOffer
            || QuestPart_VolunManifest.Active != null || !FieldExpedition.Eligible(hq.Map, tile)) return false;
        return FieldExpedition.TryCreate<QuestPart_VolunManifest>(hq, offer, tile,
            VolunDefOf.Volun_ManifestSite, VolunDefOf.Volun_FieldManifest, VolunDefOf.Volun_ManifestSite.LabelCap,
            Description(offer.manifest), "Volun.Manifest.Accepted", part => part.Site);
    }
}
