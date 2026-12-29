using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>两处目标各自存档。留场、回传、撤离和死亡可乱序，统一在任务实例结算。</summary>
public sealed class QuestPart_VolunQ3 : QuestPartActivable
{
    internal Site Site;
    internal Faction Enemy;
    internal FortressDefense Defense = new();
    internal FortressDevices Devices = new();
    internal FortressRescue Rescue = new();
    internal bool Released => Devices?.Released == true;
    private bool deployed, deploymentFailed;
    private string report;
    private bool refreshing;

    internal static QuestPart_VolunQ3 Active
    {
        get
        {
            if (Find.QuestManager == null) return null;
            foreach (Quest q in Find.QuestManager.ActiveQuestsListForReading)
                if (q?.root == VolunDefOf.Volun_Q3_Fortress && q.State == QuestState.Ongoing)
                    return q.GetFirstPartOfType<QuestPart_VolunQ3>();
            return null;
        }
    }

    internal static QuestPart_VolunQ3 For(Map map)
    {
        if (map?.Parent is not Site site || site.parts.Count == 0 ||
            site.MainSitePartDef != VolunDefOf.Volun_PrisonFortress) return null;
        var part = Active;
        return part?.Site == site && part.report == null ? part : null;
    }

    internal void Deploy(Map map)
    {
        if (deployed || deploymentFailed) return;
        try
        {
            deployed = Enemy != null && Defense.Build(map, Enemy) && Devices.Build(map) && Rescue.Build(map);
        }
        catch (Exception error)
        {
            Log.Error($"[MiliraVolunteers] Fortress generation failed: {error}");
        }
        // 不在生成地图期间结束任务或再次部署部分生成的战场。
        deploymentFailed = !deployed;
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Site?.Spawned == true) yield return Site;
            if (deployed && Devices != null)
                foreach (var target in Devices.Targets) yield return target;
        }
    }

    public override string DescriptionPart
    {
        get
        {
            if (report != null) return report;
            if (!deployed || Devices == null || Rescue == null) return null;
            string text = Devices.Summary;
            if (Devices.PrisonVisible || Released) text += "\n" + Rescue.Summary;
            if (Released && Rescue.Saved + Rescue.Dead < 4)
                text += "\n" + "Volunteers.Q3.Escort".Translate();
            return text;
        }
    }

    public override void QuestPartTick()
    {
        if (report != null) return;
        if (deployed && Site?.Map is Map map) Defense.Tick(map);
        if (GenTicks.TicksGame % 60 == 0) Refresh();
    }

    internal static bool ObjectivesMet(bool sent, bool released, int rescued, int dead) =>
        sent && released && rescued > 0 && rescued + dead == 4;

    internal void Refresh()
    {
        if (refreshing || report != null || quest?.State != QuestState.Ongoing) return;
        refreshing = true;
        try
        {
            if (deploymentFailed || Site?.Spawned != true || (deployed && !Site.HasMap))
            {
                Finish("LostSite");
                return;
            }
            if (!deployed || Site.Map is not Map map) return;
            Devices.Tick(map);
            Rescue.Observe(map, Released, Released && Defense.Secured(map));
            if (ObjectivesMet(Devices.Sent, Released, Rescue.Saved, Rescue.Dead)) Finish("Success");
            else if (Rescue.Failed) Finish("Lost");
        }
        finally { refreshing = false; }
    }

    internal void Simulate()
    {
        if (quest.State == QuestState.Ongoing && report == null) Finish("Simulated");
    }

    private void Finish(string outcome)
    {
        var system = VolunteerSystemComponent.GetOrCreate();
        if (system == null || Active != this || report != null) return;
        bool rescued = outcome == "Success";
        bool completed = rescued || outcome == "Simulated";
        Site location = Site?.HasMap == true ? Site : null;
        report = ("Volunteers.Q3." + outcome).Translate();
        if (deployed && outcome != "Simulated") report += "\n\n" + Rescue.Summary;
        if (completed) system.CompleteFortress(this);
        if (rescued)
        {
            system.Finale.Begin(Site.Map, Rescue.Saved);
            report += "\n\n" + "Volunteers.Q3.Unlocks".Translate();
        }
        Rescue.Finish(rescued);
        quest.End(completed ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        Find.LetterStack.ReceiveLetter(
            (completed ? "LetterQuestCompletedLabel" : "LetterQuestFailedLabel").Translate() + " · " + quest.name.CapitalizeFirst(),
            report, completed ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, location, quest: quest);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        FieldExpedition.RemoveUnvisited(Site);
        Site = null;
        Enemy = null;
        Defense = null;
        Devices = null;
        Rescue = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref Site, "fortress");
        Scribe_References.Look(ref Enemy, "garrisonFaction");
        Scribe_Deep.Look(ref Defense, "defense");
        Scribe_Deep.Look(ref Devices, "devices");
        Scribe_Deep.Look(ref Rescue, "prisoners");
        Scribe_Values.Look(ref deployed, "deployed");
        Scribe_Values.Look(ref deploymentFailed, "deploymentFailed");
        Scribe_Values.Look(ref report, "report");
    }
}
