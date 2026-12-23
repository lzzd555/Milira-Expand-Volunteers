using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>据点占位数据类（P5 实装产出/仓库/等级）。</summary>
public class VolunteerOutpost : IExposable
{
    public string outpostDefName;
    public int level = 1;

    public void ExposeData()
    {
        Scribe_Values.Look(ref outpostDefName, "outpostDefName");
        Scribe_Values.Look(ref level, "level", 1);
    }
}

/// <summary>
/// 义勇军系统层（PLAN §3.1）：
/// - points / totalPointsEarned（里程碑驱动将军能力，§2.1）
/// - Q1 落地定时器：殖民者落地满 1 天（60000 tick）自动发求救信（flag 防重，存读档安全）
/// - Q2/Q3 发信与章节完成标记分开保存，后者控制日常任务池扩容。
/// - outposts 占位（P5 实装）；unlockedResearches 为旧版研究锁遗留字段，仅兼容旧档读取
/// </summary>
public class VolunteerSystemComponent : GameComponent
{
    public const int Q1TriggerTicks = 60000;          // 落地 1 天
    public const int Tier1Points = 300;               // 将军一档（Q2 触发线）
    public const int Tier2Points = 900;               // 将军二档，Q3 另需完成 Q2
    public const int Tier3Points = 1200;              // 将军三档

    private int points;
    private int totalPointsEarned;
    public int Points => points;
    public int TotalPointsEarned => totalPointsEarned;

    public bool q1LetterSent;
    private bool q2Triggered;
    private bool q2QuestIssued;
    private bool q2Completed;
    private bool q3Triggered;
    private bool q3Completed;
    private VolunteerMissionPool missionPool = new();

    public VolunteerMissionPool MissionPool => missionPool;
    public bool Q3Completed => q3Completed;
    public int MissionChapter => Q3Completed ? 3 : Q2Completed ? 2 : 1;
    public bool Q3InProgress => q2Completed && q3Triggered && !q3Completed;
    public bool Q2Completed => q2Completed;
    public bool Q2InProgress => q2Triggered && !q2Completed;

    public List<VolunteerOutpost> outposts = new List<VolunteerOutpost>();
    public List<string> unlockedResearches = new List<string>();

    public VolunteerSystemComponent(Game game)
    {
    }

    public static VolunteerSystemComponent GetOrCreate()
    {
        return Current.Game?.GetComponent<VolunteerSystemComponent>();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref points, "points");
        Scribe_Values.Look(ref totalPointsEarned, "totalPointsEarned");
        Scribe_Values.Look(ref q1LetterSent, "q1LetterSent");
        // 存档键沿用旧章节编号，避免旧档把遗址信误认成要塞信。
        Scribe_Values.Look(ref q2Triggered, "q3Triggered");
        Scribe_Values.Look(ref q3Triggered, "q4Triggered");
        // 旧档只有发信记录，不能据此推断 Q2 已成功。
        Scribe_Values.Look(ref q2QuestIssued, "q2QuestIssued");
        Scribe_Values.Look(ref q2Completed, "q2Completed", false);
        Scribe_Values.Look(ref q3Completed, "q3Completed");
        Scribe_Deep.Look(ref missionPool, "volunteerMissionPool");
        Scribe_Collections.Look(ref outposts, "outposts", LookMode.Deep);
        Scribe_Collections.Look(ref unlockedResearches, "unlockedResearches", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            missionPool ??= new VolunteerMissionPool();
            unlockedResearches ??= new List<string>();
            // unlockedResearches 为旧版 ResearchGate 解锁记录，仅兼容读取，不再使用：
            // 研究锁定已改为静态 def（Base 前置 Volun_Tech_Locked + Scrap 系天文成本）。
        }
    }

    public override void GameComponentTick()
    {
        base.GameComponentTick();
        if (Find.TickManager == null)
        {
            return;
        }
        int now = Find.TickManager.TicksGame;
        missionPool.Tick(now, MissionChapter);
        if (!q1LetterSent && now >= Q1TriggerTicks && Find.Maps.Any(m => m.IsPlayerHome))
        {
            q1LetterSent = true;
            Q1Rescue.Start(); // PLAN §2.1 Q1：求救信+自动接受任务+遇袭营地 Site 一体启动
        }
        if (now % 60 == 0)
        {
            Q1Rescue.CheckEvacuation();
            if (q2QuestIssued) Q2Dialogue.TryShow();
        }
    }

    /// <summary>将军能力档位（由累计点数推导；P5 的 HediffComp_VolunGeneral 同源）。</summary>
    public int GeneralAbilityTier
    {
        get
        {
            if (totalPointsEarned >= Tier3Points) return 3;
            if (totalPointsEarned >= Tier2Points) return 2;
            if (totalPointsEarned >= Tier1Points) return 1;
            return 0;
        }
    }

    /// <summary>加义勇军点数（任务结算/调试共用）：当前与累计同增，累计不减少。</summary>
    public void EarnPoints(int amount)
    {
        if (amount <= 0)
        {
            return;
        }
        points += amount;
        totalPointsEarned += amount;
    }

    /// <summary>兑换只扣可用余额。剧情和将军能力始终读取累计收入。</summary>
    public bool TrySpendPoints(int cost)
    {
        if (cost <= 0 || cost > points)
        {
            return false;
        }
        points -= cost;
        return true;
    }

    /// <summary>供 Q2 成功结算调用。只记录完成状态，Q3 仍等下次开窗。</summary>
    public void MarkQ2Completed()
    {
        if (Q2InProgress)
        {
            q2Completed = true;
        }
    }

    public void MarkQ3Completed()
    {
        if (Q3InProgress) q3Completed = true;
    }

    /// <summary>
    /// 开窗剧情触发（§2.1）：开指挥部时先消费待触发剧情。
    /// Q2 遗址接入原版任务。旧档只有占位信时也要补建遗址。Q3 暂时保留占位信。
    /// 返回是否有剧情被触发（用于开窗提示）。
    /// </summary>
    public bool TryConsumeStoryTriggersOnOpen()
    {
        // 提前攒够 900 点也要等 Q2 成功，不影响将军档位。
        if (!q2Completed && !q2QuestIssued && GeneralAbilityTier >= 1)
        {
            if (!Q2Ruins.TryStart()) return false;
            q2Triggered = true;
            q2QuestIssued = true;
            return true;
        }
        if (!q3Triggered && Q2Completed && GeneralAbilityTier >= 2)
        {
            q3Triggered = true;
            SendPlaceholderLetter("Q3Placeholder", "Volunteers.Q3.LetterTitle".Translate(), "Volunteers.Q3.LetterText".Translate());
            return true;
        }
        return false;
    }

    // ── Dev 调试 ───────────────────────────────────────────────

    public void DebugResetStoryFlags()
    {
        q1LetterSent = false;
        q2Triggered = false;
        q2QuestIssued = false;
        q2Completed = false;
        q3Triggered = false;
        q3Completed = false;
    }

    private static void SendPlaceholderLetter(string debugTag, TaggedString title, TaggedString text)
    {
        Letter letter = LetterMaker.MakeLetter(title, text, LetterDefOf.NeutralEvent);
        Find.LetterStack.ReceiveLetter(letter);
        Log.Message($"[MiliraVolunteers] story letter sent: {debugTag}");
    }
}
