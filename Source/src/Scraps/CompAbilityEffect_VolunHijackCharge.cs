using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_AbilityVolunHijackCharge : CompProperties_AbilityEffect
{
    public int carryDistance = 7;
    public float explosionRadius = 2.9f;
    public int explosionDamage = 28;
    public float explosionArmorPen = 0.25f;

    public CompProperties_AbilityVolunHijackCharge()
    {
        compClass = typeof(CompAbilityEffect_VolunHijackCharge);
    }
}

/// <summary>
/// 保镖劫持冲撞飞行体：落地后在终点引爆，并豁免施法者自身免受爆炸伤害。
/// </summary>
public class PawnFlyer_VolunHijackCharge : PawnFlyer
{
    public IntVec3 explosionCell = IntVec3.Invalid;
    public float explosionRadius = 2.9f;
    public int explosionDamage = 28;
    public float explosionArmorPen = 0.25f;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref explosionCell, "explosionCell", IntVec3.Invalid);
        Scribe_Values.Look(ref explosionRadius, "explosionRadius", 2.9f);
        Scribe_Values.Look(ref explosionDamage, "explosionDamage", 28);
        Scribe_Values.Look(ref explosionArmorPen, "explosionArmorPen", 0.25f);
    }

    protected override void RespawnPawn()
    {
        Pawn caster = FlyingPawn;
        Map map = Map;
        IntVec3 blastCell = explosionCell.IsValid ? explosionCell : Position;

        base.RespawnPawn();

        if (map != null && blastCell.InBounds(map))
        {
            List<Thing> ignored = caster != null ? new List<Thing> { caster } : null;
            GenExplosion.DoExplosion(
                center: blastCell,
                map: map,
                radius: explosionRadius,
                damType: DamageDefOf.Bomb,
                instigator: caster,
                damAmount: explosionDamage,
                armorPenetration: explosionArmorPen,
                ignoredThings: ignored);
        }
    }
}

/// <summary>
/// 保镖技能——劫持冲撞：选中 5 格内敌人，携带其突进 7 格并在终点引爆。
/// </summary>
public class CompAbilityEffect_VolunHijackCharge : CompAbilityEffect
{
    public new CompProperties_AbilityVolunHijackCharge Props => (CompProperties_AbilityVolunHijackCharge)props;

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        if (!base.Valid(target, throwMessages))
        {
            return false;
        }
        Pawn caster = parent?.pawn;
        Pawn victim = target.Pawn;
        if (caster == null || victim == null || victim == caster || !victim.Spawned || victim.Dead || victim.Map != caster.Map)
        {
            return false;
        }
        return victim.HostileTo(caster);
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

        Vector3 dir = (victim.Position - caster.Position).ToVector3();
        if (dir.sqrMagnitude < 0.001f)
        {
            dir = caster.Rotation.FacingCell.ToVector3();
        }
        dir.y = 0f;
        dir.Normalize();

        IntVec3 victimDest = ScrapMovementUtility.TraceRayLastStandable(victim.Position, dir, Props.carryDistance, map);
        IntVec3 casterDest = ScrapMovementUtility.FindLandingCellNear(victimDest, caster.Position, map, maxRadius: 2);
        if (!casterDest.IsValid)
        {
            casterDest = victimDest;
        }

        if (victim.stances?.stunner != null)
        {
            victim.stances.stunner.StunFor(90, caster, addBattleLog: false);
        }

        ScrapMovementUtility.TryLaunchFlyer(victim, victimDest, map, launchSound: ScrapSounds.Metal_Drop);
        PawnFlyer casterFlyer = ScrapMovementUtility.TryLaunchFlyer(
            caster,
            casterDest,
            map,
            VolunDefOf.Volun_HijackFlyer,
            launchSound: ScrapSounds.JumpMechLaunch);

        if (casterFlyer is PawnFlyer_VolunHijackCharge hijackFlyer)
        {
            hijackFlyer.explosionCell = victimDest;
            hijackFlyer.explosionRadius = Props.explosionRadius;
            hijackFlyer.explosionDamage = Props.explosionDamage;
            hijackFlyer.explosionArmorPen = Props.explosionArmorPen;
        }
    }
}
