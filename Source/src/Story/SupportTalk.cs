using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

internal enum SupportTalkId { HumanTier1 = 1, HumanTier2 = 2, Orbital = 3 }

/// <summary>人类增援与轨道支援解锁后与灰雀（薇拉）的右键对话：提示、状态判定、存档标记与窗口启动。</summary>
internal static class SupportTalk
{
    internal static readonly SupportTalkId[] AllIds =
    {
        SupportTalkId.HumanTier1,
        SupportTalkId.HumanTier2,
        SupportTalkId.Orbital,
    };

    private static string FlagKey(SupportTalkId id) => "VeraSupportTalk_" + (int)id;

    internal static AbilityDef AbilityFor(SupportTalkId id) => id switch
    {
        SupportTalkId.HumanTier1 => VolunDefOf.Volun_Ability_CallVolunteers4,
        SupportTalkId.HumanTier2 => VolunDefOf.Volun_Ability_CallVolunteers8,
        SupportTalkId.Orbital => VolunDefOf.Volun_Ability_VolunteerOrbitalStrike,
        _ => null,
    };

    internal static string TitleKey(SupportTalkId id) => id switch
    {
        SupportTalkId.HumanTier1 => "Volunteers.Dialogue.VeraTier1Title",
        SupportTalkId.HumanTier2 => "Volunteers.Dialogue.VeraTier2Title",
        _ => "Volunteers.Dialogue.VeraOrbitalTitle",
    };

    private static bool IsUnlocked(SupportTalkId id)
    {
        VolunteerSystemComponent system = VolunteerSystemComponent.GetOrCreate();
        return id switch
        {
            SupportTalkId.HumanTier1 => system?.GeneralAbilityTier >= 1,
            SupportTalkId.HumanTier2 => system?.GeneralAbilityTier >= 2,
            SupportTalkId.Orbital => system?.OrbitalSupportUnlocked == true,
            _ => false,
        };
    }

    internal static bool IsPending(SupportTalkId id) =>
        IsUnlocked(id) && VolunteersStoryComponent.GetOrCreate()?.GetFlag(FlagKey(id)) == 0;

    internal static bool TryGetRecruitedVera(out Pawn vera)
    {
        vera = null;
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || !story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out vera))
        {
            return false;
        }
        return vera is { Dead: false, Destroyed: false } && vera.Faction == Faction.OfPlayer;
    }

    internal static bool IsVeraTarget(Pawn pawn) =>
        pawn?.Spawned == true && TryGetRecruitedVera(out Pawn vera) && vera == pawn;

    internal static bool CanChat(Pawn vera) =>
        vera is { Dead: false, Destroyed: false, Downed: false }
        && vera.health.capacities.CanBeAwake
        && !vera.InMentalState;

    internal static bool TryNotifyUnlocked(SupportTalkId id)
    {
        if (!IsPending(id)
            || !TryGetRecruitedVera(out Pawn vera)
            || AbilityFor(id) is not { } ability)
        {
            return false;
        }
        Messages.Message(
            "Volunteers.SupportTalk.UnlockedHint".Translate(ability.LabelCap.Named("ABILITY")),
            vera.Spawned ? new LookTargets(vera) : LookTargets.Invalid,
            MessageTypeDefOf.PositiveEvent);
        return true;
    }

    internal static void Open(SupportTalkId id, Pawn speaker, Pawn vera)
    {
        if (!IsPending(id) || Dialog_VolunteerDialogue.Busy || speaker == null || vera == null)
        {
            return;
        }
        DialogueLine first = VolunteerConversations.SupportTalk(id);
        Find.WindowStack.Add(new Dialog_VolunteerDialogue(
            TitleKey(id).Translate(),
            first,
            voice => voice switch
            {
                DialogueVoice.Player => speaker,
                // 旁白描述灰雀，保持她的肖像在旁白句中不消失。
                DialogueVoice.Vera or DialogueVoice.Narrator => vera,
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
        foreach (SupportTalkId id in AllIds)
        {
            story.SetFlag(FlagKey(id), 0);
        }
    }
}

/// <summary>选中其他殖民者右键已入队的灰雀时，为尚未聊过的已解锁支援线提供交谈选项。</summary>
public sealed class FloatMenuOptionProvider_SupportTalk : FloatMenuOptionProvider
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
            || !SupportTalk.IsVeraTarget(clickedPawn))
        {
            yield break;
        }

        foreach (SupportTalkId id in SupportTalk.AllIds)
        {
            if (!SupportTalk.IsPending(id))
            {
                continue;
            }
            AbilityDef ability = SupportTalk.AbilityFor(id);
            if (ability == null)
            {
                continue;
            }
            string label = "Volunteers.SupportTalk.Option".Translate(ability.LabelCap.Named("ABILITY"));
            if (!SupportTalk.CanChat(clickedPawn))
            {
                yield return new FloatMenuOption(label + " (" + "Volunteers.SupportTalk.Unavailable".Translate() + ")", null);
            }
            else if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
            }
            else
            {
                SupportTalkId talkId = id;
                yield return FloatMenuUtility.DecoratePrioritizedTask(
                    new FloatMenuOption(label, () =>
                    {
                        Job job = JobMaker.MakeJob(VolunDefOf.Volun_SupportTalk, clickedPawn);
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

public sealed class JobDriver_SupportTalk : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            Pawn vera = TargetA.Pawn;
            var id = (SupportTalkId)job.count;
            bool close = vera != null && (pawn.CanReachImmediate(vera, PathEndMode.Touch)
                || pawn.Position.InHorDistOf(vera.Position, 2.5f));
            if (pawn.IsColonistPlayerControlled
                && pawn != vera
                && SupportTalk.IsVeraTarget(vera)
                && SupportTalk.CanChat(vera)
                && close
                && SupportTalk.IsPending(id))
            {
                SupportTalk.Open(id, pawn, vera);
            }
        });
    }
}
