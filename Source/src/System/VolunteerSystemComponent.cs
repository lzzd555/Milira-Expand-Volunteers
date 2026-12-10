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
/// - Q3/Q4 开窗触发消费 flags（指挥部开窗时查询，§2.1 触发节点）
/// - outposts / unlockedResearches 占位（P5/P6 实装）
/// </summary>
public class VolunteerSystemComponent : GameComponent
{
    public const int Q1TriggerTicks = 60000;          // 落地 1 天
    public const int Tier1Points = 500;               // 将军一档（Q3 触发线）
    public const int Tier2Points = 1500;              // 将军二档（Q4 触发线）
    public const int Tier3Points = 3000;              // 将军三档

    public int points;
    public int totalPointsEarned;

    public bool q1LetterSent;
    private bool q3Triggered;
    private bool q4Triggered;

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
        Scribe_Values.Look(ref q3Triggered, "q3Triggered");
        Scribe_Values.Look(ref q4Triggered, "q4Triggered");
        Scribe_Collections.Look(ref outposts, "outposts", LookMode.Deep);
        Scribe_Collections.Look(ref unlockedResearches, "unlockedResearches", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            // 静态锁在每次启动时重新注入，读档后重放已解锁项（PLAN §3.1 剧情调度）
            ResearchGate.ReplayUnlocked(unlockedResearches);
        }
    }

    public override void GameComponentTick()
    {
        base.GameComponentTick();
        if (Find.TickManager == null || q1LetterSent)
        {
            return;
        }
        if (Find.TickManager.TicksGame >= Q1TriggerTicks && Find.Maps.Any(m => m.IsPlayerHome))
        {
            q1LetterSent = true;
            SendQ1Letter();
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

    /// <summary>
    /// 开窗剧情触发（§2.1）：开指挥部时先消费待触发剧情。
    /// P3 只发占位信并置 flag；P4 替换为真实任务（Q3 遗址 / Q4 监押要塞 site 生成）。
    /// 返回是否有剧情被触发（用于开窗提示）。
    /// </summary>
    public bool TryConsumeStoryTriggersOnOpen()
    {
        bool any = false;
        if (!q3Triggered && GeneralAbilityTier >= 1)
        {
            q3Triggered = true;
            any = true;
            SendPlaceholderLetter("Q3Placeholder", "Volunteers.Q3.LetterTitle".Translate(), "Volunteers.Q3.LetterText".Translate());
        }
        if (!q4Triggered && GeneralAbilityTier >= 2)
        {
            q4Triggered = true;
            any = true;
            SendPlaceholderLetter("Q4Placeholder", "Volunteers.Q4.LetterTitle".Translate(), "Volunteers.Q4.LetterText".Translate());
        }
        return any;
    }

    // ── Dev 调试 ───────────────────────────────────────────────

    public void DebugResetStoryFlags()
    {
        q1LetterSent = false;
        q3Triggered = false;
        q4Triggered = false;
    }

    private static void SendQ1Letter()
    {
        TaggedString title = "Volunteers.Q1.LetterTitle".Translate();
        TaggedString text = "Volunteers.Q1.LetterText".Translate();
        SendPlaceholderLetter("Q1", title, text);
    }

    private static void SendPlaceholderLetter(string debugTag, TaggedString title, TaggedString text)
    {
        Letter letter = LetterMaker.MakeLetter(title, text, LetterDefOf.NeutralEvent);
        Find.LetterStack.ReceiveLetter(letter);
        Log.Message($"[MiliraVolunteers] story letter sent: {debugTag}");
    }
}
