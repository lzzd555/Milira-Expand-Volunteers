using RimWorld;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

public class CompProperties_AbilityVolunGrapple : CompProperties_AbilityEffect
{
    public int stunTicks = 60;

    public CompProperties_AbilityVolunGrapple()
    {
        compClass = typeof(CompAbilityEffect_VolunGrapple);
    }
}

/// <summary>
/// 钩索技能：将 30 格内目标单位勾拽至施法者身旁并施加短暂硬直。
/// </summary>
public class CompAbilityEffect_VolunGrapple : CompAbilityEffect
{
    public new CompProperties_AbilityVolunGrapple Props => (CompProperties_AbilityVolunGrapple)props;

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        if (!base.Valid(target, throwMessages))
        {
            return false;
        }
        Pawn caster = parent?.pawn;
        Pawn targetPawn = target.Pawn;
        if (caster == null || targetPawn == null || targetPawn == caster || !targetPawn.Spawned || targetPawn.Dead || targetPawn.Map != caster.Map)
        {
            return false;
        }
        if (targetPawn.Downed)
        {
            return false;
        }
        return true;
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);
        Pawn caster = parent?.pawn;
        Pawn victim = target.Pawn;
        Map map = caster?.Map;
        if (caster == null || victim == null || map == null)
        {
            return;
        }

        IntVec3 pullCell = ScrapMovementUtility.FindLandingCellNear(caster.Position, victim.Position, map, maxRadius: 2);
        if (!pullCell.IsValid)
        {
            return;
        }

        FleckMaker.ThrowMicroSparks(victim.DrawPos, map);
        SoundDefOf.TrapSpring.PlayOneShot(new TargetInfo(caster.Position, map));

        ScrapMovementUtility.TryLaunchFlyer(victim, pullCell, map);
        if (Props.stunTicks > 0 && victim.stances?.stunner != null)
        {
            victim.stances.stunner.StunFor(Props.stunTicks, caster, addBattleLog: false);
        }
    }
}
