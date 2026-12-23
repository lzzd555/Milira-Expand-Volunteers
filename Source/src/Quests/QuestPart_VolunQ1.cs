using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 击退敌军与两人撤出共用一次结算。营地销图不影响已经撤出的远行队。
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
        if (signal.tag == inSignal)
        {
            FinishRescue(evacuated: false);
        }
    }

    internal void FinishRescue(bool evacuated)
    {
        if (finished || quest.State != QuestState.Ongoing) return;
        finished = true;
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        story?.SetFlag(StoryFlags.Q1Stage, 3);

        // 收尾演出（PLAN §2.1）：答谢对话 → 选领袖 → 研究图 → 入队 → 指引信
        Pawn gunner = null;
        Pawn researcher = null;
        story?.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out gunner);
        story?.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out researcher);
        Q1Finale.Start(gunner, researcher, evacuated);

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
