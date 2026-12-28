using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

internal enum ScrapTechTalkId { Scrap1 = 1, Scrap2 = 2, Scrap3 = 3, Scrap4 = 4, Scrap5 = 5 }

/// <summary>废品科技解锁后与扳手（奥托）的右键闲谈：提示、状态判定、存档标记与对话启动。</summary>
internal static class ScrapTechTalk
{
    internal static readonly ScrapTechTalkId[] AllIds =
    {
        ScrapTechTalkId.Scrap1,
        ScrapTechTalkId.Scrap2,
        ScrapTechTalkId.Scrap3,
        ScrapTechTalkId.Scrap4,
        ScrapTechTalkId.Scrap5,
    };

    private static string FlagKey(ScrapTechTalkId id) => "ScrapTalk_" + (int)id;

    internal static ResearchProjectDef ProjectFor(ScrapTechTalkId id) => id switch
    {
        ScrapTechTalkId.Scrap1 => VolunDefOf.Volun_Tech_Scrap1,
        ScrapTechTalkId.Scrap2 => VolunDefOf.Volun_Tech_Scrap2,
        ScrapTechTalkId.Scrap3 => VolunDefOf.Volun_Tech_Scrap3,
        ScrapTechTalkId.Scrap4 => VolunDefOf.Volun_Tech_Scrap4,
        ScrapTechTalkId.Scrap5 => VolunDefOf.Volun_Tech_Scrap5,
        _ => null,
    };

    internal static bool TryFromProject(ResearchProjectDef project, out ScrapTechTalkId id)
    {
        if (project != null)
        {
            foreach (ScrapTechTalkId candidate in AllIds)
            {
                if (ProjectFor(candidate) == project)
                {
                    id = candidate;
                    return true;
                }
            }
        }
        id = default;
        return false;
    }

    internal static string TitleKey(ScrapTechTalkId id) => "Volunteers.Dialogue.Scrap" + (int)id + "Title";

    internal static bool TryGetRecruitedWrench(out Pawn wrench)
    {
        wrench = null;
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || !story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out wrench))
        {
            return false;
        }
        return wrench is { Dead: false, Destroyed: false } && wrench.Faction == Faction.OfPlayer;
    }

    internal static bool IsWrenchTarget(Pawn pawn) =>
        pawn?.Spawned == true && TryGetRecruitedWrench(out Pawn wrench) && wrench == pawn;

    internal static bool CanChat(Pawn wrench) =>
        wrench is { Dead: false, Destroyed: false, Downed: false }
        && wrench.health.capacities.CanBeAwake
        && !wrench.InMentalState;

    internal static bool IsPending(ScrapTechTalkId id) =>
        ProjectFor(id)?.IsFinished == true
        && VolunteersStoryComponent.GetOrCreate()?.GetFlag(FlagKey(id)) == 0;

    internal static bool TryNotifyUnlocked(ResearchProjectDef project)
    {
        if (!TryFromProject(project, out ScrapTechTalkId id)
            || !IsPending(id)
            || !TryGetRecruitedWrench(out Pawn wrench))
        {
            return false;
        }
        Messages.Message(
            "Volunteers.TechTalk.UnlockedHint".Translate(project.LabelCap.Named("TECH")),
            wrench.Spawned ? new LookTargets(wrench) : LookTargets.Invalid,
            MessageTypeDefOf.PositiveEvent);
        return true;
    }

    internal static void Open(ScrapTechTalkId id, Pawn speaker, Pawn wrench)
    {
        if (!IsPending(id) || Dialog_VolunteerDialogue.Busy || speaker == null || wrench == null)
        {
            return;
        }
        DialogueLine first = VolunteerConversations.ScrapTech(id);
        Find.WindowStack.Add(new Dialog_VolunteerDialogue(
            TitleKey(id).Translate(),
            first,
            voice => voice switch
            {
                DialogueVoice.Player => speaker,
                // 旁白描述工坊里的奥托，保持扳手肖像在 Scrap5 的旁白段也继续显示。
                DialogueVoice.Otto or DialogueVoice.Narrator => wrench,
                _ => null,
            },
            window =>
            {
                VolunteersStoryComponent.GetOrCreate()?.SetFlag(FlagKey(id), 1);
                window.Close();
            }));
    }

    internal static void ResetFlags()
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null)
        {
            return;
        }
        foreach (ScrapTechTalkId id in AllIds)
        {
            story.SetFlag(FlagKey(id), 0);
        }
    }
}

/// <summary>选中其他殖民者右键已入队的扳手时，为尚未聊过的已解锁废品科技提供交谈选项。</summary>
public sealed class FloatMenuOptionProvider_ScrapTechTalk : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    protected override bool CanSelfTarget => false;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn actor = context.FirstSelectedPawn;
        if (actor?.IsColonistPlayerControlled != true
            || actor == clickedPawn
            || clickedPawn == null
            || actor.Map != clickedPawn.Map
            || !ScrapTechTalk.IsWrenchTarget(clickedPawn))
        {
            yield break;
        }

        foreach (ScrapTechTalkId id in ScrapTechTalk.AllIds)
        {
            if (!ScrapTechTalk.IsPending(id))
            {
                continue;
            }
            ResearchProjectDef project = ScrapTechTalk.ProjectFor(id);
            string label = "Volunteers.TechTalk.Option".Translate(project.LabelCap.Named("TECH"));
            if (!ScrapTechTalk.CanChat(clickedPawn))
            {
                yield return new FloatMenuOption(label + " (" + "Volunteers.Q1.Unavailable".Translate() + ")", null);
            }
            else if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
            }
            else
            {
                ScrapTechTalkId talkId = id;
                yield return FloatMenuUtility.DecoratePrioritizedTask(
                    new FloatMenuOption(label, () =>
                    {
                        Job job = JobMaker.MakeJob(VolunDefOf.Volun_ScrapTechTalk, clickedPawn);
                        job.count = (int)talkId;
                        job.playerForced = true;
                        actor.jobs.TryTakeOrderedJob(job, actor.Drafted ? JobTag.DraftedOrder : JobTag.Misc);
                    }, MenuOptionPriority.InitiateSocial, null, clickedPawn),
                    actor,
                    clickedPawn);
            }
        }
    }
}

public sealed class JobDriver_ScrapTechTalk : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            Pawn wrench = TargetA.Pawn;
            var id = (ScrapTechTalkId)job.count;
            bool close = wrench != null && (pawn.CanReachImmediate(wrench, PathEndMode.Touch)
                || pawn.Position.InHorDistOf(wrench.Position, 2.5f));
            if (pawn.IsColonistPlayerControlled
                && pawn != wrench
                && ScrapTechTalk.IsWrenchTarget(wrench)
                && ScrapTechTalk.CanChat(wrench)
                && close
                && ScrapTechTalk.IsPending(id))
            {
                ScrapTechTalk.Open(id, pawn, wrench);
            }
        });
    }
}
