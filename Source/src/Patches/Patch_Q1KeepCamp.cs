using HarmonyLib;
using RimWorld.Planet;

namespace MiliraVolunteers.Patches;

// Site 默认随地图一起移除。救援未完成时只卸地图，保留可再次抵达的任务地点。
[HarmonyPatch(typeof(Site), nameof(Site.ShouldRemoveMapNow))]
internal static class Patch_Q1KeepCamp
{
    private static void Postfix(Site __instance, bool __result, ref bool alsoRemoveWorldObject)
    {
        if (__result && alsoRemoveWorldObject && __instance.parts.Count > 0 && __instance.MainSitePartDef == VolunDefOf.Volun_RaidSite
            && Q1Rescue.ActivePart()?.site == __instance)
            alsoRemoveWorldObject = false;
    }
}
