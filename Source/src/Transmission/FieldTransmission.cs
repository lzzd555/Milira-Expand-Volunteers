using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

internal static class FieldTransmission
{
    internal static string Description(TransmissionPlan plan) =>
        FieldBriefing.Transmission(plan) + "\n\n" + FieldBriefing.TransmissionDetails(plan);

    internal static bool TryStart(Thing hq, VolunteerOffer offer, PlanetTile tile)
    {
        var system = VolunteerSystemComponent.GetOrCreate();
        var plan = offer.transmission;
        if (!QuestPart_VolunSupply.ValidHQ(hq) || offer.mission?.IsTransmission != true
            || system?.Q2Completed != true || plan?.Valid != true
            || plan.Waves.Count != (system.Q3Completed ? 4 : 3) || !FieldExpedition.CanOffer
            || QuestPart_VolunTransmission.Active != null || !FieldExpedition.Eligible(hq.Map, tile)) return false;
        return FieldExpedition.TryCreate<QuestPart_VolunTransmission>(hq, offer, tile,
            VolunDefOf.Volun_TransmissionSite, VolunDefOf.Volun_FieldTransmission,
            VolunDefOf.Volun_TransmissionSite.LabelCap, Description(plan), "Volun.Radio.Accepted", part => part.Site);
    }
}

public sealed class QuestNode_Root_VolunTransmission : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerOffer>("volunOffer")?.transmission?.Valid == true && slate.Get<Site>("site") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_VolunTransmission>();
        part.Initialize(slate.Get<Site>("site"), slate.Get<VolunteerOffer>("volunOffer"),
            slate.Get<Map>("map").uniqueID, QuestGen.GenerateNewTargetQuestTag("relay"));
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volun.Radio.Time".Translate();
        part.expiryInfoPartTip = "Volun.Radio.Due".Translate();
    }
}

public sealed class SitePartWorker_VolunTransmission : SitePartWorker
{
    public override void Notify_SiteMapAboutToBeRemoved(SitePart part)
    {
        base.Notify_SiteMapAboutToBeRemoved(part);
        if (part.site.Map is Map map) QuestPart_VolunTransmission.For(map)?.CloseSite();
    }
}

/// <summary>只有本任务持有发送进度。原版清场信号、敌军离场和电台操作员的后续行为均不改变进度。</summary>
public sealed class QuestPart_VolunTransmission : QuestPart_Delay
{
    internal VolunteerMissionDef Mission;
    public Site Site;
    private TransmissionPlan plan;
    private int mapId, offerId;
    private string tag;
    internal Building Relay;
    private RescueEvacuation party = new();
    private static readonly List<Pawn> NoTargets = new();
    private List<Pawn> attackers = new();
    private List<IntVec3> entries = new();
    private int completed, paid, elapsed, launched;
    private int lastTick = -1, retryAt;
    private bool sending, offline, reminded, waiting, settled;

    internal int Completed => completed;
    internal bool Sending => sending;
    internal bool Operational => Relay?.Spawned == true && Relay.HitPoints > Relay.MaxHitPoints / 2;
    private TransmissionWave Wave => !settled && plan != null && completed < plan.Waves.Count ? plan.Waves[completed] : null;
    private string SegmentName => ("Volun.Radio.Segment" + (completed == 2 && plan.Waves.Count == 4 ? "3B" : (completed + 1).ToString())).Translate();

    internal static QuestPart_VolunTransmission Active
    {
        get
        {
            foreach (var q in Find.QuestManager.ActiveQuestsListForReading)
                if (q?.State == QuestState.Ongoing && q.root == VolunDefOf.Volun_FieldTransmission &&
                    q.GetFirstPartOfType<QuestPart_VolunTransmission>() is { settled: false } part) return part;
            return null;
        }
    }

    internal static QuestPart_VolunTransmission For(Map map)
    {
        if (map?.Parent is not Site site || site.parts.Count == 0 ||
            site.MainSitePartDef != VolunDefOf.Volun_TransmissionSite) return null;
        var part = Active;
        return part?.Site == site ? part : null;
    }

    internal void Initialize(Site site, VolunteerOffer offer, int home, string signal)
    {
        Site = site;
        Mission = offer.mission;
        plan = offer.transmission;
        offerId = offer.id;
        mapId = home;
        tag = signal;
    }

