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
}
