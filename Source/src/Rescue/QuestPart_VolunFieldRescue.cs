using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>一份营救只绑定一处地点、四名目标和一份生成时的报价。</summary>
public sealed class QuestPart_VolunFieldRescue : QuestPart_Delay
{
    private enum Outcome { Pending, Cleared, Escorted, Abandoned, NoSurvivors, Wiped, Expired, Lost }

    public Site Site;
    internal VolunteerMissionDef Mission => mission;
    internal RescueEvacuation Evacuation = new();
    internal List<Pawn> Targets = new();
    private List<Pawn> enemies = new();
    private VolunteerMissionDef mission;
    private RescuePlan plan;
    private string clearSignal;
    private int mapId, offerId;
    private bool deployed, reminded;
    private int retryAt;
    private Outcome result;
    private int survivors, paid;

    internal static QuestPart_VolunFieldRescue Active
    {
        get
        {
            foreach (var q in Find.QuestManager.ActiveQuestsListForReading)
            {
                if (q?.State != QuestState.Ongoing || q.root != VolunDefOf.Volun_FieldRescue) continue;
                var part = q.GetFirstPartOfType<QuestPart_VolunFieldRescue>();
                if (part != null && part.result == Outcome.Pending) return part;
            }
            return null;
        }
    }

    internal static QuestPart_VolunFieldRescue For(Map map)
    {
        if (map?.Parent is not Site site || site.parts.Count == 0 ||
            site.MainSitePartDef != VolunDefOf.Volun_FieldRescueSite) return null;
        var part = Active;
        return part?.Site == site ? part : null;
    }

    internal void Initialize(Site site, VolunteerOffer offer, int home, string signal)
    {
        Site = site;
        plan = offer.rescue;
        mission = offer.mission;
        offerId = offer.id;
        mapId = home;
        clearSignal = signal;
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get { if (Site?.Spawned == true) yield return Site; }
    }

    public override bool QuestPartReserves(Pawn p) =>
        result == Outcome.Pending && p != null && Targets?.Contains(p) == true;

    public override string DescriptionPart => result == Outcome.Pending ? null : ResultText();

    internal void Deploy(Map map)
    {
        if (deployed || result != Outcome.Pending || GenTicks.TicksGame < retryAt) return;
        retryAt = GenTicks.TicksGame + 250;
        deployed = RescueBattle.TryGenerate(map, plan, Targets, enemies)
            && Targets.Count == 4 && enemies.Count == plan.Count;
    }

    protected override void ProcessQuestSignal(Signal signal)
    {
        base.ProcessQuestSignal(signal);
        if (signal.tag != clearSignal || !deployed || result != Outcome.Pending || Site?.Map == null) return;
        Evaluate(Site.Map, checkCombat: true);
    }

    public override void QuestPartTick()
    {
        if (result != Outcome.Pending) return;
        if (Site?.Spawned != true || plan == null)
        {
            Finish(Outcome.Lost);
            return;
        }
        if (Site.Map is Map map)
        {
            if (!deployed) Deploy(map);
            if (deployed) Evaluate(map, checkCombat: TicksLeft <= 0 || GenTicks.TicksGame % 60 == 0);
            if (result != Outcome.Pending) return;
        }
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volun.Rescue.Reminder".Translate(quest.name.Named("NAME")),
                Site, MessageTypeDefOf.CautionInput, historical: true);
        }
        base.QuestPartTick();
    }

    internal void BeforeRemoval(Map map)
    {
        if (result != Outcome.Pending) return;
        if (deployed) Evaluate(map, checkCombat: true);
        if (result == Outcome.Pending) Finish(Outcome.Lost);
    }

    private void Evaluate(Map map, bool checkCombat)
    {
        Evacuation.Observe(map, Targets);
        if (!Evacuation.Entered) return;
        if (Evacuation.Wiped)
        {
            Finish(Outcome.Wiped);
            return;
        }

        // 整图信号仅用于提前复查。无关敌军可能阻止信号，跃击也可能让它提前发出。
        // 最后一批撤离时先查三路围攻队，避免把已击退敌军的救援误判为弃援。
        bool leaving = Evacuation.Withdrawn;
        if ((checkCombat || leaving) && !enemies.Exists(MissionEnemy.IsActive))
        {
            survivors = Evacuation.Survivors(map, Targets);
            Finish(Outcome.Cleared);
            return;
        }
        if (!leaving) return;
        survivors = Evacuation.SafeCount(Targets);
        Finish(!Evacuation.AllSurvivorsSafe(Targets) ? Outcome.Abandoned :
            survivors > 0 ? Outcome.Escorted : Outcome.NoSurvivors);
    }

    protected override void DelayFinished() => Finish(Outcome.Expired);

    private void Finish(Outcome outcome)
    {
        if (result != Outcome.Pending || quest.State != QuestState.Ongoing) return;
        result = outcome;
        bool success = outcome is Outcome.Cleared or Outcome.Escorted;
        if (!success && deployed) survivors = Evacuation.SafeCount(Targets);
        var system = VolunteerSystemComponent.GetOrCreate();
        paid = success ? plan.Reward(survivors) : 0;
        system.MissionPool.RecordMissionResult(mission, success, GenTicks.TicksGame);
        if (paid > 0) system.EarnPoints(paid);
        var target = Site?.HasMap == true ? Site : null;
        quest.End(success ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        string title = success ? "LetterQuestCompletedLabel" : "LetterQuestFailedLabel";
        Find.LetterStack.ReceiveLetter(title.Translate() + " · " + quest.name.CapitalizeFirst(), ResultText(),
            success ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, target, quest: quest);
    }

    private string ResultText() => ("Volun.Rescue." + result).Translate() + "\n" +
        (result == Outcome.Cleared ? "Volun.Rescue.Result" : "Volun.Rescue.Evacuated")
            .Translate(survivors.Named("COUNT"), paid.Named("POINTS"));

    public override void Cleanup()
    {
        base.Cleanup();
        // 已进场的地图完全交还给 Site。仍有救援队或在途运输时原版会保留战场。
        FieldExpedition.RemoveUnvisited(Site);
        Site = null;
        Targets.Clear();
        enemies.Clear();
        Evacuation = new RescueEvacuation();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref Site, "site");
        Scribe_Defs.Look(ref mission, "mission");
        Scribe_Deep.Look(ref plan, "plan");
        Scribe_Deep.Look(ref Evacuation, "evacuation");
        Scribe_Collections.Look(ref Targets, "targets", LookMode.Reference);
        Scribe_Collections.Look(ref enemies, "enemies", LookMode.Reference);
        Scribe_Values.Look(ref mapId, "homeMapId");
        Scribe_Values.Look(ref offerId, "offerId");
        Scribe_Values.Look(ref clearSignal, "clearSignal");
        Scribe_Values.Look(ref deployed, "deployed");
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Values.Look(ref result, "result");
        Scribe_Values.Look(ref survivors, "survivors");
        Scribe_Values.Look(ref paid, "paid");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && result == Outcome.Pending && plan?.Valid == true)
        {
            quest.description = FieldRescue.Brief(plan) + "\n\n" + FieldRescue.Detail(plan);
            if (Site != null) Site.customLabel = FieldRescue.Scene(plan);
        }
    }
}
