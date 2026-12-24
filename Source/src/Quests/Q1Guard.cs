using RimWorld;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>只处理遇袭营地的原机。机控中枢和监督关系留到玩家完成接头后再建立。</summary>
internal static class Q1Guard
{
    internal const string ScrapTag = "Q1_ScrapII";
    internal static string StoredKey(string tag) => "Q1_AtCamp_" + tag;
    internal static Pawn RestoringMechlink { get; private set; }

    internal static void Recruit(VolunteersStoryComponent story, Pawn gunner, Pawn researcher)
    {
        Q1Finale.RecruitToPlayer(gunner);
        Q1Finale.RecruitToPlayer(researcher);
        if (!ModsConfig.BiotechActive) return;

        // SetFaction 会退出原防守 Lord 并为玩家机兵创建 relations、workSettings 等组件。
        story.TryGetRegisteredNpc(ScrapTag, out var scrap);
        Q1Finale.RecruitToPlayer(scrap);
        if (researcher == null || researcher.Destroyed || researcher.Dead) return;

        var hediffs = researcher.health.hediffSet;
        if (!hediffs.HasHediff(HediffDefOf.MechlinkImplant) && hediffs.GetBrain() is { } brain)
        {
            // 设定中扳手一直是机械师。只在恢复他的机控组件时略去原版“刚安装”信件。
            RestoringMechlink = researcher;
            try { researcher.health.AddHediff(HediffDefOf.MechlinkImplant, brain); }
            finally { RestoringMechlink = null; }
        }

        if (scrap == null || scrap.Destroyed || scrap.Dead || scrap.GetOverseer() == researcher) return;
        // CanOverseeSubject 只检查总带宽。提前检查剩余量，避免挤掉其他已受控的机兵。
        var tracker = researcher.mechanitor;
        if (tracker == null || !MechanitorUtility.IsMechanitor(researcher) || researcher.relations == null || scrap.relations == null
            || !tracker.CanOverseeSubject(scrap) || tracker.TotalAvailableControlGroups <= 0
            || tracker.TotalBandwidth - tracker.UsedBandwidth < scrap.GetStatValue(StatDefOf.BandwidthCost))
        {
            Log.Warning("[MiliraVolunteers] Q1 Scrap-II could not be linked to Wrench. Check mechlink and bandwidth.");
            return;
        }

        // 沿用原版 JobDriver_ControlMech 的换绑顺序。关系工作器会同步控制组与带宽。
        scrap.GetOverseer()?.relations.RemoveDirectRelation(PawnRelationDefOf.Overseer, scrap);
        researcher.relations.AddDirectRelation(PawnRelationDefOf.Overseer, scrap);
        if (scrap.GetOverseer() != researcher || !tracker.ControlledPawns.Contains(scrap))
            Log.Warning("[MiliraVolunteers] Q1 Scrap-II is not under Wrench's control after assignment.");
    }
}

/// <summary>一人一个固定哨位。允许在沙袋边换射位，丢枪后也不追出阵地。</summary>
public sealed class LordJob_Q1Guard : LordJob_DefendPoint
{
    public LordJob_Q1Guard() { }

    public LordJob_Q1Guard(IntVec3 post)
        : base(post, wanderRadius: 0f, defendRadius: 1.5f, addFleeToil: false) { }

    public override bool CanAutoAddPawns => false;

    public override bool ValidateAttackTarget(Pawn searcher, Thing target) =>
        searcher.equipment?.Primary?.def.IsRangedWeapon == true
        || lord.CurLordToil.FlagLoc.InHorDistOf(target.Position, 2f);
}
