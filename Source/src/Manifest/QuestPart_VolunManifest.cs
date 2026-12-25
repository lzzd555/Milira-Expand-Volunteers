using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>截击只结算已带出的原件。清场信号既不结束任务，也不跳过布阵。</summary>
public sealed class QuestPart_VolunManifest : QuestPart_Delay
{
    private const int SetupTicks = 45 * 60;
    private enum Outcome { Pending, Success, Fled, Burned, LeftEarly, Missing, Expired }

    internal VolunteerMissionDef Mission;
    internal ManifestRoute Route = new();
    public Site Site;
    private ManifestPlan plan;
    private TransitDocument manifest, orders;
    private RescueEvacuation party = new();
    private static readonly List<Pawn> NoRescueTargets = new();
    private int mapId, offerId;
    private string tag;
    private int arrival = -1, nextAttempt;
    private bool reminded;
    private int paid;
    private Outcome result;

    internal static QuestPart_VolunManifest Active
    {
        get
        {
            foreach (Quest q in Find.QuestManager.ActiveQuestsListForReading)
            {
                if (q?.State != QuestState.Ongoing || q.root != VolunDefOf.Volun_FieldManifest) continue;
                var part = q.GetFirstPartOfType<QuestPart_VolunManifest>();
                if (part != null && part.result == Outcome.Pending) return part;
            }
            return null;
        }
    }

    internal static QuestPart_VolunManifest For(Map map)
    {
        if (map?.Parent is not Site site || site.parts.Count == 0 ||
            site.MainSitePartDef != VolunDefOf.Volun_ManifestSite) return null;
        var part = Active;
        return part?.Site == site ? part : null;
    }

