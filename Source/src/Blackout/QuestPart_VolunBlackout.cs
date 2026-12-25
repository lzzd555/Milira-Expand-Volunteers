using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>全程只认本单两座塔的销毁事件。击杀、拆炮、复制和普通卸图均不计作摧毁塔。</summary>
public sealed class QuestPart_VolunBlackout : QuestPart_Delay
{
    private enum Outcome { Pending, Success, Expired, Withdrew, Lost }

    internal VolunteerMissionDef Mission;
    internal BlackoutPlan Plan;
    public Site Site;
    internal Building_BlackoutTower TowerA, TowerB;
    internal Building_BlackoutTerminal Terminal;
    private RescueEvacuation party = new();
    private static readonly List<Pawn> NoRescueTargets = new();
    private int mapId, offerId, paid;
    private bool deployed, reminded, downA, downB, copied;
    private Outcome result;
    internal bool Copied => copied;
    internal bool CanCopy => result == Outcome.Pending && deployed && !copied
        && Terminal?.Spawned == true && (TowerA?.Spawned == true || TowerB?.Spawned == true)
        && TicksLeft > 0;

    internal static QuestPart_VolunBlackout Active
    {
        get
        {
            foreach (Quest q in Find.QuestManager.ActiveQuestsListForReading)
            {
                if (q?.State != QuestState.Ongoing || q.root != VolunDefOf.Volun_FieldBlackout) continue;
                var part = q.GetFirstPartOfType<QuestPart_VolunBlackout>();
                if (part?.result == Outcome.Pending) return part;
            }
            return null;
        }
    }

    internal static QuestPart_VolunBlackout For(Map map)
    {
        if (map?.Parent is not Site site || site.parts.Count == 0 ||
            site.MainSitePartDef != VolunDefOf.Volun_BlackoutSite) return null;
        var part = Active;
        return part?.Site == site ? part : null;
    }

    internal void Initialize(Site site, VolunteerOffer offer, int home)
    {
        Site = site;
        Mission = offer.mission;
        Plan = offer.blackout;
        mapId = home;
        offerId = offer.id;
    }

    internal void Deploy(Map map)
    {
        if (deployed || result != Outcome.Pending) return;
        deployed = BlackoutBase.Build(map, this);
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (result != Outcome.Pending) yield break;
            if (Site?.Spawned == true) yield return Site;
            if (TowerA?.Spawned == true) yield return TowerA;
            if (TowerB?.Spawned == true) yield return TowerB;
            if (!copied && Terminal?.Spawned == true) yield return Terminal;
        }
    }

    public override string DescriptionPart => result != Outcome.Pending ? Summary() :
        !deployed ? null : "Volun.Blackout.Status".Translate(
            ((downA ? 1 : 0) + (downB ? 1 : 0)).Named("COUNT"),
            (copied ? "Volun.Blackout.Copied" : Terminal?.Spawned == true ?
                "Volun.Blackout.Available" : "Volun.Blackout.LostData").Translate().Named("DATA"));

    internal void Copy(Building_BlackoutTerminal terminal)
    {
        if (Terminal != terminal || !CanCopy) return;
        copied = true;
        Messages.Message("Volun.Blackout.CopyDone".Translate(), terminal, MessageTypeDefOf.PositiveEvent, false);
    }

    internal void TowerDestroyed(Building_BlackoutTower tower)
    {
        if (!deployed || result != Outcome.Pending) return;
        if (tower == TowerA && !downA) downA = true;
        else if (tower == TowerB && !downB) downB = true;
        else return;
        if (downA && downB) Finish(Outcome.Success);
        else Messages.Message("Volun.Blackout.Cut".Translate(tower.Wing.Named("WING")),
            Site, MessageTypeDefOf.PositiveEvent, false);
    }

    public override void QuestPartTick()
    {
        if (result != Outcome.Pending) return;
        if (Site?.Spawned != true || (Site.HasMap && !deployed))
        {
            Finish(Outcome.Lost);
            return;
        }
        if (deployed && Site.Map is Map map)
        {
            party.Observe(map, NoRescueTargets);
            if (party.Withdrawn || party.Wiped)
            {
                BeforeRemoval();
                return;
            }
        }
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volun.Blackout.Reminder".Translate(), Site, MessageTypeDefOf.CautionInput, true);
        }
        base.QuestPartTick();
    }

    internal void BeforeRemoval() => Finish(Outcome.Withdrew);
    protected override void DelayFinished() => Finish(Outcome.Expired);

    private void Finish(Outcome outcome)
    {
        if (result != Outcome.Pending || quest.State != QuestState.Ongoing) return;
        bool success = deployed && downA && downB;
        result = success ? Outcome.Success : outcome;
        paid = success ? Plan.Reward(copied) : 0;
        var system = VolunteerSystemComponent.GetOrCreate();
        system.MissionPool.RecordMissionResult(Mission, success, GenTicks.TicksGame);
        if (paid > 0) system.EarnPoints(paid);
        var location = Site?.HasMap == true ? Site : null;
        quest.End(success ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        var title = (success ? "LetterQuestCompletedLabel" : "LetterQuestFailedLabel").Translate();
        Find.LetterStack.ReceiveLetter(title + " · " + quest.name.CapitalizeFirst(), Summary(),
            success ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, location, quest: quest);
    }

    private string Summary() => ("Volun.Blackout." + result).Translate() + "\n" +
        "Volun.Blackout.Result".Translate(((downA ? 1 : 0) + (downB ? 1 : 0)).Named("COUNT"),
            (copied ? "Volun.Blackout.Copied" : "Volun.Blackout.Uncopied").Translate().Named("DATA"),
            paid.Named("PAY"));

    public override void Cleanup()
    {
        base.Cleanup();
        FieldExpedition.RemoveUnvisited(Site);
        Site = null;
        TowerA = TowerB = null;
        Terminal = null;
        party = new RescueEvacuation();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref Mission, "mission");
        Scribe_References.Look(ref Site, "site");
        Scribe_References.Look(ref TowerA, "towerA");
        Scribe_References.Look(ref TowerB, "towerB");
        Scribe_References.Look(ref Terminal, "terminal");
        Scribe_Deep.Look(ref Plan, "blackoutPlan");
        Scribe_Deep.Look(ref party, "party");
        Scribe_Values.Look(ref mapId, "homeMapId");
        Scribe_Values.Look(ref offerId, "offerId");
        Scribe_Values.Look(ref deployed, "deployed");
        Scribe_Values.Look(ref downA, "downA");
        Scribe_Values.Look(ref downB, "downB");
        Scribe_Values.Look(ref copied, "copied");
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Values.Look(ref paid, "paid");
        Scribe_Values.Look(ref result, "outcome");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && result == Outcome.Pending && Plan?.Valid == true)
            quest.description = FieldBlackout.Description(Plan);
    }
}
