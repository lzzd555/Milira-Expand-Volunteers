using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

// 旧档中的 II 型可能从未有过技能。GainAbility 会保留已存在的技能及其冷却。
public sealed class Comp_ScrapSignalJammer : ThingComp
{
    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        AbilityDef ability = VolunDefOf.Volun_Ability_SignalDisruption;
        if (parent is Pawn pawn && ability != null)
        {
            pawn.abilities ??= new Pawn_AbilityTracker(pawn);
            pawn.abilities.GainAbility(ability);
        }
    }
}

public class CompProperties_AbilitySignalDisruption : CompProperties_AbilityEffect
{
    public float radius;
    public int durationTicks;
    public int immunityTicks;

    public CompProperties_AbilitySignalDisruption()
    {
        compClass = typeof(CompAbilityEffect_SignalDisruption);
    }
}

public class CompAbilityEffect_SignalDisruption : CompAbilityEffect
{
    private CompProperties_AbilitySignalDisruption Settings => (CompProperties_AbilitySignalDisruption)props;

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        base.DrawEffectPreview(target);
        if (target.IsValid)
        {
            GenDraw.DrawRadiusRing(target.Cell, Settings.radius);
            foreach (Comp_DroneSignal signal in Targets(target))
            {
                Pawn unit = signal.parent as Pawn ?? (signal.parent as Apparel)?.Wearer;
                if (unit != null && !unit.Fogged() && !unit.IsHiddenFromPlayer())
                {
                    GenDraw.DrawTargetHighlight(unit);
                }
            }
        }
    }

    public override bool AICanTargetNow(LocalTargetInfo target)
    {
        return base.AICanTargetNow(target) && Targets(target).Any();
    }

    private IEnumerable<Comp_DroneSignal> Targets(LocalTargetInfo target)
    {
        Pawn caster = parent.pawn;
        Map map = caster?.Map;
        if (map == null || !target.IsValid || !target.Cell.InBounds(map))
        {
            yield break;
        }

        foreach (Thing thing in GenRadial.RadialDistinctThingsAround(target.Cell, map, Settings.radius, useCenter: true))
        {
            if (thing is not Pawn pawn || pawn.Dead || !pawn.HostileTo(caster))
            {
                continue;
            }

            if (pawn.RaceProps.body?.defName == "Milira_FloatUnit" && pawn.stances?.stunner != null
                && pawn.TryGetComp<Comp_DroneSignal>() is { CanDisrupt: true } unit)
            {
                yield return unit;
            }

            if (pawn.apparel == null)
            {
                continue;
            }
            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel.TryGetComp<Comp_DroneSignal>() is { CanDisrupt: true } drone)
                {
                    yield return drone;
                }
            }
        }
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);
        Pawn caster = parent.pawn;
        Map map = caster?.Map;
        if (map == null || !target.IsValid || !target.Cell.InBounds(map))
        {
            return;
        }

        // 先收集目标，避免施放特效时修改正在遍历的格内列表。
        var targets = Targets(target).ToList();
        DamageDefOf.EMP.soundExplosion?.PlayOneShot(new TargetInfo(target.Cell, map));
        FleckMaker.ThrowLightningGlow(target.Cell.ToVector3Shifted(), map, Settings.radius);
        foreach (Comp_DroneSignal signal in targets)
        {
            signal.Disrupt(caster, Settings.durationTicks, Settings.immunityTicks);
            FleckMaker.ThrowMicroSparks(signal.parent.PositionHeld.ToVector3Shifted(), map);
        }
    }
}
