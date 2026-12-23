using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class StatPart_DeathstrokeCooldown : StatPart
{
    private static float CooldownFactor(StatRequest req)
    {
        if (req.Thing is not Pawn pawn || pawn.def != VolunDefOf.Volun_Scrap_Deathstroke?.race
            || pawn.health?.summaryHealth == null || VolunDefOf.Volun_Scrap_DeathstrokeArmor == null
            || !ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_DeathstrokeArmor))
        {
            return 1f;
        }

        float health = pawn.health.summaryHealth.SummaryHealthPercent;
        return Mathf.Lerp(0.60f, 1f, Mathf.InverseLerp(0.30f, 1f, health));
    }

    public override void TransformValue(StatRequest req, ref float val)
    {
        val *= CooldownFactor(req);
    }

    public override string ExplanationPart(StatRequest req)
    {
        float factor = CooldownFactor(req);
        return factor < 1f ? $"{VolunDefOf.Volun_Scrap_DeathstrokeArmor.LabelCap} ×{factor.ToStringPercent()}" : null;
    }
}

// Only attached to the Sapper race. Absorb explosive damage before wound and armor processing.
public class Comp_SapperBlastProtection : ThingComp
{
    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = dinfo.Def.isExplosive && parent is Pawn pawn
            && VolunDefOf.Volun_Scrap_SapperArmor != null
            && ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_SapperArmor);
    }
}
