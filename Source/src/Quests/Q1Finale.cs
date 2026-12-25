using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>实际入队由接头处理。Q1 任务结算后再交图、选将军，窗口中断时按阶段恢复。</summary>
public static class Q1Finale
{
    internal static void TryShow(VolunteersStoryComponent story)
    {
        if (story.GetFlag(StoryFlags.Q1Stage) != 3 || story.GetFlag(StoryFlags.Q1Closed) != 0
            || Dialog_VolunteerDialogue.Busy) return;

        story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out var gunner);
        story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var researcher);
        if ((gunner == null || gunner.Dead) && (researcher == null || researcher.Dead))
        {
            OnAllDead(story);
            return;
        }

        var speaker = Q1Rescue.Speaker(story);
        var outcome = (RescueOutcome)story.GetFlag(StoryFlags.Q1Outcome);
        bool radio = !Q1Rescue.CanSpeak(gunner) || !Q1Rescue.CanSpeak(researcher)
            || (speaker == null && outcome == RescueOutcome.ClearedBeforeContact);
        bool delivered = VolunDefOf.Volun_Tech_Locked?.IsFinished == true;
        bool escort = story.TryGetRegisteredNpc(Q1Guard.ScrapTag, out var scrap) && !scrap.Dead;
        var first = VolunteerConversations.Rescue(outcome, radio, delivered, DeliverPlans, escort);
        string titleKey = outcome == RescueOutcome.Evacuated ? "Volunteers.Q1.EvacuatedTitle" : "Volunteers.Q1.DialogTitle";
        Find.WindowStack.Add(new Dialog_VolunteerDialogue(titleKey.Translate(), first,
            voice => voice switch
            {
                DialogueVoice.Vera => gunner,
                DialogueVoice.Otto => researcher,
                DialogueVoice.Player => speaker,
                _ => null
            }, window => OpenChooseLeader(story, window)));
    }

    private static void DeliverPlans()
    {
        var locked = VolunDefOf.Volun_Tech_Locked;
        if (locked == null || locked.IsFinished) return;
        Find.ResearchManager.FinishProject(locked, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
        Messages.Message("Volunteers.Q1.BlueprintUnlocked".Translate(), MessageTypeDefOf.PositiveEvent, false);
    }

    private static void OpenChooseLeader(VolunteersStoryComponent story, Dialog_VolunteerDialogue window)
    {
        List<Pawn> candidates = GeneralProgress.Candidates();
        if (candidates.Count == 0)
        {
            // 研究图已交付，无候选人时保留在指挥部补任的入口。
            Complete(null);
            return;
        }
        // 保留底层剧情窗口。「再想想」或 Esc 关闭选人列表后仍可继续。
        Find.WindowStack.Add(new Dialog_ChooseLeader(candidates, Complete));

        void Complete(Pawn leader)
        {
            if (story.GetFlag(StoryFlags.Q1Closed) != 0) return;
            if (leader != null) GeneralProgress.Appoint(leader);
            story.SetFlag(StoryFlags.Q1Closed, 1);
            window.Close();
            string intro = leader != null
                ? "Volunteers.Q1.GuideText".Translate(leader.LabelShortCap.Named("LEADER"))
                : "Volunteers.Q1.GuideVacant".Translate();
            var guide = "Volunteers.Q1.GuideBuild".Translate(VolunteerSystemComponent.Tier1Points.Named("TARGET"));
            Find.LetterStack.ReceiveLetter("Volunteers.Q1.GuideTitle".Translate(),
                intro + "\n\n" + guide, LetterDefOf.PositiveEvent, leader == null ? null : new LookTargets(leader));
        }
    }

    /// <summary>Q1 接头和 Q2 出舱共用的转派系入口，保留已有受控机兵。</summary>
    public static void RecruitToPlayer(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.Faction == Faction.OfPlayer)
        {
            return;
        }
        if (pawn.mechanitor != null)
        {
            foreach (Pawn mech in pawn.mechanitor.ControlledPawns.ToList())
            {
                if (mech != null && !mech.Dead && mech.Faction != Faction.OfPlayer)
                {
                    mech.SetFaction(Faction.OfPlayer);
                }
            }
        }
        pawn.SetFaction(Faction.OfPlayer);
    }

    /// <summary>双亡时不发放研究图或任命将军。</summary>
    private static void OnAllDead(VolunteersStoryComponent story)
    {
        story.SetFlag(StoryFlags.Q1Closed, 1);
        Letter letter = LetterMaker.MakeLetter(
            "Volunteers.Q1.DeadTitle".Translate(),
            "Volunteers.Q1.DeadText".Translate(),
            LetterDefOf.NegativeEvent);
        Find.LetterStack.ReceiveLetter(letter);
    }
}
