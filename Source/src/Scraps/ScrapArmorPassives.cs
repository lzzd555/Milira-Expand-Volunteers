using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class StatPart_DeathstrokeCooldown : StatPart
{
    internal const float PeakSpeedHealth = 0.30f;

    internal static bool Active(Pawn pawn)
    {
        return pawn?.health?.summaryHealth != null && pawn.def == VolunDefOf.Volun_Scrap_Deathstroke?.race
            && VolunDefOf.Volun_Scrap_DeathstrokeArmor != null
            && ScrapMilianUtility.IsWearingApparel(pawn, VolunDefOf.Volun_Scrap_DeathstrokeArmor);
    }

    internal static float CooldownFactor(Pawn pawn)
    {
        if (!Active(pawn)) return 1f;
        float health = pawn.health.summaryHealth.SummaryHealthPercent;
        return Mathf.Lerp(0.60f, 1f, Mathf.InverseLerp(PeakSpeedHealth, 1f, health));
    }

    public override void TransformValue(StatRequest req, ref float val)
    {
        val *= CooldownFactor(req.Thing as Pawn);
    }

    public override string ExplanationPart(StatRequest req)
    {
        float factor = CooldownFactor(req.Thing as Pawn);
        return factor < 1f ? $"{VolunDefOf.Volun_Scrap_DeathstrokeArmor.LabelCap} ×{factor.ToStringPercent()}" : null;
    }
}

// Display only. The stat part above remains the sole source of the cooldown bonus.
public sealed class Hediff_DeathstrokeDrive : HediffWithComps
{
    public override string LabelInBrackets =>
        "Volunteers.Scrap.DeathstrokeCooldown".Translate(StatPart_DeathstrokeCooldown.CooldownFactor(pawn).ToStringPercent());

    internal static void Sync(Pawn pawn)
    {
        HediffDef def = VolunDefOf.Volun_DeathstrokeDrive;
        if (def == null || pawn?.health?.hediffSet == null) return;
        Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(def);
        if (!pawn.Dead && StatPart_DeathstrokeCooldown.Active(pawn))
        {
            if (current == null) pawn.health.AddHediff(def);
        }
        else if (current != null)
        {
            pawn.health.RemoveHediff(current);
        }
    }
}

public sealed class Comp_DeathstrokeArmorStatus : ThingComp
{
    public override void Notify_Equipped(Pawn pawn) => Hediff_DeathstrokeDrive.Sync(pawn);
    public override void Notify_Unequipped(Pawn pawn) => Hediff_DeathstrokeDrive.Sync(pawn);
}

// 只监听受伤时的阈值变化，查看面板或查询属性不会触发音效。
public sealed class Comp_DeathstrokeArmorSound : ThingComp
{
    private bool aboveThreshold;

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        // Existing saves and flyer landings do not fire an equip event.
        Hediff_DeathstrokeDrive.Sync(parent as Pawn);
    }

    public override void CompTickRare() => Hediff_DeathstrokeDrive.Sync(parent as Pawn);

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
