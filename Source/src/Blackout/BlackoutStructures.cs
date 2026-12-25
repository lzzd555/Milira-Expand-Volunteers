using System.Collections.Generic;
using AncotLibrary;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

public sealed class Building_BlackoutTower : Building
{
    internal string Wing;
    private List<Building_BlackoutGun> guns = new();
    internal void Connect(Building_BlackoutGun gun) => guns.Add(gun);

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        var site = Spawned ? QuestPart_VolunBlackout.For(Map) : null;
        base.Destroy(mode);
        if (!Destroyed) return;
        foreach (var gun in guns)
            if (gun != null && !gun.Destroyed) gun.ShutDown();
        site?.TowerDestroyed(this);
    }

    public override string GetInspectString() =>
        (base.GetInspectString() + "\n" + "Volun.Blackout.Power".Translate(
            Wing.Named("WING"), guns.FindAll(g => g?.Spawned == true).Count.Named("COUNT"))).Trim();

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref Wing, "wing");
        Scribe_Collections.Look(ref guns, "linkedGuns", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit) guns ??= new();
    }
}

/// <summary>只给本次场景实例使用这个子类，保留原模组炮塔 Def、炮管、弹药和损伤组件。</summary>
public sealed class Building_BlackoutGun : Building_SpinTurretGun
{
    private bool offline;
    private string wing;

    internal static Building_BlackoutGun Make(ThingDef def, Building_BlackoutTower tower)
    {
        // 两种原型均非材质建筑。与 ThingMaker 相同的初始化顺序，存档由 Scribe_Deep 记录实际类。
        var gun = new Building_BlackoutGun { def = def, wing = tower.Wing };
        gun.PostMake();
        gun.PostPostMake();
        tower.Connect(gun);
        return gun;
    }

    internal void ShutDown()
    {
        offline = true;
        // Ancot 的 Active 是非虚属性。使用其电池耗尽条件，仍让原有受损引信与其他组件正常计时。
        powerCellComp = new CompMechPowerCell { parent = this, depleted = true };
        burstWarmupTicksLeft = 0;
        currentTargetInt = LocalTargetInfo.Invalid;
        forcedTarget = LocalTargetInfo.Invalid;
        if (gun != null) AttackVerb?.Reset();
    }

    public override bool IsEverThreat => !offline && base.IsEverThreat;
    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (offline) ShutDown();
    }

    public override string GetInspectString() => (base.GetInspectString() + "\n" +
        (offline ? "Volun.Blackout.Offline" : "Volun.Blackout.Linked").Translate(wing.Named("WING"))).Trim();

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref offline, "offline");
        Scribe_Values.Look(ref wing, "wing");
    }
}

public sealed class Building_BlackoutTerminal : Building
{
    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
    {
        foreach (var option in base.GetFloatMenuOptions(selPawn)) yield return option;
        if (!selPawn.IsColonistPlayerControlled || selPawn.Map != Map) yield break;
        var task = QuestPart_VolunBlackout.For(Map);
        if (task?.Terminal != this) yield break;
        string label = "Volun.Blackout.Copy".Translate();
        if (!task.CanCopy || !selPawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
            || !selPawn.CanReach(this, PathEndMode.Touch, Danger.Deadly))
        {
            string reason = task.Copied ? "Volun.Blackout.Copied" :
                !selPawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) ? "Volun.Blackout.NoHands" :
                !task.CanCopy ? "Volun.Blackout.LostData" : "NoPath";
            yield return new FloatMenuOption(label + " (" + reason.Translate() + ")", null);
            yield break;
        }
        yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
        {
            if (task.CanCopy)
                selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("Volun_CopyIntel"), this),
                    JobTag.Misc);
        }), selPawn, this);
    }
}

public sealed class JobDriver_CopyBlackoutIntel : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var terminal = (Building_BlackoutTerminal)TargetA.Thing;
        // 读档时 SetupToils 早于地图重建，第一次实际执行时再找所属任务。
        QuestPart_VolunBlackout task = null;
        QuestPart_VolunBlackout Resolve() => task ??= QuestPart_VolunBlackout.For(pawn.Map);
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => Resolve()?.CanCopy != true || task.Terminal != terminal || !pawn.IsColonistPlayerControlled
            || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Wait(600, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A)
            .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() => Resolve()?.Copy(terminal));
    }
}
