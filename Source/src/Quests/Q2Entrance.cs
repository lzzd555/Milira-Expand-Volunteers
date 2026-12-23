using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>两个端点在同一次子地图生成期间由原版 PocketMapExit.SpawnSetup 双向绑定。</summary>
public static class Q2Entrance
{
    public static void PlaceExit(Map map, IntVec3 cell)
    {
        GenSpawn.Spawn(ThingDef.Named("Volun_Q2Exit"), cell, map);
    }

    public static Q2Booth HiddenPanel(Map map)
    {
        foreach (var thing in map.listerThings.ThingsOfDef(ThingDef.Named("Volun_Q2Booth")))
            if (thing is Q2Booth { HasPanel: true } booth) return booth;
        foreach (var thing in map.listerThings.ThingsOfDef(ThingDef.Named("Volun_Q2Hinges")))
            if (thing is Q2Booth remains) return remains;
        return null;
    }
}

/// <summary>三座外观相同的木亭，只有东亭保存暗道标记。调查前没有可选中的传送门。</summary>
public sealed class Q2Booth : Building
{
    public bool HasPanel;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref HasPanel, "hasPanel");
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        // 被误射或拆除时，留在地基上的铰链仍然可以调查。整图卸载时不再生成物件。
        var map = Map;
        var cell = Position;
        bool leaveHinges = HasPanel && Spawned && (mode == DestroyMode.KillFinalize || mode == DestroyMode.Deconstruct);
        base.Destroy(mode);
        if (leaveHinges)
        {
            var remains = (Q2Booth)GenSpawn.Spawn(ThingDef.Named("Volun_Q2Hinges"), cell, map);
            remains.HasPanel = true;
        }
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn pawn)
    {
        foreach (var option in base.GetFloatMenuOptions(pawn)) yield return option;
        if (!Spawned || !pawn.IsColonistPlayerControlled || Q2Entrance.HiddenPanel(Map) is not Q2Booth panel) yield break;

        string label = "Volunteers.Q2.InspectRow".Translate();
        if (!pawn.CanReach(panel, PathEndMode.InteractionCell, Danger.Deadly))
        {
            yield return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
            yield break;
        }
        yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () => panel.Inspect(pawn)), pawn, panel);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var gizmo in base.GetGizmos()) yield return gizmo;
        if (!Spawned || Q2Entrance.HiddenPanel(Map) is not Q2Booth panel) yield break;
        var targets = TargetingParameters.ForColonist();
        targets.validator = t => t.Thing is Pawn p && p.IsColonistPlayerControlled && p.Map == panel.Map;
        yield return new Command_Target
        {
            icon = def.uiIcon,
            defaultLabel = "Volunteers.Q2.InspectRow".Translate(),
            defaultDesc = "Volunteers.Q2.InspectRowDesc".Translate(),
            targetingParams = targets,
            action = t => panel.Inspect(t.Pawn)
        };
    }

    private void Inspect(Pawn pawn)
    {
        if (!Spawned || pawn == null || !HasPanel || pawn.Map != Map) return;
        if (!pawn.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly))
        {
            Messages.Message("Volunteers.Q2.AccessBlocked".Translate(), this, MessageTypeDefOf.RejectInput, false);
            return;
        }
        var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("Volun_Q2InspectRow"), this);
        pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
    }

    public void OpenPassage()
    {
        if (!Spawned || !HasPanel) return;
        var map = Map;
        var part = QuestPart_VolunQ2.For(map);
        if (part == null) return;
        var cell = Position;
        var portal = (MapPortal)ThingMaker.MakeThing(ThingDef.Named("Volun_Q2Passage"));
        HasPanel = false;
        if (def.destroyable) Destroy();
        else DeSpawn();
        GenSpawn.Spawn(portal, cell, map);
        part.RevealEntrance(portal);
        Messages.Message("Volunteers.Q2.PassageFound".Translate(), portal, MessageTypeDefOf.PositiveEvent);
    }
}

public sealed class JobDriver_Q2InspectRow : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
        yield return Toils_General.Wait(300, TargetIndex.A)
            .WithProgressBarToilDelay(TargetIndex.A)
            .FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
        yield return Toils_General.Do(() => (TargetThingA as Q2Booth)?.OpenPassage());
    }
}

/// <summary>底板随调查掀开。首位队员通过后合拢，原生双向入口不变。</summary>
public sealed class Q2Passage : MapPortal
{
    public override Graphic Graphic => beenEntered ? ThingDef.Named("Volun_Q2Booth").graphic : base.Graphic;

    public override void OnEntered(Pawn pawn)
    {
        base.OnEntered(pawn);
        DirtyMapMesh(Map);
    }
}

public sealed class Q2ShelterExit : PocketMapExit
{
    public override IntVec3 GetDestinationLocation()
    {
        var preferred = entrance.Position + IntVec3.South;
        foreach (var c in GenRadial.RadialCellsAround(preferred, 4f, true))
            if (c.z < entrance.Position.z && c.InBounds(entrance.Map) && c.Standable(entrance.Map)
                && c.GetFirstPawn(entrance.Map) == null) return c;
        return preferred;
    }
}
