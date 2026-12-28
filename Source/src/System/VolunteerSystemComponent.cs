using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军系统层（PLAN §3.1）：
/// - points / totalPointsEarned（里程碑驱动将军能力，§2.1）
/// - Q1 落地满 1 天后等待米莉拉与玩家敌对。外交关系只限制新主线和来信。
/// - Q2/Q3 发信与章节完成标记分开保存，后者控制日常任务池扩容。
/// - 军团、招募和军需升级跨基地共享。unlockedResearches 为旧版研究锁遗留字段，仅兼容旧档读取
/// </summary>
public class VolunteerSystemComponent : GameComponent
{
    public const int Q1TriggerTicks = 60000;          // 落地 1 天
    public const int Tier1Points = 300;               // 人类增援一档（4 人，兼 Q2 触发线）
    public const int Tier2Points = 1500;              // 人类增援二档（8 人）
    public const int OrbitalPoints = 2500;            // 轨道打击独立解锁线
    public const int Q3Points = 2500;                 // 攻坚资格，米莉拉援军另查 Q3Completed

    private int points;
    private int totalPointsEarned;
    public int Points => points;
    public int TotalPointsEarned => totalPointsEarned;

    public bool q1LetterSent;
    private int nextRescueAttempt;
    private bool ruinsNoticePending;
    private bool q2Triggered;
    private bool q2QuestIssued;
    private bool q2Completed;
    private bool q3PlaceholderSent;
    private bool q3Completed;
    private VolunteerMissionPool missionPool = new();
    internal readonly GeneralProgress Command = new();

    public VolunteerMissionPool MissionPool => missionPool;
    public bool Q3Completed => q3Completed;
    public int MissionChapter => Q3Completed ? 3 : Q2Completed ? 2 : 1;
    public bool Q3Eligible => q2Completed && totalPointsEarned >= Q3Points && !q3Completed;
    public bool Q3InProgress => Q3Eligible && q3PlaceholderSent;
    public bool Q2Completed => q2Completed;
    public bool Q2InProgress => q2Triggered && !q2Completed;

    // 指挥部和委托结算共用当前目标。旧档的占位信不等同于遗址任务。
    internal string StoryGuidance()
    {
        if (Q3Completed || Q3InProgress) return string.Empty;
        if (!q2Completed && q2QuestIssued)
        {
            if (VolunteersStoryComponent.GetOrCreate()?.IsStoryNpcMarkedDead(NpcIdentity.SisterTag) == true)
                return string.Empty;
            return "Volunteers.Story.RuinsActive".Translate();
        }
        if (VolunteersStoryComponent.HostileMilira == null)
            return "Volunteers.Story.RequiresHostility".Translate();
        if (!q2Completed)
        {
            if (totalPointsEarned >= Tier1Points) return "Volunteers.Story.RuinsReady".Translate();
            if (totalPointsEarned == 0) return "Volunteers.Story.FirstOrders".Translate(Tier1Points.Named("TARGET"));
            return "Volunteers.Story.RuinsGoal".Translate(Tier1Points.Named("TARGET"),
                (Tier1Points - totalPointsEarned).Named("LEFT"));
        }
        if (Q3Eligible) return "Volunteers.Story.FortressReady".Translate();
        return "Volunteers.Story.FortressGoal".Translate(Q3Points.Named("TARGET"),
            (Q3Points - totalPointsEarned).Named("LEFT"));
    }

    internal string WithStoryGuidance(string text)
    {
        string hint = StoryGuidance();
        return hint.Length == 0 ? text : text + "\n" + hint;
    }