    internal void Initialize(Site site, VolunteerOffer offer, int home, string prefix)
    {
        Site = site;
        Mission = offer.mission;
        plan = offer.manifest;
        mapId = home;
        offerId = offer.id;
        tag = prefix;
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (result != Outcome.Pending) yield break;
            if (Site?.Spawned == true) yield return Site;
            var primary = manifest?.Target;
            var secondary = orders?.Target;
            if (primary != null) yield return primary;
            if (secondary != null && secondary != primary) yield return secondary;
        }
    }

    public override bool QuestPartReserves(Pawn p) => result == Outcome.Pending && p != null &&
        (manifest?.Reserved(p) == true || orders?.Reserved(p) == true);

    public override string DescriptionPart
    {
        get
        {
            if (result != Outcome.Pending) return ResultText();
            if (manifest != null)
                return "Volun.Manifest.Status".Translate(manifest.Status.Named("FILE"), orders.Status.Named("ORDERS"));
            return arrival < 0 ? null : DirectionText();
        }
    }

    private string DirectionText() => "Volun.Manifest.Direction".Translate(
        Route.Direction.Opposite.ToStringHuman().Named("FROM"), Route.Direction.ToStringHuman().Named("TO"));

    private void UpdateConvoy(Map map, int now)
    {
        if (manifest != null || now < nextAttempt || TicksLeft <= 0) return;
        if (arrival < 0)
        {
            var lead = map.mapPawns.FreeColonistsSpawned.Find(p => !p.IsQuestLodger());
            if (lead == null) return;
            if (!Route.Prepare(map, lead.Position))
            {
                nextAttempt = now + 60;
                return;
            }
            arrival = now + SetupTicks;
            Messages.Message(DirectionText() + " " + "Volun.Manifest.Prepare".Translate(),
                new TargetInfo(Route.Checkpoint, map), MessageTypeDefOf.NeutralEvent, false);
        }
        if (now < arrival) return;
        nextAttempt = now + 60;
        if (!Route.TrySpawn(map, plan, out var courier, out var captain, out var roster, out var dispatch)) return;
        manifest = new TransitDocument(courier, roster, tag + ".manifest");
        orders = new TransitDocument(captain, dispatch, tag + ".orders");
    }

    protected override void ProcessQuestSignal(Signal signal)
    {
        base.ProcessQuestSignal(signal);
        if (result != Outcome.Pending || manifest == null) return;
        manifest.Signal(signal.tag);
        orders.Signal(signal.tag);
        if (manifest.Lost && Site?.Map is Map map) Evaluate(map, closing: false);
    }

    public override void QuestPartTick()
    {
        if (result != Outcome.Pending) return;
        if (Site?.Spawned != true)
        {
            Finish(Outcome.Missing);
            return;
        }
        if (Site.Map is Map map)
        {
            Evaluate(map, closing: false);
            if (result != Outcome.Pending) return;
            if (party.Entered) UpdateConvoy(map, GenTicks.TicksGame);
        }
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volun.Manifest.Reminder".Translate(), Site, MessageTypeDefOf.CautionInput, true);
        }
        base.QuestPartTick();
    }

    internal void BeforeRemoval(Map map) => Evaluate(map, closing: true);

    private void Evaluate(Map map, bool closing)
    {
        if (result != Outcome.Pending) return;
        // 整批先登记，避免重组远行队在同一 tick 直接卸图而漏掉第二份文件。
        manifest?.Observe(map);
        orders?.Observe(map);
        if (manifest?.Lost == true)
        {
            Finish(manifest.Escaped ? Outcome.Fled : Outcome.Burned);
            return;
        }
        party.Observe(map, NoRescueTargets);
        if (closing || party.Withdrawn || party.Wiped)
            Finish(manifest == null ? Outcome.LeftEarly : Outcome.Missing);
    }

    protected override void DelayFinished() => Finish(Outcome.Expired);

    private void Finish(Outcome failure)
    {
        if (result != Outcome.Pending || quest.State != QuestState.Ongoing) return;
        bool success = manifest?.Delivered == true;
        result = success ? Outcome.Success : failure;
        paid = success ? plan.Reward(orders.Delivered) : 0;
        var system = VolunteerSystemComponent.GetOrCreate();
        system.MissionPool.RecordMissionResult(Mission, success, GenTicks.TicksGame);
        if (paid > 0) system.EarnPoints(paid);
        var location = Site?.HasMap == true ? Site : null;
        quest.End(success ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        var title = (success ? "LetterQuestCompletedLabel" : "LetterQuestFailedLabel").Translate();
        Find.LetterStack.ReceiveLetter(title + " · " + quest.name.CapitalizeFirst(), ResultText(),
            success ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, location, quest: quest);
    }

    private string ResultText()
    {
        string documents = manifest?.Delivered == true
            ? (orders?.Delivered == true ? "Both" : "Roster")
            : (orders?.Delivered == true ? "OnlyOrders" : "Neither");
        return ("Volun.Manifest." + result).Translate() + "\n" + "Volun.Manifest.Result".Translate(
            ("Volun.Manifest." + documents).Translate().Named("FILES"), paid.Named("PAY"));
    }

    public override void Cleanup()
    {
        base.Cleanup();
        FieldExpedition.RemoveUnvisited(Site);
        Site = null;
        party = new RescueEvacuation();
        manifest?.Release();
        orders?.Release();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref Mission, "mission");
        Scribe_References.Look(ref Site, "site");
        Scribe_Deep.Look(ref plan, "manifestPlan");
        Scribe_Deep.Look(ref Route, "route");
        Scribe_Deep.Look(ref manifest, "manifest");
        Scribe_Deep.Look(ref orders, "orders");
        Scribe_Deep.Look(ref party, "party");
        Scribe_Values.Look(ref tag, "tag");
        Scribe_Values.Look(ref mapId, "homeMapId");
        Scribe_Values.Look(ref offerId, "offerId");
        Scribe_Values.Look(ref arrival, "arrival", -1);
        Scribe_Values.Look(ref nextAttempt, "nextAttempt");
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Values.Look(ref result, "outcome");
        Scribe_Values.Look(ref paid, "paid");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && result == Outcome.Pending && plan?.Valid == true)
            quest.description = FieldManifest.Description(plan);
    }
}
