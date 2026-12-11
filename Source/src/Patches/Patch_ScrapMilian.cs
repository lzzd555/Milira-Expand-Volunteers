using System.Linq;
using HarmonyLib;
using Milira;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安兼容补丁：
/// 1) 限制 CompTargetableWeapon.Available：废品单位仅允许装备带指定 weaponTag（Volun_ScrapRanged）的武器，
///    同时覆盖右键菜单与米莉安配置表。
/// 2) 抵消本体 Building_MechGestator.Notify_FormingCompleted 对刚出舱米莉安强穿羽线内衬的逻辑，
///    对废品单位改为普通布料内衬，防止低成本配方刷取羽线。
/// </summary>
[HarmonyPatch]
public static class Patch_ScrapMilian
{
    private static ThingDef MilianLiningDef => DefDatabase<ThingDef>.GetNamedSilentFail("Milian_Lining");
    private static ThingDef FeatherThreadDef => DefDatabase<ThingDef>.GetNamedSilentFail("Milira_FeatherThread");

    [HarmonyPatch(typeof(CompTargetableWeapon), nameof(CompTargetableWeapon.Available))]
    [HarmonyPostfix]
    public static void CompTargetableWeapon_Available_Postfix(Thing thing, Pawn pawn, ref bool __result)
    {
        if (!ScrapMilianUtility.TryGetRequiredWeaponTag(pawn, out string requiredTag))
        {
            return;
        }
        if (thing?.def?.weaponTags == null)
        {
            __result = false;
            return;
        }
        __result = thing.def.weaponTags.Contains(requiredTag);
    }

    [HarmonyPatch(typeof(Building_MechGestator), nameof(Building_MechGestator.Notify_FormingCompleted))]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Low)]
    public static void Gestator_NotifyFormingCompleted_Postfix(Building_MechGestator __instance)
    {
        Pawn pawn = __instance?.innerContainer?.FirstOrDefault(t => t is Pawn) as Pawn;
        if (pawn == null || pawn.ageTracker == null || pawn.ageTracker.AgeChronologicalTicks != 0)
        {
            return;
        }
        if (!ScrapMilianUtility.IsScrapMilian(pawn) || pawn.apparel == null)
        {
            return;
        }
        ThingDef liningDef = MilianLiningDef;
        ThingDef featherDef = FeatherThreadDef;
        if (liningDef == null || featherDef == null)
        {
            return;
        }
        Apparel featherLining = pawn.apparel.WornApparel
            .FirstOrDefault(a => a.def == liningDef && a.Stuff == featherDef);
        if (featherLining == null)
        {
            return;
        }
        pawn.apparel.Remove(featherLining);
        featherLining.Destroy();

        if (ThingMaker.MakeThing(liningDef, ThingDefOf.Cloth) is Apparel clothLining)
        {
            pawn.apparel.Wear(clothLining, dropReplacedApparel: false, locked: false);
        }
    }
}
