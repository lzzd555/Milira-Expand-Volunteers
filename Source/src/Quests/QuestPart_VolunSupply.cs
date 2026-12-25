using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

public sealed class QuestNode_Root_VolunSupply : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerMissionDef>("volunMission")?.kind == VolunteerMissionKind.Supply;

    protected override void RunInt()
    {
        var part = QuestGen.quest.AddPart<QuestPart_VolunSupply>();
        part.Mission = QuestGen.slate.Get<VolunteerMissionDef>("volunMission");
        part.Quote = QuestGen.slate.Get<VolunteerQuote>("volunQuote");
        part.OfferId = QuestGen.slate.Get<int>("volunOffer");
        part.MapId = QuestGen.slate.Get<Map>("map").uniqueID;
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volunteers.Supply.TimeLeft".Translate();
        part.expiryInfoPartTip = "Volunteers.Supply.DueAt".Translate();
    }
}

/// <summary>原版任务是接取后的唯一计时来源。按地图编号绑定，指挥部重建不丢单。</summary>
public sealed class QuestPart_VolunSupply : QuestPart_Delay
{
    public VolunteerMissionDef Mission;
    private VolunteerQuote quote;
    public VolunteerQuote Quote
    {
        get => quote ??= VolunteerQuote.Create(Mission, 0f);
        internal set => quote = value;
    }
    public int OfferId;
    public int MapId;
    private bool reminded;
    private bool settled;

    public static bool ValidHQ(Thing hq) =>
        hq?.Spawned == true && hq.def == VolunDefOf.Volun_Headquarters
        && hq.Faction == Faction.OfPlayer && hq.Map.IsPlayerHome;

    public static IEnumerable<QuestPart_VolunSupply> Active()
    {
        foreach (var q in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (q?.State != QuestState.Ongoing) continue;
            var part = q.GetFirstPartOfType<QuestPart_VolunSupply>();
            if (part?.Mission?.kind == VolunteerMissionKind.Supply && !part.settled) yield return part;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (settled) yield break;
            foreach (var map in Find.Maps)
            {
                if (map.uniqueID != MapId) continue;
                var buildings = map.listerBuildings.AllBuildingsColonistOfDef(VolunDefOf.Volun_Headquarters);
                if (buildings.Count > 0) yield return buildings[0];
                else if (map.Parent != null) yield return map.Parent;
                yield break;
            }
        }
    }

    public static bool TryStart(Thing hq, VolunteerOffer offer)
    {
        if (!ValidHQ(hq) || offer?.mission?.kind != VolunteerMissionKind.Supply) return false;
        var slate = new Slate();
        slate.Set("map", hq.Map);
        slate.Set("volunMission", offer.mission);
        slate.Set("volunOffer", offer.id);
        slate.Set("volunQuote", offer.Quote);
        slate.Set<string>("resolvedQuestName", "Volunteers.Supply.Title".Translate(offer.mission.LabelCap.Named("NAME")));
        slate.Set<string>("resolvedQuestDescription", "Volunteers.Supply.Description".Translate(
            offer.Quote.Requirements(offer.mission).Named("GOODS"), offer.Quote.Reward.Named("POINTS"),
            hq.Map.Parent.LabelCap.Named("BASE")));
        Quest q = null;
        try
        {
            // 先验证生成结果，避免把生成失败的卡片从待接池移除。
            q = QuestGen.Generate(VolunDefOf.Volun_SupplyDelivery, slate);
            var part = q?.GetFirstPartOfType<QuestPart_VolunSupply>();
            if (part?.Mission != offer.mission || part.Quote != offer.Quote || !q.initiallyAccepted) return false;
            Find.QuestManager.Add(q);
            if (part.State == QuestPartState.Enabled) return true;
            Find.QuestManager.Remove(q);
        }
        catch (Exception e)
        {
            if (q != null && Find.QuestManager.Contains(q)) Find.QuestManager.Remove(q);
            Log.Error($"[MiliraVolunteers] Failed to create delivery {offer.id}: {e}");
        }
        return false;
    }

    public override void QuestPartTick()
    {
        if (settled) return;
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volunteers.Supply.Reminder".Translate(quest.name.Named("NAME")),
                MessageTypeDefOf.CautionInput, historical: true);
        }
        base.QuestPartTick();
    }

    protected override void DelayFinished()
    {
        if (settled) return;
        settled = true;
        if (Mission != null)
            VolunteerSystemComponent.GetOrCreate()?.MissionPool.RecordSupplyResult(Mission, false, Find.TickManager.TicksGame);
        quest.End(QuestEndOutcome.Fail);
    }

    public bool CanDeliverAt(Thing hq) => !settled && Mission?.kind == VolunteerMissionKind.Supply
        && quest.State == QuestState.Ongoing
        && State == QuestPartState.Enabled && TicksLeft > 0 && ValidHQ(hq) && hq.Map.uniqueID == MapId;

    public void Deliver(Thing hq, ThingDefCountClass option)
    {
        var system = VolunteerSystemComponent.GetOrCreate();
        if (system == null || !CanDeliverAt(hq) || option?.thingDef == null
            || !Quote.Supplies.Exists(entry => entry.thingDef == option.thingDef && entry.count == option.count))
        {
            Messages.Message("Volunteers.Supply.Unavailable".Translate(), MessageTypeDefOf.RejectInput, false);
            return;
        }
        if (!VolunteerStock.TryConsume(hq.Map, option))
        {
            Messages.Message("Volunteers.Supply.Shortage".Translate(VolunteerMissionDef.OptionLabel(option).Named("GOODS")),
                MessageTypeDefOf.RejectInput, false);
            return;
        }
        settled = true;
        system.MissionPool.RecordSupplyResult(Mission, true, Find.TickManager.TicksGame);
        system.EarnPoints(Quote.Reward);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        string receipt = "Volunteers.Supply.Delivered".Translate(
            VolunteerMissionDef.OptionLabel(option).Named("GOODS"), Quote.Reward.Named("POINTS"),
            system.Points.Named("BALANCE"), system.TotalPointsEarned.Named("TOTAL"));
        Messages.Message(system.WithStoryGuidance(receipt), hq, MessageTypeDefOf.PositiveEvent);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref Mission, "mission");
        Scribe_Deep.Look(ref quote, "quote");
        Scribe_Values.Look(ref OfferId, "offerId");
        Scribe_Values.Look(ref MapId, "mapId", -1);
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Values.Look(ref settled, "settled");
    }
}
