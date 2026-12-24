using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>由原版 FloatMenuMakerMap 发现，仅为本次任务中登记的扳手提供右键指令。</summary>
public sealed class FloatMenuOptionProvider_Q1Contact : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn actor = context.FirstSelectedPawn;
        if (actor?.IsColonistPlayerControlled != true || clickedPawn.Map?.Parent is not Site site
            || site.MainSitePartDef != VolunDefOf.Volun_RaidSite || actor.Map != clickedPawn.Map
            || !Q1Rescue.IsContactTarget(clickedPawn)) return null;

        string label = "Volunteers.Q1.Talk".Translate();
        if (!Q1Rescue.CanSpeak(clickedPawn))
            return new FloatMenuOption(label + " (" + "Volunteers.Q1.Unavailable".Translate() + ")", null);
        if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);

        return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
        {
            var job = JobMaker.MakeJob(VolunDefOf.Volun_Q1Contact, clickedPawn);
            job.playerForced = true;
            actor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial, null, clickedPawn), actor, clickedPawn);
    }
}

public sealed class JobDriver_Q1Contact : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            Pawn wrench = TargetA.Pawn;
            if (pawn.IsColonistPlayerControlled && Q1Rescue.CanSpeak(wrench)
                && Q1Rescue.IsContactTarget(wrench) && pawn.CanReachImmediate(wrench, PathEndMode.Touch))
                Q1Rescue.ActivePart()?.Contact(pawn);
        });
    }
}
