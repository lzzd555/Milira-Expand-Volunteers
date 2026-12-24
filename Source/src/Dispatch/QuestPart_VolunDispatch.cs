using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

public sealed class QuestNode_Root_VolunDispatch : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerOffer>("volunOffer")?.mission?.kind == VolunteerMissionKind.Dispatch
        && slate.Get<VolunDispatchSite>("workSite") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_VolunDispatch>();
        part.Initialize(slate.Get<VolunteerOffer>("volunOffer"), slate.Get<VolunDispatchSite>("workSite"),
            slate.Get<Map>("map").uniqueID);
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volun.Dispatch.Left".Translate();
        part.expiryInfoPartTip = "Volun.Dispatch.Due".Translate();
    }
}

/// <summary>原版任务计时含去程。只有在工作格停留的时间计入本次外派。</summary>
public sealed class QuestPart_VolunDispatch : QuestPart_Delay
{
    private VolunteerMissionDef mission;
    private VolunteerQuote quote;
    private int offerId, mapId;
    private VolunDispatchSite site;
    private Pawn worker;
    private Caravan party;
    private int level;
    private int finishAt = -1;
    private bool reminded, settled;

    internal VolunteerMissionDef Mission => mission;
    internal VolunteerQuote Quote => quote;
    internal bool Working => worker != null && !settled;
    private int WorkTicks => quote.Hours * GenDate.TicksPerHour;
    internal bool TooLate => quote == null || TicksLeft < WorkTicks;

    internal void Initialize(VolunteerOffer offer, VolunDispatchSite location, int home)
    {
        mission = offer.mission;
        offerId = offer.id;
        quote = offer.Quote;
        site = location;
        mapId = home;
    }

    internal static IEnumerable<QuestPart_VolunDispatch> Active()
    {
        foreach (var q in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (q?.State != QuestState.Ongoing) continue;
            var part = q.GetFirstPartOfType<QuestPart_VolunDispatch>();
            if (part != null && !part.settled && part.mission != null) yield return part;
        }
    }

    internal static QuestPart_VolunDispatch For(VolunDispatchSite location)
    {
        foreach (var part in Active())
            if (part.site == location) return part;
        return null;
    }

    internal static bool TryStart(Thing hq, VolunteerOffer offer, PlanetTile tile)
    {
        if (!QuestPart_VolunSupply.ValidHQ(hq) || offer?.mission?.kind != VolunteerMissionKind.Dispatch
            || !DispatchWorld.Valid(hq.Map, tile, out int distance)) return false;
        foreach (var other in Active())
            if (other.Mission == offer.mission || other.offerId == offer.id) return false;

        Quest generated = null;
        VolunDispatchSite location = null;
        bool accepted = false;
        try
        {
            var def = offer.mission;
            location = DispatchWorld.Create(tile, def);
            if (location?.Spawned != true) return false;
            var slate = new Slate();
            slate.Set("map", hq.Map);
            slate.Set("volunOffer", offer);
            slate.Set("workSite", location);
            slate.Set<string>("resolvedQuestName", "Volun.Dispatch.Title".Translate(def.LabelCap.Named("NAME")));
            slate.Set<string>("resolvedQuestDescription", "Volun.Dispatch.Description".Translate(
                hq.Map.Parent.LabelCap.Named("BASE"), DispatchText.Place(def).Named("PLACE"),
                distance.Named("DIST"), Summary(def, offer.Quote).Named("DETAILS")));
            generated = QuestGen.Generate(VolunDefOf.Volun_Dispatch, slate);
            var part = generated?.GetFirstPartOfType<QuestPart_VolunDispatch>();
            if (part?.site != location || !generated.initiallyAccepted) return false;
            Find.QuestManager.Add(generated);
            accepted = part.State == QuestPartState.Enabled;
            if (!accepted) return false;
        }
        catch (Exception e)
        {
            Log.Error($"[MiliraVolunteers] Could not start assignment {offer.id}: {e}");
            return false;
        }
        finally
        {
            if (!accepted)
            {
                if (generated != null && Find.QuestManager.Contains(generated)) Find.QuestManager.Remove(generated);
                if (location?.Spawned == true) DispatchWorld.Remove(location);
            }
        }
        Messages.Message("Volun.Dispatch.Accepted".Translate(offer.mission.LabelCap.Named("NAME"),
            location.Label.Named("PLACE")), location, MessageTypeDefOf.PositiveEvent, false);
        return true;
    }

