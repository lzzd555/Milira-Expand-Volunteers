using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>工作量保存在本次任务里。更换操作者、设施损毁、先做另一处均不清零。</summary>
public sealed class FortressDevices : IExposable
{
    internal sealed class Station(bool prison)
    {
        internal Building_FortressDevice Building;
        internal bool Visible, Done;
        internal int Ticks;
        internal bool IsPrison => prison;

        internal void Expose(string prefix)
        {
            Scribe_References.Look(ref Building, prefix + "Device");
            Scribe_Values.Look(ref Visible, prefix + "Discovered");
            Scribe_Values.Look(ref Done, prefix + "Completed");
            Scribe_Values.Look(ref Ticks, prefix + "Work");
        }

        internal bool Place(Map map, bool wreck)
        {
            if (Done || Building?.Spawned == true) return true;
            var def = ThingDef.Named(prison
                ? (wreck ? "Volun_Q3Lock" : "Volun_Q3PrisonConsole")
                : (wreck ? "Volun_Q3Storage" : "Volun_Q3ArchiveConsole"));
            var center = map.Center;
            var origin = center + (prison ? new IntVec3(-9, 0, 5) : new IntVec3(9, 0, -8));
            // 原格被占时只在本室找替代点，不跨过牢房隔墙，也不挤走伤员。
            bool InRoom(IntVec3 pos)
            {
                var delta = pos - center;
                return prison ? delta.x is >= -14 and <= -4 && delta.z is >= 3 and <= 8
                    : delta.x is >= 4 and <= 14 && delta.z is >= -13 and <= -3;
            }
            foreach (var cell in GenRadial.RadialCellsAround(origin, 8f, true))
            {
                if (!cell.InBounds(map) || !InRoom(cell) || !InRoom(cell + def.interactionCellOffset)
                    || cell.GetFirstPawn(map) != null) continue;
                if (!GenSpawn.TrySpawn(def, cell, map, Rot4.North, out var thing,
                    WipeMode.VanishOrMoveAside, canWipeEdifices: false)) continue;
                if (thing is not Building_FortressDevice { Spawned: true } placed) continue;
                Building = placed;
                return true;
            }
            return false;
        }

        internal void Update(Map map)
        {
            if (Done) return;
            if (Building?.Spawned != true)
            {
                if (!Place(map, true)) return;
                if (Visible && !Building.Position.Fogged(map))
                    Messages.Message("Volun.Q3.RecoveredDevice".Translate(Building.LabelCap.Named("DEVICE")),
                        Building, MessageTypeDefOf.NeutralEvent, false);
            }
            if (Visible || Building.Position.Fogged(map)) return;
            Visible = true;
            Messages.Message((prison ? "Volun.Q3.FoundPrison" : "Volun.Q3.FoundArchive").Translate(),
                Building, MessageTypeDefOf.NeutralEvent, false);
        }
    }

    private readonly Station prison = new(true), archive = new(false);
    private bool cellsSeen;
    internal bool Released => prison.Done;
    internal bool Sent => archive.Done;
    internal bool PrisonVisible => cellsSeen;
    internal bool ArchiveVisible => archive.Visible;
    internal IEnumerable<GlobalTargetInfo> Targets
    {
        get
        {
            if (prison.Visible && !Released && prison.Building?.Spawned == true) yield return prison.Building;
            if (ArchiveVisible && !Sent && archive.Building?.Spawned == true) yield return archive.Building;
        }
    }

    internal bool Build(Map map) => prison.Place(map, false) && archive.Place(map, false);

    internal void Tick(Map map)
    {
        prison.Update(map);
        archive.Update(map);
        // 押送台在看守区。由北侧破墙可先看见床位，由南侧进门则先看见控制台。
        if (!cellsSeen)
            for (int x = -13; x <= -4; x += 3)
                if (!(map.Center + new IntVec3(x, 0, 12)).Fogged(map))
                {
                    cellsSeen = true;
                    if (!prison.Visible)
                        Messages.Message("Volun.Q3.FoundCells".Translate(), new TargetInfo(map.Center + new IntVec3(x, 0, 12), map),
                            MessageTypeDefOf.NeutralEvent, false);
                    break;
                }
    }

    public void ExposeData()
    {
        prison.Expose("prison");
        archive.Expose("archive");
        Scribe_Values.Look(ref cellsSeen, "cellsSeen");
    }

    internal Station Find(Building_FortressDevice device)
    {
        if (device?.Spawned != true) return null;
        return device == prison.Building ? prison : device == archive.Building ? archive : null;
    }

    private bool Shortcut(Station target) => target.IsPrison ? Sent : Released;
    private int Required(Station target) => target.IsPrison ? (Sent ? 120 : 480) : (Released ? 360 : 720);
    internal float Progress(Station target) => Math.Min(1f, (float)target.Ticks / Required(target));

