using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 战斗胜利监听（PLAN §2.1）：Site 的 AllEnemiesDefeated 信号（对玩家威胁清零）触发。
/// P4.1：置 flag + 胜利信占位；P4.2 将替换为收尾演出（答谢对话/选领袖/研究图/入队）。
/// </summary>
public class QuestPart_VolunQ1 : QuestPart
{
    public string inSignal;
    public Site site;

    private bool finished;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site != null && site.Spawned)
            {
                yield return site;
            }
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (finished || signal.tag != inSignal)
        {
            return;
        }
        finished = true;
        OnBattleWon();
    }

    private void OnBattleWon()
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        story?.SetFlag(StoryFlags.Q1Stage, 3);

        // 收尾演出（PLAN §2.1）：答谢对话 → 选领袖 → 研究图 → 入队 → 指引信
        Pawn gunner = null;
        Pawn researcher = null;
        story?.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out gunner);
        story?.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out researcher);
        Q1Finale.Start(gunner, researcher);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_References.Look(ref site, "site");
        Scribe_Values.Look(ref finished, "finished");
    }
}
