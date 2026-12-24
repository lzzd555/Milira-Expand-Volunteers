using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

// 只改变装备行的卸下判断。CanControlColonist 还控制进食，不能给机兵全局放开。
[HarmonyPatch(typeof(ITab_Pawn_Gear), "DrawThingRow")]
public static class Patch_ScrapGearTab
{
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var home = AccessTools.PropertyGetter(typeof(Map), nameof(Map.IsPlayerHome));
        var locked = AccessTools.Method(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.IsLocked));
        var selected = AccessTools.PropertyGetter(typeof(ITab_Pawn_Gear), "SelPawnForGear");
        if (selected == null || code.Count(i => i.Calls(home)) != 1 || code.Count(i => i.Calls(locked)) != 1)
        {
            Log.Error("[MiliraVolunteers] Unrecognized ITab_Pawn_Gear.DrawThingRow. Scrap gear patch skipped.");
            return code;
        }

        // 原版已检查 CanControl、物品栏、殖民者和 Spawned，接下来才检查地图类型。
        var lockCheck = code.First(i => i.Calls(locked));
        lockCheck.opcode = OpCodes.Call;
        lockCheck.operand = AccessTools.Method(typeof(Patch_ScrapGearTab), nameof(LockedForManualDrop));
        code.InsertRange(code.FindIndex(i => i.Calls(home)) + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, selected),
            new CodeInstruction(OpCodes.Ldarg_3), // thing
            CodeInstruction.Call(typeof(Patch_ScrapGearTab), nameof(HideDropButton))
        });
        return code;
    }

    private static bool CanManage(Pawn pawn) =>
        pawn.IsColonyMechPlayerControlled && !pawn.Downed && pawn.jobs != null && !pawn.IsQuestLodger();

    private static bool HideDropButton(bool isPlayerHome, Pawn pawn, Thing item) =>
        ScrapMilianUtility.IsScrapMilian(pawn) ? !CanManage(pawn) || item.def.destroyOnDrop : isPlayerHome;

    // Milira 生成标配和手动换装时均以 locked:true 穿戴。保留存档和 AI 的锁，
    // 仅在玩家手动卸下适配本机的装备时放行。原版 TryDrop 成功后会自动清理锁。
    private static bool LockedForManualDrop(Pawn_ApparelTracker tracker, Apparel item)
    {
        if (!tracker.IsLocked(item)) return false;
        Pawn pawn = tracker.pawn;
        if (!ScrapMilianUtility.IsScrapMilian(pawn) || !CanManage(pawn)) return true;
        return item.def.apparel.tags?.Contains(pawn.def.defName) != true
            && item.def != VolunDefOf.Volun_ScrapWingPack
            && item.def.defName is not ("Milian_Lining" or "Milian_GestateRobe");
    }
}
