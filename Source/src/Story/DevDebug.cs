using System.Text;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Dev 调试菜单（开发模式下方可使用，P2 DoD 验证工具）。
/// </summary>
public static class DevDebug
{
    private static readonly string[] AllTags = { NpcIdentity.GunnerTag, NpcIdentity.ResearcherTag, NpcIdentity.SisterTag };

    [DebugAction("MiliraVolunteers", "Story: report state", actionType = DebugActionType.Action)]
    private static void ReportStoryState()
    {
        var comp = VolunteersStoryComponent.GetOrCreate();
        if (comp == null)
        {
            Log.Message("[MiliraVolunteers] no story component (not in game?)");
            return;
        }
        Log.Message(comp.DebugDescribeState());
    }

    [DebugAction("MiliraVolunteers", "Story: spawn all three NPCs at mouse", actionType = DebugActionType.ToolMap)]
    private static void SpawnThreeAtMouse()
    {
        var comp = VolunteersStoryComponent.GetOrCreate();
        if (comp == null || Find.CurrentMap == null)
        {
            return;
        }
        Map map = Find.CurrentMap;
        foreach (string tag in AllTags)
        {
            Pawn pawn = comp.GetOrCreateNpc(tag);
            if (pawn == null)
            {
                continue;
            }
            if (pawn.ParentHolder is WorldPawns)
            {
                Find.WorldPawns.RemovePawn(pawn);
            }
            if (pawn.Spawned)
            {
                pawn.DeSpawn();
            }
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(UI.MouseCell(), map, 5);
            GenSpawn.Spawn(pawn, cell, map);
        }
        Messages.Message("[MiliraVolunteers] three story NPCs spawned (dev)", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Story: verify formula skills (temp spawn)", actionType = DebugActionType.Action)]
    private static void VerifyFormulaSkills()
    {
        // 临时生成三人并逐项输出基础等级（对照 PLAN §1.2 公式表；生成后立即 Discard，不入档）
        foreach (string tag in AllTags)
        {
            Pawn pawn = StoryNpcGenerator.GenerateNpc(tag);
            if (pawn == null)
            {
                continue;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"[MiliraVolunteers] {tag} ({pawn.LabelShortCap}, loadID={pawn.thingIDNumber}):");
            foreach (SkillRecord skill in pawn.skills.skills)
            {
                sb.AppendLine($"  {skill.def.defName}: base={skill.Level} passion={skill.passion}");
            }
            Log.Message(sb.ToString());
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
            pawn.Discard(true);
        }
    }

    [DebugAction("MiliraVolunteers", "Story: force GC protection sweep", actionType = DebugActionType.Action)]
    private static void ForceProtectSweep()
    {
        VolunteersStoryComponent.GetOrCreate()?.ProtectRegisteredStoryNpcsFromGc();
        Messages.Message("[MiliraVolunteers] GC protection sweep done (dev)", MessageTypeDefOf.SilentInput, false);
    }

    /// <summary>绕过落地 1 天定时器立即触发 Q1（验收用；尊重防重，已启动则提示）。</summary>
    [DebugAction("MiliraVolunteers", "Q1: trigger now (dev)", actionType = DebugActionType.Action)]
    private static void TriggerQ1Now()
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null)
        {
            Messages.Message("[MiliraVolunteers] no story component (not in game?)", MessageTypeDefOf.RejectInput, false);
            return;
        }
        if (story.GetFlag(StoryFlags.Q1Stage) > 0)
        {
            Messages.Message($"[MiliraVolunteers] Q1 already started (stage={story.GetFlag(StoryFlags.Q1Stage)}) — use 'Q1: reset (dev)' first to retest", MessageTypeDefOf.RejectInput, false);
            return;
        }
        if (VolunteersStoryComponent.HostileMilira == null)
        {
            Messages.Message("Volunteers.Story.RequiresHostility".Translate(), MessageTypeDefOf.RejectInput, false);
            return;
        }
        Q1Rescue.Start();
    }

