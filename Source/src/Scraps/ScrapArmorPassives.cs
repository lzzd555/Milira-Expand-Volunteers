using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class StatPart_DeathstrokeCooldown : StatPart
{
    internal const float PeakSpeedHealth = 0.30f;

    private static float CooldownFactor(StatRequest req)
    {
        if (req.Thing is not Pawn pawn || pawn.def != VolunDefOf.Volun_Scrap_Deathstroke?.race
            || pawn.health?.summaryHealth == null || VolunDefOf.Volun_Scrap_DeathstrokeArmor == null
            || !ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_DeathstrokeArmor))
        {
            return 1f;
        }

        float health = pawn.health.summaryHealth.SummaryHealthPercent;
        return Mathf.Lerp(0.60f, 1f, Mathf.InverseLerp(PeakSpeedHealth, 1f, health));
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

// 只监听受伤时的阈值变化，查看面板或查询属性不会触发音效。
public sealed class Comp_DeathstrokeArmorSound : ThingComp
{
    private bool aboveThreshold;

    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = false;
        aboveThreshold = parent is Pawn pawn && pawn.health.summaryHealth.SummaryHealthPercent
            > StatPart_DeathstrokeCooldown.PeakSpeedHealth;
    }

    public override void PostPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        if (aboveThreshold && totalDamageDealt > 0f && parent is Pawn { Spawned: true, Dead: false } pawn
            && pawn.health.summaryHealth.SummaryHealthPercent <= StatPart_DeathstrokeCooldown.PeakSpeedHealth
            && ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_DeathstrokeArmor))
        {
            SoundDefOf.Power_OnSmall.PlayAt(pawn.Position, pawn.Map);
        }
    }
}

// Only attached to the Sapper race. Absorb explosive damage before wound and armor processing.
public class Comp_SapperBlastProtection : ThingComp
{
    private int nextProtectionSoundTick;

    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = dinfo.Def.isExplosive && parent is Pawn pawn
            && VolunDefOf.Volun_Scrap_SapperArmor != null
            && ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_SapperArmor);
        if (absorbed && parent.Spawned && Find.TickManager.TicksGame >= nextProtectionSoundTick)
        {
            SoundDefOf.MetalHitImportant.PlayAt(parent.Position, parent.Map, 0.75f);
            nextProtectionSoundTick = Find.TickManager.TicksGame + 15;
        }
    }
}
