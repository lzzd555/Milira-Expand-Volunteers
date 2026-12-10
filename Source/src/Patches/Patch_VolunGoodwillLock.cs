using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers.Patches;

/// <summary>
/// 义勇军派系对玩家好感恒定 100（地面共同战线）：
/// - TryAffectGoodwillWith Prefix：一方为义勇军且另一方为玩家 → 跳过一切好感变化（含误伤惩罚）
/// - CheckReachNaturalGoodwill Prefix：义勇军对玩家跳过原版自然好感回弹
/// 方案参照 Ratkin Underground+ 的 FactionGoodwill_Patch（1.7 验证可行），见 PLAN §2.2/P1-2。
/// </summary>
public static class Patch_VolunGoodwillLock
{
    private const string VolunFactionDefName = "Volun_Faction";

    private static bool IsVolun(Faction f)
    {
        return f != null && f.def != null && f.def.defName == VolunFactionDefName;
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
    private static class Faction_TryAffectGoodwillWith_Patch
    {
        private static bool Prefix(Faction __instance, Faction other)
        {
            // 义勇军 ↔ 玩家：拦截一切好感变化
            if (IsVolun(__instance) && other != null && other.IsPlayer)
            {
                return false;
            }
            if (__instance != null && __instance.IsPlayer && IsVolun(other))
            {
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Faction), "CheckReachNaturalGoodwill")] // private in 1.7
    private static class Faction_CheckReachNaturalGoodwill_Patch
    {
        private static bool Prefix(Faction __instance)
        {
            // 义勇军不受自然好感回弹影响（防止长期挂机后好感被拉走）
            return !IsVolun(__instance);
        }
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_GoodwillSituationsChanged))]
    private static class Faction_Notify_GoodwillSituationsChanged_Patch
    {
        private static bool Prefix(Faction __instance, Faction other)
        {
            // 好感情境管理器（"共同的敌人"等情境变化）的回调：内部 CheckKindThresholds
            // 按含情境修正的动态好感重新评级——不看我们钉的 baseGoodwill=100，
            // 会把 Ally 判回 Neutral 并发"转为中立"信，随后 Pin 又钉回 → 循环弹信。
            // 义勇军↔玩家的关系 kind 由 PinVolunteerFactionGoodwill 唯一管理，此处拦截。
            if (IsVolun(__instance) && other != null && other.IsPlayer)
            {
                return false;
            }
            if (__instance != null && __instance.IsPlayer && IsVolun(other))
            {
                return false;
            }
            return true;
        }
    }
}
