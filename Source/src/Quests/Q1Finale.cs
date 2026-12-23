using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 收尾演出（PLAN §2.1/§2.5）：击退或撤离 → 答谢对话树（Dialog_NodeTree，不落存档）
/// → 选领袖（Dialog_ChooseLeader，动态列殖民者）→ 将军 hediff + LeaderPawnId flag
/// → 奥托交付研究图（FinishProject 完成 Volun_Tech_Locked，连带解锁 Base 可研究）→ 幸存者入队 → 指引信。
/// 进度一律走 storyFlags（Q1Stage/Q1Closed/LeaderPawnId），对话中途存读档安全。
/// 死亡分支：双亡 → 失败信 + 任务 Fail（简化处理，注释见 OnAllDead）。
/// </summary>
public static class Q1Finale
{
    public static void Start(Pawn gunner, Pawn researcher, bool evacuated = false)
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || story.GetFlag(StoryFlags.Q1Closed) != 0)
        {
            return;
        }

        bool gunnerAlive = gunner != null && !gunner.Dead;
        bool researcherAlive = researcher != null && !researcher.Dead;
        if (!gunnerAlive && !researcherAlive)
        {
            OnAllDead(story);
            return;
        }

        string titleKey = evacuated ? "Volunteers.Q1.EvacuatedTitle" : "Volunteers.Q1.DialogTitle";
        Find.WindowStack.Add(new Dialog_NodeTree(BuildThanksTree(story, gunner, researcher), title: titleKey.Translate()));
    }

    /// <summary>答谢对话树：答谢 → 研究图缘由（交付）→ 选将军入口。</summary>
    private static DiaNode BuildThanksTree(VolunteersStoryComponent story, Pawn gunner, Pawn researcher)
    {
        // 腿伤倒地不妨碍交谈。仅失去意识或阵亡时由电台传达简报。
        bool briefing = gunner == null || gunner.Dead || !gunner.health.capacities.CanBeAwake
            || researcher == null || researcher.Dead || !researcher.health.capacities.CanBeAwake;
        string intro = briefing ? "Volunteers.Q1.Briefing1"
            : gunner.Downed ? "Volunteers.Q1.WoundedThanks" : "Volunteers.Q1.N1";
        var n1 = new DiaNode(intro.Translate())
        {
            options = { new DiaOption("Volunteers.Q1.OptContinue".Translate()) },
        };

        // N2 研究图交付（action 内完成封存的蓝图，幂等；研究进度由 ResearchManager 自行持久化）。
        // FinishProject 会递归完成前置——Locked 无前置，安全；Base 以其为 XML 前置，完成后即解锁为可研究。
        var deliver = new DiaOption("Volunteers.Q1.OptTakeBlueprint".Translate())
        {
            action = () =>
            {
                ResearchProjectDef lockedDef = VolunDefOf.Volun_Tech_Locked;
                if (lockedDef != null && !lockedDef.IsFinished)
                {
                    Find.ResearchManager.FinishProject(lockedDef, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
                }
                Messages.Message("Volunteers.Q1.BlueprintUnlocked".Translate(), MessageTypeDefOf.PositiveEvent, false);
            },
        };
        var n2 = new DiaNode((briefing ? "Volunteers.Q1.Briefing2" : "Volunteers.Q1.N2").Translate()) { options = { deliver } };

        // N3 选将军：对话只做引导，实际选择在 Dialog_ChooseLeader（原版对话树无动态列表）
        var choose = new DiaOption("Volunteers.Q1.OptChooseGeneral".Translate())
        {
            action = () => OpenChooseLeader(story, gunner, researcher),
            resolveTree = true, // 关闭整树后开列表窗
        };
        var n3 = new DiaNode((briefing ? "Volunteers.Q1.Briefing3" : "Volunteers.Q1.N3").Translate()) { options = { choose } };

        n1.options[0].link = n2;
        deliver.link = n3;
        return n1;
    }

    private static void OpenChooseLeader(VolunteersStoryComponent story, Pawn gunner, Pawn researcher)
    {
        List<Pawn> candidates = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.OrderBy(p => p.LabelShortCap).ToList();
        if (candidates.Count == 0)
        {
            Log.Error("[MiliraVolunteers] no free colonists to choose a general from");
            CompleteWithoutLeader(story, gunner, researcher);
            return;
        }
        Find.WindowStack.Add(new Dialog_ChooseLeader(candidates, leader =>
        {
            MakeGeneral(leader);
            Complete(story, gunner, researcher, leader);
        }));
    }

    private static void MakeGeneral(Pawn pawn)
    {
        if (pawn == null || pawn.health == null)
        {
            return;
        }
        pawn.health.AddHediff(VolunDefOf.Volun_GeneralRank);
        VolunteersStoryComponent.GetOrCreate()?.SetFlag(StoryFlags.LeaderPawnId, pawn.thingIDNumber);
    }

    /// <summary>收尾公共段：幸存者入队（战斗开始时已临时入队则幂等跳过）+ 指引信 + flags。</summary>
    private static void Complete(VolunteersStoryComponent story, Pawn gunner, Pawn researcher, Pawn leader)
    {
        RecruitToPlayer(gunner);
        RecruitToPlayer(researcher);
        story.SetFlag(StoryFlags.Q1Closed, 1);

        TaggedString title = "Volunteers.Q1.GuideTitle".Translate();
        TaggedString text = "Volunteers.Q1.GuideText".Translate(
            (leader?.LabelShortCap ?? "?").Named("LEADER"));
        Letter letter = LetterMaker.MakeLetter(title, text, LetterDefOf.PositiveEvent, leader);
        Find.LetterStack.ReceiveLetter(letter);
    }

    /// <summary>无候选殖民者兜底（极端场景）：研究图照付，将军留空可后补。</summary>
    private static void CompleteWithoutLeader(VolunteersStoryComponent story, Pawn gunner, Pawn researcher)
    {
        RecruitToPlayer(gunner);
        RecruitToPlayer(researcher);
        story.SetFlag(StoryFlags.Q1Closed, 1);
    }

    /// <summary>
    /// 转玩家派系（幂等）：Q1 收尾正式入队与 GenStep 进图临时入队共用。
    /// 机械师入队：其控制的废品米莉安一并转玩家派系（overseer 关系随派系保持）。
    /// </summary>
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

    /// <summary>双亡分支：主线中断（简化处理——后续可选加"遗物研究图"补偿路线）。</summary>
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