    /// <summary>清 Q1 相关 flags（两层组件），供反复测试全流程。</summary>
    [DebugAction("MiliraVolunteers", "Q1: reset (dev)", actionType = DebugActionType.Action)]
    private static void ResetQ1()
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        VolunteerSystemComponent system = VolunteerSystemComponent.GetOrCreate();
        if (story == null || system == null)
        {
            return;
        }
        system.q1LetterSent = false;
        story.SetFlag(StoryFlags.Q1Stage, 0);
        story.SetFlag(StoryFlags.Q1Closed, 0);
        Messages.Message("[MiliraVolunteers] Q1 flags reset — 注意：已生成的任务/营地/已入队小人不会回滚，建议配合新档测试", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Research: unseal blueprints (dev)", actionType = DebugActionType.Action)]
    private static void DevUnsealBlueprints()
    {
        ResearchProjectDef lockedDef = VolunDefOf.Volun_Tech_Locked;
        if (lockedDef == null || lockedDef.IsFinished)
        {
            return;
        }
        Find.ResearchManager.FinishProject(lockedDef, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
        Messages.Message("[DEV] Volun_Tech_Locked finished — Base researchable", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Research: finish Volun_Tech_Scrap1 (dev)", actionType = DebugActionType.Action)]
    private static void DevUnlockScrap1()
    {
        ResearchProjectDef scrap1 = VolunDefOf.Volun_Tech_Scrap1;
        if (scrap1 == null || scrap1.IsFinished)
        {
            return;
        }
        // FinishProject 递归完成前置：Scrap1 → Base → Locked 一并完成
        Find.ResearchManager.FinishProject(scrap1, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
        if (!ScrapTechTalk.TryNotifyUnlocked(scrap1))
        {
            Messages.Message("[DEV] Volun_Tech_Scrap1 finished", MessageTypeDefOf.SilentInput, false);
        }
    }

    [DebugAction("MiliraVolunteers", "Scrap tech talks: reset flags (dev)", actionType = DebugActionType.Action)]
    private static void DevResetScrapTechTalkFlags()
    {
        ScrapTechTalk.ResetFlags();
        Messages.Message("[DEV] Scrap tech talk flags reset", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Support talks: reset flags (dev)", actionType = DebugActionType.Action)]
    private static void DevResetSupportTalkFlags()
    {
        SupportTalk.ResetFlags();
        Messages.Message("[DEV] Support talk flags reset", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Research: finish ALL Volun research (dev)", actionType = DebugActionType.Action)]
    private static void DevFinishAllResearch()
    {
        ResearchProjectDef[] defs =
        {
            VolunDefOf.Volun_Tech_Locked, VolunDefOf.Volun_Tech_Base,
            VolunDefOf.Volun_Tech_Scrap1, VolunDefOf.Volun_Tech_Scrap2,
            VolunDefOf.Volun_Tech_Scrap3, VolunDefOf.Volun_Tech_Scrap4,
            VolunDefOf.Volun_Tech_Scrap5,
        };
        int done = 0;
        foreach (ResearchProjectDef def in defs)
        {
            if (def != null && !def.IsFinished)
            {
                Find.ResearchManager.FinishProject(def, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
                done++;
            }
        }
        Messages.Message($"[DEV] all Volun research finished ({done} newly done)", MessageTypeDefOf.SilentInput, false);
    }

    [DebugAction("MiliraVolunteers", "Scrap: spawn Scrap-I & Scrap-II at mouse", actionType = DebugActionType.ToolMap)]
    private static void DevSpawnScrapPair()
    {
        Map map = Find.CurrentMap;
        if (map == null)
        {
            return;
        }
        IntVec3 root = UI.MouseCell();
        SpawnScrapUnit(VolunDefOf.Volun_Scrap_I, CellFinder.RandomClosewalkCellNear(root, map, 3), map);
        SpawnScrapUnit(VolunDefOf.Volun_Scrap_II, CellFinder.RandomClosewalkCellNear(root, map, 3), map);
        Messages.Message("[DEV] Spawned Scrap-I & Scrap-II (player faction)", MessageTypeDefOf.SilentInput, false);
    }

    private static void SpawnScrapUnit(PawnKindDef kind, IntVec3 cell, Map map)
    {
        if (kind == null || !cell.IsValid)
        {
            return;
        }
        var request = new PawnGenerationRequest(
            kind,
            Faction.OfPlayer,
            PawnGenerationContext.NonPlayer,
            tile: map.Tile,
            forceGenerateNewPawn: true,
            allowDead: false,
            allowDowned: false,
            canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true,
            colonistRelationChanceFactor: 0f);
        Pawn pawn = PawnGenerator.GeneratePawn(request);
        GenSpawn.Spawn(pawn, cell, map);
    }
}
