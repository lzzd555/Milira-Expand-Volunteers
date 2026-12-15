using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 研究锁（PLAN P4/P6 的前置部分提前实装）：
/// 六条 Volun 研究开局注入哑隐藏前置 Volun_Tech_Locked（自环永不可完成）→ 研究屏不可开始。
/// 用 hiddenPrerequisites 而非 prerequisites：同样参与 PrerequisitesCompleted 判定，
/// 但不显示在研究树上——蓝图节点不可见（无剧透），解锁后也无孤立灰节点残留（用户反馈的混淆源）。
/// - Q1 完成时 UnlockBaseResearch()：移除 Base 的锁定（奥托交付研究图）
/// - P6 科技页兑换时 UnlockResearch(def)：移除对应 Scrap 研究的锁定
/// 幂等，存读档安全（锁定在 def 层，每次启动重建；解锁 flag 存系统组件）。
/// </summary>
[StaticConstructorOnStartup]
public static class ResearchGate
{
    public const string LockDefName = "Volun_Tech_Locked";

    private static readonly string[] GatedDefs =
    {
        "Volun_Tech_Base", "Volun_Tech_Scrap1", "Volun_Tech_Scrap2",
        "Volun_Tech_Scrap3", "Volun_Tech_Scrap4", "Volun_Tech_Scrap5",
    };

    private static HashSet<string> unlocked = new HashSet<string>();

    static ResearchGate()
    {
        ResearchProjectDef lockDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(LockDefName);
        if (lockDef == null)
        {
            Log.Error("[MiliraVolunteers] Volun_Tech_Locked def missing — research gate disabled");
            return;
        }
        foreach (string defName in GatedDefs)
        {
            ResearchProjectDef def = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName);
            if (def == null)
            {
                continue;
            }
            def.prerequisites ??= new List<ResearchProjectDef>();
            if (!def.prerequisites.Contains(lockDef))
            {
                def.prerequisites.Add(lockDef);
            }
        }
    }

    public static bool IsUnlocked(string defName)
    {
        return unlocked.Contains(defName);
    }

    /// <summary>移除指定研究的锁定（Q1 研究图 / P6 蓝图兑换调用）。持久化到系统组件，读档自动重放。</summary>
    public static void UnlockResearch(ResearchProjectDef def, bool persist = true)
    {
        if (def == null || unlocked.Contains(def.defName))
        {
            return;
        }
        ResearchProjectDef lockDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(LockDefName);
        if (lockDef != null)
        {
            def.prerequisites?.Remove(lockDef);
            def.hiddenPrerequisites?.Remove(lockDef); // 兼容 hidden 时期存档
        }
        unlocked.Add(def.defName);
        if (persist)
        {
            var system = VolunteerSystemComponent.GetOrCreate();
            if (system != null && !system.unlockedResearches.Contains(def.defName))
            {
                system.unlockedResearches.Add(def.defName);
            }
        }
    }

    /// <summary>读档重放入口（VolunteerSystemComponent.ExposeData PostLoadInit 调用）。</summary>
    public static void ReplayUnlocked(IEnumerable<string> defNames)
    {
        foreach (string defName in defNames)
        {
            UnlockResearch(DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName), persist: false);
        }
    }

    public static void UnlockBaseResearch()
    {
        UnlockResearch(DefDatabase<ResearchProjectDef>.GetNamedSilentFail("Volun_Tech_Base"));
    }

    // ── Dev：测试用（godMode 下可从调试菜单调用）─────────────────

    [DebugAction("MiliraVolunteers", "Research: unlock Volun_Tech_Base (dev)", actionType = DebugActionType.Action)]
    private static void DevUnlockBase()
    {
        UnlockBaseResearch();
        Messages.Message("[DEV] Volun_Tech_Base unlocked", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Research: unlock ALL Volun research (dev)", actionType = DebugActionType.Action)]
    private static void DevUnlockAll()
    {
        foreach (string defName in GatedDefs)
        {
            UnlockResearch(DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName));
        }
        Messages.Message("[DEV] all Volun research unlocked", MessageTypeDefOf.SilentInput, false);
    }
}
