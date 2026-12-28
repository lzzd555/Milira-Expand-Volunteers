using System.Collections.Generic;
using System.Reflection;
using AncotLibrary;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

// 命中和闪避已结算、主伤害和附加伤害尚未生成时，按每个受击目标判定一次。
[HarmonyPatch]
public static class Patch_RoundShield
{
    public static IEnumerable<MethodBase> TargetMethods()
    {
        // AOE 沿用原版伤害入口，Combo 沿用 Effecter 的入口。
        foreach (var type in new[] { typeof(Verb_MeleeAttackDamage), typeof(Verb_MeleeAttackDamage_Charged),
                     typeof(Verb_MeleeAttackDamage_Effecter), typeof(Verb_MeleeAttackDamage_HitPointPriority) })
        {
            yield return AccessTools.DeclaredMethod(type, "ApplyMeleeDamageToTarget", new[] { typeof(LocalTargetInfo) });
        }
    }

    public static bool Prefix(Verb_MeleeAttack __instance, LocalTargetInfo target, ref DamageWorker.DamageResult __result)
    {
        Pawn defender = target.Pawn;
        if (defender?.apparel == null || defender.def != VolunDefOf.Volun_Scrap_Bodyguard?.race || !defender.Spawned)
        {
            return true;
        }

        Pawn attacker = __instance.CasterPawn;
        if (attacker == null || attacker == defender || !attacker.Spawned || attacker.Map != defender.Map)
        {
            return true;
        }
        foreach (Apparel item in defender.apparel.WornApparel)
        {
            if (item.TryGetComp<Comp_ScrapRoundShield>() is { } shield && shield.TryParry(defender, __instance))
            {
                // 原版只在 maneuver 和 tool 齐全时创建可标记为偏转的战斗日志。
                __result = new DamageWorker.DamageResult
                {
                    hitThing = defender,
                    deflected = __instance.maneuver != null && __instance.tool != null,
                    deflectedByMetalArmor = true
                };
                return false;
            }
        }
        return true;
    }
}
