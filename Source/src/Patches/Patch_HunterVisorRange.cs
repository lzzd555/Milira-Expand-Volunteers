using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

// 只调整佩戴者当前主武器的射击距离，避免修改共享的 VerbProperties 或扩大技能范围。
[HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.AdjustedRange))]
public static class Patch_HunterVisorRange
{
    [HarmonyPostfix]
    public static void Postfix(VerbProperties __instance, Verb ownerVerb, Thing attacker, ref float __result)
    {
        if (attacker is not Pawn pawn || __result <= 0f ||
            (pawn.def != VolunDefOf.Volun_Scrap_Grappler?.race && pawn.def != VolunDefOf.Volun_Scrap_Netcaster?.race) ||
            __instance.IsMeleeAttack || ownerVerb is Verb_CastAbility ||
            ownerVerb?.EquipmentSource is not ThingWithComps weapon || pawn.equipment?.Primary != weapon ||
            !weapon.def.IsRangedWeapon || VolunDefOf.Volun_Scrap_HunterVisor == null ||
            !ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_HunterVisor))
        {
            return;
        }

        __result *= 1.2f;
        // 原版在 AdjustedRange 内应用天气上限。增程后仍遵守同一上限及特殊武器豁免。
        float cap = pawn.MapHeld?.weatherManager.CurWeatherMaxRangeCap ?? -1f;
        if (cap >= 0f && __result > cap && weapon.TryGetComp<CompUniqueWeapon>()?.IgnoreAccuracyMaluses != true)
        {
            __result = cap;
        }
    }
}
