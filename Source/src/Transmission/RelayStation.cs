using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

public sealed class Building_VolunRelay : Building
{
    internal QuestPart_VolunTransmission Part
    {
        get
        {
            var part = QuestPart_VolunTransmission.For(Map);
            return part?.Relay == this ? part : null;
        }
    }

    public override string GetInspectString()
    {
        var text = base.GetInspectString();
        var status = Part?.Inspect() ?? "Volun.Radio.Closed".Translate().ToString();
        return text.NullOrEmpty() ? status : text + "\n" + status;
    }

    public override void PostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        base.PostApplyDamage(dinfo, totalDamageDealt);
        if (Spawned && HitPoints <= MaxHitPoints / 2) Part?.NotifyOffline();
    }
}

public sealed class FloatMenuOptionProvider_VolunRelay : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    protected override bool RequiresManipulation => true;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Building_VolunRelay radio || radio.Part is not { } part) yield break;
        Pawn actor = context.FirstSelectedPawn;
        if (!actor.IsColonistPlayerControlled || actor.Map != radio.Map) yield break;

        string blocked = !actor.CanReach(radio, PathEndMode.Touch, Danger.Deadly) ? "NoPath".Translate().ToString()
            : !actor.CanReserve(radio) ? "Volun.Radio.Busy".Translate().ToString() : null;
        if (!part.Sending)
        {
            string reason = blocked;
            if (reason == null && !part.CanStart)
                reason = (!part.Operational ? "Volun.Radio.Offline" : "Volun.Radio.NoPath").Translate();
            yield return Option(false, reason);
        }
        if (radio.HitPoints < radio.MaxHitPoints) yield return Option(true, blocked);

        FloatMenuOption Option(bool repair, string reason)
        {
            var jobDef = DefDatabase<JobDef>.GetNamed(repair ? "Volun_RelayRepair" : "Volun_RelayStart");
            string label = repair ? "Volun.Radio.Repair".Translate()
                : "Volun.Radio.Start".Translate((part.Completed + 1).Named("N"));
            if (reason != null) return new FloatMenuOption(label + " (" + reason + ")", null);
            int segment = part.Completed + 1;
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                var job = JobMaker.MakeJob(jobDef, radio);
                job.count = segment;
                actor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.High), actor, radio);
        }
    }
}

public sealed class JobDriver_VolunRelay : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        bool repair = job.def.defName == "Volun_RelayRepair";
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !pawn.IsColonistPlayerControlled || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
            || TargetThingA is not Building_VolunRelay relay || relay.Part is not { } part ||
            (repair ? relay.HitPoints >= relay.MaxHitPoints : !part.CanStart || job.count != part.Completed + 1));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Wait(repair ? 600 : 180, TargetIndex.A)
            .WithProgressBarToilDelay(TargetIndex.A).FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (TargetThingA is not Building_VolunRelay radio || radio.Part is not { } part
                || !pawn.CanReachImmediate(radio, PathEndMode.Touch)) return;
            if (repair) part.Repair();
            else part.Start(job.count - 1);
        });
    }
}