    internal void Install(Building radio)
    {
        Relay = radio;
        QuestUtility.AddQuestTag(radio, tag);
        Forecast();
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Site?.Spawned == true) yield return Site;
            if (Relay?.Spawned == true) yield return Relay;
        }
    }

    private string Summary => "Volun.Radio.Summary".Translate(completed.Named("DONE"),
        plan.Waves.Count.Named("TOTAL"), paid.Named("PAID"));

    public override string DescriptionPart => settled ? ResultText() : Summary;

    internal string Inspect()
    {
        var wave = Wave;
        if (wave == null) return Summary;
        string state = (!Operational ? "Volun.Radio.Offline" : waiting ? "Volun.Radio.Waiting" :
            sending ? "Volun.Radio.Sending" : "Volun.Radio.Ready").Translate();
        var detail = "Volun.Radio.Progress".Translate(SegmentName.Named("NAME"), state.Named("STATE"),
            ((wave.Duration - elapsed + 59) / 60).Named("SECONDS"), wave.Reward.Named("PAY"));
        var directions = new List<string>();
        for (int i = 0; i < wave.GroupCount && i < entries.Count; ++i)
        {
            string dir = RelayBattle.Direction(entries[i], Relay.Map).ToStringHuman();
            string timing = i < launched ? "Volun.Radio.Arrived".Translate() :
                "Volun.Radio.Offset".Translate((wave.At(i) / 60).Named("SECONDS"));
            directions.Add("Volun.Radio.Group".Translate(dir.Named("DIRECTION"),
                wave.Group(i).Count.Named("COUNT"), timing.Named("WHEN")));
        }
        string roster = directions.Count == 0 ? "Volun.Radio.NoPath".Translate() : string.Join(" · ", directions);
        return Summary + "\n" + detail + "\n" + roster;
    }

    private void Forecast()
    {
        entries.Clear();
        retryAt = GenTicks.TicksGame + 250;
        if (Relay?.Spawned == true && Wave != null)
            RelayBattle.Forecast(Relay, Wave, entries);
    }

    internal bool CanStart => Wave != null && !sending && Operational && TicksLeft > 0 && entries.Count == Wave.GroupCount;

    internal void Start(int expected)
    {
        if (completed != expected || !CanStart) return;
        var wave = Wave;
        // 到达操作结束时再检查全部方向，失效就更新预告，由玩家重新决定是否启动。
        if (!RelayBattle.StillValid(Relay, wave, entries) || !ReleaseGroups(0))
        {
            Forecast();
            Messages.Message("Volun.Radio.Changed".Translate(), Relay, MessageTypeDefOf.RejectInput, false);
            return;
        }
        sending = true;
        offline = false;
        lastTick = GenTicks.TicksGame;
        retryAt = 0;
        Messages.Message("Volun.Radio.Started".Translate(SegmentName.Named("NAME")), Relay,
            MessageTypeDefOf.ThreatSmall, false);
    }

    private bool ReleaseGroups(int through)
    {
        var wave = Wave;
        int end = launched;
        while (end < wave.GroupCount && wave.At(end) <= through) end++;
        if (end == launched) return true;
        if (!RelayBattle.Deploy(Relay, wave, entries, launched, end, attackers, quest.id)) return false;
        launched = end;
        return true;
    }

    protected override void ProcessQuestSignal(Signal signal)
    {
        base.ProcessQuestSignal(signal);
        if (signal.tag == tag + ".Destroyed" && !settled)
            CloseSite();
    }

    public override void QuestPartTick()
    {
        if (settled) return;
        if (Site?.Spawned != true || Wave == null)
        {
            Finish();
            return;
        }
        if (Site.Map is Map map)
        {
            party.Observe(map, NoTargets);
            if (Relay?.Spawned != true || party.Withdrawn || party.Wiped)
            {
                CloseSite();
                return;
            }
            if (!sending && entries.Count == 0 && GenTicks.TicksGame >= retryAt) Forecast();
            Advance(GenTicks.TicksGame);
            if (settled) return;
        }
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volun.Radio.Reminder".Translate(), Site, MessageTypeDefOf.CautionInput, true);
        }
        base.QuestPartTick();
    }

    private void Advance(int tick)
    {
        if (!sending || tick <= lastTick) return;
        lastTick = tick;
        if (!Operational)
        {
            NotifyOffline();
            return;
        }
        offline = false;
        // 延后批次若被临时封路，冻结在到场点前，不能靠封出生格跳过该批。
        if (waiting && tick < retryAt) return;
        if (!ReleaseGroups(elapsed + 1))
        {
            if (!waiting) Messages.Message("Volun.Radio.Waiting".Translate(), Relay, MessageTypeDefOf.CautionInput, false);
            waiting = true;
            retryAt = tick + 60;
            return;
        }
        waiting = false;
        if (++elapsed >= Wave.Duration) Credit();
    }

    internal void NotifyOffline()
    {
        if (offline || settled || Relay?.Spawned != true) return;
        offline = true;
        Messages.Message("Volun.Radio.Damaged".Translate(), Relay, MessageTypeDefOf.CautionInput, false);
    }

    internal void Repair()
    {
        if (settled || Relay?.Spawned != true) return;
        Relay.HitPoints = System.Math.Min(Relay.MaxHitPoints, Relay.HitPoints + 400);
        if (Operational) offline = false;
    }

    private void Credit()
    {
        var wave = Wave;
        if (!sending || wave == null || elapsed < wave.Duration || launched != wave.GroupCount) return;
        string segment = SegmentName;
        completed++;
        paid += wave.Reward;
        elapsed = launched = 0;
        sending = offline = waiting = false;
        entries.Clear();
        VolunteerSystemComponent.GetOrCreate().EarnPoints(wave.Reward);
        Messages.Message("Volun.Radio.Sent".Translate(segment.Named("NAME"), wave.Reward.Named("PAY")),
            Site, MessageTypeDefOf.PositiveEvent, false);
        if (completed == plan.Waves.Count) Finish();
        else Forecast();
    }

    internal void CloseSite()
    {
        if (settled) return;
        // 同一游戏刻若结束事件先于 QuestPartTick，先补算已满的一段，绝不补刷未到场的小组。
        if (sending && !offline && !waiting && (Relay?.Spawned != true || Operational)
            && Wave != null && launched == Wave.GroupCount &&
            elapsed + (GenTicks.TicksGame > lastTick ? 1 : 0) >= Wave.Duration)
        {
            elapsed = Wave.Duration;
            Credit();
        }
        Finish();
    }

    protected override void DelayFinished() => Finish();

    private string ResultText() => (completed == plan.Waves.Count ? "Volun.Radio.Full" :
        completed > 0 ? "Volun.Radio.Partial" : "Volun.Radio.Failed").Translate() + "\n" + Summary;

    private void Finish()
    {
        if (settled || quest.State != QuestState.Ongoing) return;
        settled = true;
        bool success = completed > 0;
        VolunteerSystemComponent.GetOrCreate().MissionPool.RecordMissionResult(Mission, success, GenTicks.TicksGame);
        var target = Site?.HasMap == true ? Site : null;
        quest.End(success ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        var title = (success ? "LetterQuestCompletedLabel" : "LetterQuestFailedLabel").Translate();
        Find.LetterStack.ReceiveLetter(title + " · " + quest.name.CapitalizeFirst(), ResultText(),
            success ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, target, quest: quest);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (Site?.Map is Map map)
        {
            foreach (Lord lord in map.lordManager.lords.ToArray())
                if (lord.LordJob is LordJob_TransmissionAttack job && job.QuestId == quest.id)
                    lord.ReceiveMemo(LordJob_TransmissionAttack.Withdraw);
        }
        FieldExpedition.RemoveUnvisited(Site);
        Site = null;
        Relay = null;
        sending = false;
        entries.Clear();
        attackers.Clear();
        party = new();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref Mission, "mission");
        Scribe_Deep.Look(ref plan, "wavePlan");
        Scribe_References.Look(ref Site, "site");
        Scribe_References.Look(ref Relay, "relay");
        Scribe_Deep.Look(ref party, "party");
        Scribe_Collections.Look(ref attackers, "attackers", LookMode.Reference);
        Scribe_Collections.Look(ref entries, "entries", LookMode.Value);
        Scribe_Values.Look(ref mapId, "homeMapId");
        Scribe_Values.Look(ref offerId, "offerId");
        Scribe_Values.Look(ref tag, "tag");
        Scribe_Values.Look(ref completed, "completed");
        Scribe_Values.Look(ref paid, "paid");
        Scribe_Values.Look(ref elapsed, "elapsed");
        Scribe_Values.Look(ref launched, "launched");
        Scribe_Values.Look(ref lastTick, "lastTick", -1);
        Scribe_Values.Look(ref retryAt, "retryAt");
        Scribe_Values.Look(ref sending, "sending");
        Scribe_Values.Look(ref offline, "offline");
        Scribe_Values.Look(ref waiting, "waiting");
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Values.Look(ref settled, "settled");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && !settled && plan?.Valid == true)
            quest.description = FieldTransmission.Description(plan);
    }
}
