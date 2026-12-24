using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>纯世界地点。任务持有工时、奖励与截止时刻，地点仅提供到达和操作入口。</summary>
public sealed class VolunDispatchSite : WorldObject
{
    internal VolunteerMissionDef Mission;
    public override string Label => Mission != null ? DispatchText.Place(Mission) : base.Label;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref Mission, "mission");
    }

    public override string GetInspectString()
    {
        var detail = base.GetInspectString();
        var status = QuestPart_VolunDispatch.For(this)?.Status;
        return status.NullOrEmpty() ? detail : detail.NullOrEmpty() ? status : detail + "\n" + status;
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
    {
        foreach (var option in base.GetFloatMenuOptions(caravan)) yield return option;
        if (!caravan.IsPlayerControlled) yield break;
        if (caravan.Tile == Tile)
        {
            if (QuestPart_VolunDispatch.For(this) is { Working: false, TooLate: false })
                yield return new FloatMenuOption("Volun.Work.Begin".Translate(), () => Open(caravan));
            yield break;
        }
        foreach (var option in CaravanArrivalActionUtility.GetFloatMenuOptions(
            () => Spawned && caravan.CanReach(Tile), () => new CaravanArrivalAction_VolunWork(this),
            "Volun.Work.Visit".Translate(Label.Named("SITE")), caravan, Tile, this))
            yield return option;
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var gizmo in base.GetGizmos()) yield return gizmo;
        var part = QuestPart_VolunDispatch.For(this);
        if (part == null) yield break;
        if (!part.Working && !part.TooLate)
            yield return new Command_Action
            {
                defaultLabel = "Volun.Work.Send".Translate(),
                defaultDesc = "Volun.Work.SendDesc".Translate(),
                icon = FormCaravanComp.FormCaravanCommand,
                action = () => DispatchWorld.ChooseBase(this)
            };
        if (part.Working || Find.WorldObjects.PlayerControlledCaravanAt(Tile) != null)
            yield return WorkCommand(part, null);
    }

    public override IEnumerable<Gizmo> GetCaravanGizmos(Caravan caravan)
    {
        foreach (var gizmo in base.GetCaravanGizmos(caravan)) yield return gizmo;
        var part = QuestPart_VolunDispatch.For(this);
        if (part != null && caravan.IsPlayerControlled && caravan.Tile == Tile)
            yield return WorkCommand(part, caravan);
    }

    private Command_Action WorkCommand(QuestPart_VolunDispatch part, Caravan caravan)
    {
        if (part.Working)
            return new Command_Action
            {
                defaultLabel = "Volun.Work.Stop".Translate(),
                defaultDesc = "Volun.Work.StopDesc".Translate(),
                icon = TexCommand.ClearPrioritizedWork,
                action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "Volun.Work.StopConfirm".Translate(), () =>
                    {
                        if (Spawned && part.Working) part.StopWork();
                    }))
            };
        var command = new Command_Action
        {
            defaultLabel = "Volun.Work.Begin".Translate(),
            defaultDesc = "Volun.Work.BeginDesc".Translate(Label.Named("SITE")),
            icon = VolunTextures.OpenHQ,
            action = () => Open(caravan)
        };
        if (part.TooLate) command.Disable("Volun.Dispatch.TooLate".Translate());
        return command;
    }

    private void Open(Caravan caravan)
    {
        if (!Spawned) return;
        if (caravan == null)
        {
            var choices = new List<Caravan>();
            Find.WorldObjects.GetPlayerControlledCaravansAt(Tile, choices);
            if (choices.Count > 1)
            {
                var menu = new List<FloatMenuOption>();
                foreach (var choice in choices)
                    menu.Add(new FloatMenuOption(choice.LabelCap, () => Open(choice)));
                Find.WindowStack.Add(new FloatMenu(menu));
                return;
            }
            if (choices.Count == 0) return;
            caravan = choices[0];
        }
        if (caravan.Spawned && caravan.Tile == Tile && caravan.IsPlayerControlled)
            QuestPart_VolunDispatch.For(this)?.OpenWork(caravan);
    }
}

public sealed class CaravanArrivalAction_VolunWork : CaravanArrivalAction
{
    internal VolunDispatchSite Site;
    public CaravanArrivalAction_VolunWork() { }
    internal CaravanArrivalAction_VolunWork(VolunDispatchSite site) => Site = site;

    public override string Label => "Volun.Work.Visit".Translate(Site?.Label.Named("SITE") ?? "".Named("SITE"));
    public override string ReportString => Label;

    public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
        => Site?.Spawned == true && destinationTile == Site.Tile;

    public override void Arrived(Caravan caravan)
    {
        Messages.Message("Volun.Work.Arrived".Translate(caravan.LabelCap.Named("TEAM"), Site.Label.Named("SITE")),
            caravan, MessageTypeDefOf.TaskCompletion);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref Site, "site");
    }
}