    internal string ActionLabel(Station target)
    {
        var action = target.IsPrison ? (Sent ? "Volun.Q3.UsePass" : "Volun.Q3.Release")
            : (Released ? "Volun.Q3.UseIndex" : "Volun.Q3.Send");
        int remaining = Required(target) - target.Ticks;
        if (remaining <= 0) return "Volun.Q3.Confirm".Translate(action.Translate().Named("ACTION"));
        return "Volun.Q3.WorkTime".Translate(action.Translate().Named("ACTION"), ((remaining + 59) / 60).Named("SECONDS"));
    }

    internal string Status(Station target)
    {
        if (target.Done) return (target.IsPrison ? "Volun.Q3.Released" : "Volun.Q3.Sent").Translate();
        if (!target.Visible && !Shortcut(target)) return "Volun.Q3.Undiscovered".Translate();
        string status = ActionLabel(target);
        if (!target.Visible) return "Volun.Q3.FindFirst".Translate(status.Named("WORK"));
        if (target.Ticks == 0) return status;
        return "Volun.Q3.Progress".Translate(status.Named("WORK"), ((int)(100 * Progress(target))).Named("PERCENT"));
    }

    internal string Summary => "Volun.Q3.Devices".Translate(Status(prison).Named("PRISON"), Status(archive).Named("ARCHIVE"));

    internal bool Work(Station target)
    {
        // 缩短工时只改变阈值。即使另一处已积攒足够进度，也须有人在操作格确认。
        if (target.Done) return false;
        target.Visible = true;
        if (++target.Ticks < Required(target)) return false;
        target.Done = true;
        return true;
    }

    internal void NotifyCompleted(Station target)
    {
        string key = target.IsPrison
            ? (Sent ? "Volun.Q3.ReleaseLast" : "Volun.Q3.GotIndex")
            : (Released ? "Volun.Q3.SendLast" : "Volun.Q3.GotPass");
        Messages.Message(key.Translate(), target.Building, MessageTypeDefOf.PositiveEvent, false);
    }
}

public sealed class Building_FortressDevice : Building
{
    internal static bool Eligible(Pawn pawn) => pawn.IsColonistPlayerControlled && pawn.IsFreeColonist
        && !pawn.IsQuestLodger() && !pawn.Downed && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn pawn)
    {
        foreach (var option in base.GetFloatMenuOptions(pawn)) yield return option;
        if (!Spawned || pawn.Map != Map || !pawn.IsColonistPlayerControlled || Position.Fogged(Map)) yield break;
        var devices = QuestPart_VolunQ3.For(Map)?.Devices;
        var station = devices?.Find(this);
        if (station == null || station.Done) yield break;
        string action = devices.ActionLabel(station);
        string reason = !Eligible(pawn) ? "Volun.Q3.NeedOperator"
            : !pawn.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly) ? "NoPath"
            : !pawn.CanReserve(this) ? "Volun.Q3.InUse" : null;
        if (reason != null)
        {
            yield return new FloatMenuOption(action + " (" + reason.Translate() + ")", null);
            yield break;
        }
        yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(action, () =>
        {
            if (!Spawned || pawn.Map != Map || !Eligible(pawn) || station.Done
                || QuestPart_VolunQ3.For(Map)?.Devices?.Find(this) != station
                || !pawn.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly)) return;
            var def = DefDatabase<JobDef>.GetNamed(station.IsPrison ? "Volun_Q3Release" : "Volun_Q3Send");
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(def, this), JobTag.Misc);
        }), pawn, this);
    }

    public override string GetInspectString()
    {
        var text = base.GetInspectString();
        var devices = Spawned ? QuestPart_VolunQ3.For(Map)?.Devices : null;
        var station = devices?.Find(this);
        return station == null ? text : (text + "\n" + devices.Status(station)).Trim();
    }
}

public sealed class JobDriver_FortressDevice : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.CanReserve(job.targetA) && pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        // 读档 SetupToils 期间地图和任务引用可能尚未恢复，执行时才解析。
        var device = TargetThingA as Building_FortressDevice;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !Building_FortressDevice.Eligible(pawn) || device?.Map != pawn.Map
            || QuestPart_VolunQ3.For(pawn.Map)?.Devices?.Find(device) is not { Done: false });
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
        var work = ToilMaker.MakeToil();
        work.defaultCompleteMode = ToilCompleteMode.Never;
        work.initAction = () => pawn.pather.StopDead();
        work.handlingFacing = true;
        work.tickAction = () =>
        {
            var part = QuestPart_VolunQ3.For(pawn.Map);
            var station = part?.Devices?.Find(device);
            if (station == null || pawn.Position != device.InteractionCell)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }
            pawn.rotationTracker.FaceTarget(device);
            if (!part.Devices.Work(station)) return;
            part.Devices.NotifyCompleted(station);
            part.Refresh();
            ReadyForNextToil();
        };
        yield return work.WithProgressBar(TargetIndex.A, () =>
        {
            var devices = QuestPart_VolunQ3.For(pawn.Map)?.Devices;
            return devices?.Find(device) is { } target ? devices.Progress(target) : 0f;
        });
    }
}