    public CorpsCommand Corps = new();
    public RecruitRoster Recruits = new();
    internal MilitaryUpgrades Upgrades = new();
    internal DispatchResults DispatchReports = new();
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
        Scribe_Values.Look(ref ruinsNoticePending, "ruinsNoticePending");
        // 存档键沿用旧章节编号，避免旧档把遗址信误认成要塞信。
        Scribe_Values.Look(ref q2Triggered, "q3Triggered");
        // 这是占位信的发送记录，不能用作 Q3 任务已创建或已经通关的依据。
        Scribe_Values.Look(ref q3PlaceholderSent, "q4Triggered");
        // 旧档只有发信记录，不能据此推断 Q2 已成功。
        Scribe_Values.Look(ref q2QuestIssued, "q2QuestIssued");
        Scribe_Values.Look(ref q2Completed, "q2Completed", false);
        Scribe_Values.Look(ref q3Completed, "q3Completed");
        Command.ExposeData();
        Scribe_Deep.Look(ref missionPool, "volunteerMissionPool");
        // 旧版 outposts 只有空占位，未开放建造和结算。
        Scribe_Deep.Look(ref Corps, "volunteerCorps");
        Scribe_Deep.Look(ref Recruits, "volunteerRecruits");
        Scribe_Deep.Look(ref Upgrades, "volunteerUpgrades");
        Scribe_Deep.Look(ref DispatchReports, "volunteerDispatchReports");
        Scribe_Collections.Look(ref unlockedResearches, "unlockedResearches", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            // 旧版曾在将军二档提前发出占位信。未达到新门槛时，重新等待开窗通知。
            if (!q3Completed && !Q3Eligible) q3PlaceholderSent = false;
            missionPool ??= new VolunteerMissionPool();
            Corps ??= new CorpsCommand();
            Recruits ??= new RecruitRoster();
            Upgrades ??= new MilitaryUpgrades();
            DispatchReports ??= new DispatchResults();
            unlockedResearches ??= new List<string>();
            // unlockedResearches 为旧版 ResearchGate 解锁记录，仅兼容读取，不再使用：
            // 研究锁定已改为静态 def（Base 前置 Volun_Tech_Locked + Scrap 系天文成本）。
        }
    }

    public override void LoadedGame()
    {
        base.LoadedGame();
        Q1Rescue.RestoreContact();
        NpcIdentity.RestoreStoryBackstories();
        Command.Restore(GeneralState);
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
        Corps.Tick(now, MissionChapter);
        if (now % 2500 == 0) Recruits.Tick(now, MissionChapter);
        if (now % 60 == 0)
        {
            if (!q1LetterSent && now >= Q1TriggerTicks && now >= nextRescueAttempt
                && VolunteersStoryComponent.HostileMilira != null && Find.Maps.Any(m => m.IsPlayerHome))
            {
                nextRescueAttempt = now + GenDate.TicksPerHour; // 选址失败时避免连续生成空任务
                Q1Rescue.Start();
            }
            if (ruinsNoticePending) TryNotifyRuinsReady();
            DispatchReports.TryShow();
            Q1Rescue.Tick();
            if (q2QuestIssued) Q2Dialogue.TryShow();
        }
    }

    /// <summary>人类义勇军增援档位（0/1/2），轨道打击与米莉拉援军各自独立解锁。</summary>
    public int GeneralAbilityTier
    {
        get
        {
            if (totalPointsEarned >= Tier2Points) return 2;
            if (totalPointsEarned >= Tier1Points) return 1;
            return 0;
        }
    }

    public bool OrbitalSupportUnlocked => totalPointsEarned >= OrbitalPoints;
    public bool MiliraSupportUnlocked => q3Completed;
    internal GeneralSupportState GeneralState => new(GeneralAbilityTier, OrbitalSupportUnlocked, MiliraSupportUnlocked);

    /// <summary>加义勇军点数（任务结算/调试共用）：当前与累计同增，累计不减少。</summary>
    public void EarnPoints(int amount)
    {
        if (amount <= 0)
        {
            return;
        }
        int previousTier = GeneralAbilityTier;
        bool previousOrbital = OrbitalSupportUnlocked;
        int previousTotal = totalPointsEarned;
        points += amount;
        totalPointsEarned += amount;
        if (GeneralAbilityTier != previousTier || OrbitalSupportUnlocked != previousOrbital)
        {
            Command.Sync(GeneralState);
        }
        if (GeneralAbilityTier != previousTier)
        {
            Command.Notify("Volunteers.General.Tier" + GeneralAbilityTier);
            if (previousTier < 1 && GeneralAbilityTier >= 1) SupportTalk.TryNotifyUnlocked(SupportTalkId.HumanTier1);
            if (previousTier < 2 && GeneralAbilityTier >= 2) SupportTalk.TryNotifyUnlocked(SupportTalkId.HumanTier2);
        }
        if (!previousOrbital && OrbitalSupportUnlocked)
        {
            Command.Notify("Volunteers.General.Orbital");
            SupportTalk.TryNotifyUnlocked(SupportTalkId.Orbital);
        }
        // 和平期间跨档只记下待发提醒。接到正式任务时取消尚未发出的提醒。
        if (previousTotal < Tier1Points && totalPointsEarned >= Tier1Points && !q2QuestIssued && !q2Completed)
        {
            ruinsNoticePending = true;
            TryNotifyRuinsReady();
        }
    }

    private void TryNotifyRuinsReady()
    {
        if (VolunteersStoryComponent.HostileMilira == null) return;
        ruinsNoticePending = false;
        Building hq = null;
        foreach (var map in Find.Maps)
        {
            if (!map.IsPlayerHome) continue;
            var buildings = map.listerBuildings.AllBuildingsColonistOfDef(VolunDefOf.Volun_Headquarters);
            if (buildings.Count == 0) continue;
            hq = buildings[0];
            if (map == Find.CurrentMap) break;
        }
        Find.LetterStack.ReceiveLetter("Volunteers.Story.Incoming".Translate(),
            "Volunteers.Story.RuinsReady".Translate(), LetterDefOf.NeutralEvent,
            hq == null ? null : new LookTargets(hq));
    }

    /// <summary>兑换只扣可用余额，不改变剧情资格或将军能力。</summary>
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
            string hint = StoryGuidance();
            if (hint.Length > 0) Messages.Message(hint, MessageTypeDefOf.NeutralEvent);
        }
    }

    public void MarkQ3Completed()
    {
        if (!Q3InProgress) return;
        q3Completed = true;
        Command.Sync(GeneralState);
        Command.Notify("Volunteers.General.Milira");
    }

    /// <summary>
    /// 开窗剧情触发（§2.1）：开指挥部时先消费待触发剧情。
    /// Q2 遗址接入原版任务。旧档只有占位信时也要补建遗址。Q3 暂时保留占位信。
    /// 返回是否有剧情被触发（用于开窗提示）。
    /// </summary>
    public bool TryConsumeStoryTriggersOnOpen()
    {
        if (VolunteersStoryComponent.HostileMilira == null) return false;
        if (!q2Completed && !q2QuestIssued && TotalPointsEarned >= Tier1Points)
        {
            if (!Q2Ruins.TryStart()) return false;
            q2Triggered = true;
            q2QuestIssued = true;
            ruinsNoticePending = false;
            return true;
        }
        if (!q3PlaceholderSent && Q3Eligible)
        {
            q3PlaceholderSent = true;
            SendPlaceholderLetter("Q3Placeholder", "Volunteers.Q3.LetterTitle".Translate(), "Volunteers.Q3.LetterText".Translate());
            return true;
        }
        return false;
    }

    // ── Dev 调试 ───────────────────────────────────────────────

    public void DebugResetStoryFlags()
    {
        q1LetterSent = false;
        nextRescueAttempt = 0;
        ruinsNoticePending = false;
        q2Triggered = false;
        q2QuestIssued = false;
        q2Completed = false;
        q3PlaceholderSent = false;
        q3Completed = false;
        Command.Sync(GeneralState);
    }

    private static void SendPlaceholderLetter(string debugTag, TaggedString title, TaggedString text)
    {
        Letter letter = LetterMaker.MakeLetter(title, text, LetterDefOf.NeutralEvent);
        Find.LetterStack.ReceiveLetter(letter);
        Log.Message($"[MiliraVolunteers] story letter sent: {debugTag}");
    }
}