    internal static string Summary(VolunteerMissionDef def, VolunteerQuote quoted) =>
        "Volun.Dispatch.Summary".Translate(quoted.Requirements(def).Named("WORK"),
            quoted.DispatchPoints(0).Named("MIN"), quoted.DispatchPoints(18).Named("MAX"),
            quoted.DispatchPoints(8).Named("PAY"), quoted.Experience.Named("XP"));

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get { if (!settled && site?.Spawned == true) yield return site; }
    }

    public override string DescriptionPart => settled || mission == null ? null : Status;

    internal string Status
    {
        get
        {
            if (Working)
                return "Volun.Dispatch.Working".Translate(worker.LabelShortCap.Named("WORKER"), level.Named("LEVEL"),
                    quote.DispatchPoints(level).Named("PAY"), Math.Max(0, finishAt - GenTicks.TicksGame)
                        .ToStringTicksToPeriod(allowSeconds: true).Named("TIME"));
            if (TooLate) return "Volun.Dispatch.TooLate".Translate();
            return "Volun.Dispatch.Waiting".Translate(quote.Requirements(mission).Named("WORK"),
                (TicksLeft - WorkTicks).ToStringTicksToPeriod(allowSeconds: true).Named("TIME"));
        }
    }

    internal string ExpectedFinish => GenDate.DateFullStringWithHourAt(
        GenDate.TickGameToAbs(GenTicks.TicksGame + WorkTicks), Find.WorldGrid.LongLatOf(site.Tile));

    private bool AtSite(Caravan caravan) => site?.Spawned == true && caravan?.Spawned == true
        && caravan.IsPlayerControlled && caravan.Tile == site.Tile;

    private bool Ready(Caravan caravan) => !settled && worker == null && quest?.State == QuestState.Ongoing
        && State == QuestPartState.Enabled && !TooLate && AtSite(caravan);

    internal string Blocked(Pawn pawn)
    {
        if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.Downed || pawn.InMentalState ||
            !pawn.IsFreeNonSlaveColonist || pawn.IsQuestLodger() || pawn.skills == null ||
            pawn.DevelopmentalStage.Baby()) return "Volun.Dispatch.Unfit";
        if (pawn.skills.GetSkill(mission.skill).TotallyDisabled) return "Volun.Dispatch.Disabled";
        return null;
    }

    internal void OpenWork(Caravan caravan)
    {
        if (!Ready(caravan))
        {
            Reject(TooLate ? "Volun.Dispatch.TooLate" : "Volun.Dispatch.Unavailable");
            return;
        }
        Find.WindowStack.Add(new Dialog_DispatchWorker(this, caravan));
    }

    internal bool StartWork(Caravan caravan, Pawn pawn)
    {
        if (!Ready(caravan) || Blocked(pawn) != null || !caravan.ContainsPawn(pawn))
        {
            Reject("Volun.Dispatch.Unavailable");
            return false;
        }
        // 主动开工即停下，之后若玩家另下移动指令，以实际离开工作格为中断条件。
        caravan.pather.StopDead();
        party = caravan;
        worker = pawn;
        level = worker.skills.GetSkill(mission.skill).Level;
        finishAt = GenTicks.TicksGame + WorkTicks;
        Messages.Message(Status, site, MessageTypeDefOf.NeutralEvent, false);
        return true;
    }

    private static void Reject(string key) =>
        Messages.Message(key.Translate(), MessageTypeDefOf.RejectInput, false);

    internal void StopWork()
    {
        if (!Working) return;
        worker = null;
        party = null;
        finishAt = -1;
        level = 0;
        Messages.Message("Volun.Dispatch.Interrupted".Translate(mission.LabelCap.Named("NAME")), site,
            MessageTypeDefOf.CautionInput, false);
    }

    public override void QuestPartTick()
    {
        if (settled) return;
        if (site?.Spawned != true || mission == null || quote == null)
        {
            DelayFinished();
            return;
        }
        int now = GenTicks.TicksGame;
        if (Working)
        {
            // 跟随工作人员，不依赖原远行队仍存在。仅当人和队伍都在工作格才延续进度。
            party = worker.GetCaravan();
            if (!AtSite(party) || !party.ContainsPawn(worker) || Blocked(worker) != null)
                StopWork();
            else if (now >= finishAt && finishAt <= EnableTick + delayTicks)
            {
                var system = VolunteerSystemComponent.GetOrCreate();
                settled = true;
                system.DispatchReports.Complete(system, mission, quote, level, worker, party, mapId);
                system.MissionPool.RecordDispatchResult(mission, true, now);
                quest.End(QuestEndOutcome.Success, sendLetter: false);
                return;
            }
        }
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volun.Dispatch.Reminder".Translate(quest.name.Named("NAME")), site,
                MessageTypeDefOf.CautionInput, historical: true);
        }
        // 先处理恰好在截止 tick 做完的工作，再交给原版延时部件判过期。
        base.QuestPartTick();
    }

    protected override void DelayFinished()
    {
        if (settled) return;
        settled = true;
        VolunteerSystemComponent.GetOrCreate()?.MissionPool.RecordDispatchResult(mission, false, GenTicks.TicksGame);
        quest.End(QuestEndOutcome.Fail);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (site?.Spawned == true) DispatchWorld.Remove(site);
        site = null;
        worker = null;
        party = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref mission, "mission");
        Scribe_Deep.Look(ref quote, "quote");
        Scribe_Values.Look(ref offerId, "offerId");
        Scribe_Values.Look(ref mapId, "mapId", -1);
        Scribe_References.Look(ref site, "workSite");
        Scribe_References.Look(ref worker, "worker");
        Scribe_References.Look(ref party, "party");
        Scribe_Values.Look(ref level, "level");
        Scribe_Values.Look(ref finishAt, "finishAt", -1);
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Values.Look(ref settled, "settled");
    }
}
