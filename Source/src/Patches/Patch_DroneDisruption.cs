using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

// Ancot 在推进射击（含连射）前检查 CanShoot。只限制命中的无人机装备。
[HarmonyPatch("AncotLibrary.CompTurretGun_Custom", "CanShoot", MethodType.Getter)]
public static class Patch_DroneDisruption
{
    [HarmonyPostfix]
    public static void Postfix(ThingComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Apparel apparel && apparel.TryGetComp<Comp_DroneSignal>()?.Disrupted == true)
        {
            __result = false;
        }
    }
}
