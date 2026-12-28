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
/// 第一段只移动保镖。接触后两人同步推进，由被劫持者落地回调结算。
/// </summary>
public class PawnFlyer_VolunHijackCharge : PawnFlyer
{
    private enum Phase { Legacy, Approach, Escort, Impact }

    private Phase phase;
    private Pawn partner;
    private int carryDistance = 7;
    private IntVec3 explosionCell = IntVec3.Invalid;
    private float explosionRadius = 2.9f;
    private int explosionDamage = 28;
    private float explosionArmorPen = 0.25f;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref phase, "hijackPhase", Phase.Legacy);
        Scribe_References.Look(ref partner, "hijackPartner");
        Scribe_Values.Look(ref carryDistance, "carryDistance", 7);
        Scribe_Values.Look(ref explosionCell, "explosionCell", IntVec3.Invalid);
        Scribe_Values.Look(ref explosionRadius, "explosionRadius", 2.9f);
        Scribe_Values.Look(ref explosionDamage, "explosionDamage", 28);
        Scribe_Values.Look(ref explosionArmorPen, "explosionArmorPen", 0.25f);
    }

    internal static void Begin(Pawn caster, Pawn victim, CompProperties_AbilityVolunHijackCharge props)
    {
        Map map = caster.Map;
        IntVec3 origin = caster.Position;
        ScrapSounds.JumpMechLaunch.PlayAt(origin, map);
        var flyer = Launch(caster, victim.Position, Phase.Approach);
        flyer.partner = victim;
        flyer.carryDistance = props.carryDistance;
        flyer.explosionRadius = props.explosionRadius;
        flyer.explosionDamage = props.explosionDamage;
        flyer.explosionArmorPen = props.explosionArmorPen;
        // 缩短近距离接敌时间，避免原版最短滞空时间让目标走出抓取范围。
        flyer.ticksFlightTime = Mathf.Max(3, Mathf.CeilToInt(origin.DistanceTo(victim.Position) * 2f));
    }

    private static PawnFlyer_VolunHijackCharge Launch(Pawn pawn, IntVec3 dest, Phase phase)
    {
        Map map = pawn.Map;
        var flyer = (PawnFlyer_VolunHijackCharge)MakeFlyer(VolunDefOf.Volun_HijackFlyer, pawn, dest, null, null);
        flyer.phase = phase;
        GenSpawn.Spawn(flyer, dest, map, flyer.Rotation);
        return flyer;
    }

    protected override void RespawnPawn()
    {
        Pawn pawn = FlyingPawn;
        Map map = Map;
        base.RespawnPawn();

        if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map != map)
        {
            return;
        }
        switch (phase)
        {
            case Phase.Approach:
                TryGrab(pawn, partner);
                break;
            case Phase.Impact:
                Impact(partner, pawn, pawn.Position, map);
                break;
            case Phase.Legacy: // 旧档中只有保镖是自定义飞行体。
                Impact(pawn, null, explosionCell.IsValid ? explosionCell : pawn.Position, map);
                break;
        }
    }

    private void TryGrab(Pawn caster, Pawn victim)
    {
        // 只追上冲锋期间移动一格的原目标。失去接触时保镖原地结束，不隔墙抓取。
        if (caster.Downed || !CompAbilityEffect_VolunHijackCharge.CanReach(caster, victim)
            || !caster.Position.AdjacentTo8WayOrInside(victim.Position))
        {
            return;
        }
        Map map = caster.Map;
        IntVec3 contact = victim.Position;
        if (caster.Position != contact)
        {
            caster.Position = contact;
            caster.Notify_Teleported(endCurrentJob: false);
        }
        Vector3 dir = Direction(startVec.ToIntVec3(), contact, caster.Rotation);
        IntVec3 end = ScrapMovementUtility.TraceRayLastStandable(contact, dir, carryDistance, map);
        victim.stances?.stunner?.StunFor(90, caster, addBattleLog: false);
        ScrapSounds.Metal_Drop.PlayAt(contact, map);
        FleckMaker.ThrowMicroSparks(contact.ToVector3Shifted(), map);
        if (end == contact)
        {
            IntVec3 behind = ScrapMovementUtility.TraceRayLastStandable(contact, -dir, 1, map);
            if (behind != contact && behind.GetFirstPawn(map) == null)
            {
                caster.Position = behind;
                caster.Notify_Teleported(endCurrentJob: false);
            }
            Impact(caster, victim, contact, map);
            return;
        }

        // 保镖紧贴目标身后，两个原版容器各自负责保存、恢复征召和工作队列。
        List<IntVec3> path = GenSight.BresenhamCellsBetween(contact, end);
        IntVec3 rear = path[path.Count - 2];
        if (!JumpUtility.ValidJumpTarget(caster, map, rear))
        {
            rear = end;
        }
        var passenger = Launch(victim, end, Phase.Impact);
        passenger.partner = caster;
        passenger.explosionRadius = explosionRadius;
        passenger.explosionDamage = explosionDamage;
        passenger.explosionArmorPen = explosionArmorPen;
        if (rear != contact)
        {
            var escort = Launch(caster, rear, Phase.Escort);
            // 提前一帧回图，确保受击回调可读取攻击者所在地图。
            escort.ticksFlightTime = Mathf.Max(1, passenger.ticksFlightTime - 1);
        }
    }

    internal static Vector3 Direction(IntVec3 origin, IntVec3 contact, Rot4 fallback)
    {
        return (contact == origin ? fallback.FacingCell : contact - origin).ToVector3().normalized;
    }

    private void Impact(Pawn caster, Pawn victim, IntVec3 cell, Map map)
    {
        if (!cell.InBounds(map))
        {
            return;
        }
        var ignored = new List<Thing>(2);
        if (caster != null)
        {
            ignored.Add(caster);
        }
        if (victim != null)
        {
            // 直接钝击与波及伤害互斥，不依赖爆炸扩散到达的时间。
            ignored.Add(victim);
            var damage = new DamageInfo(DamageDefOf.Blunt, explosionDamage, explosionArmorPen,
                angle: Direction(startVec.ToIntVec3(), cell, caster?.Rotation ?? Rot4.North).ToAngleFlat(),
                instigator: caster, weapon: caster?.equipment?.Primary?.def, intendedTarget: victim);
            victim.TakeDamage(damage);
        }
        GenExplosion.DoExplosion(cell, map, explosionRadius, DamageDefOf.Bomb, caster,
            explosionDamage, explosionArmorPen, ignoredThings: ignored);
    }
}

/// <summary>
/// 保镖技能——劫持冲撞：选中 5 格内敌人，携带其突进 7 格并在终点引爆。
/// </summary>
public class CompAbilityEffect_VolunHijackCharge : CompAbilityEffect
{
    public new CompProperties_AbilityVolunHijackCharge Props => (CompProperties_AbilityVolunHijackCharge)props;

    internal static bool CanReach(Pawn caster, Pawn victim)
    {
        return caster != null && caster.Spawned && !caster.Dead && victim != null && victim != caster
            && victim.Spawned && !victim.Dead && victim.Map == caster.Map && victim.HostileTo(caster)
            && JumpUtility.ValidJumpTarget(caster, caster.Map, victim.Position)
            && GenSight.LineOfSight(caster.Position, victim.Position, caster.Map, skipFirstCell: true)
            && ScrapMovementUtility.TraceToCell(caster.Position, victim.Position, caster.Map) == victim.Position;
    }

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        return CanReach(parent?.pawn, target.Pawn) && base.Valid(target, throwMessages);
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        base.DrawEffectPreview(target);
        Pawn caster = parent?.pawn;
        if (!CanReach(caster, target.Pawn))
        {
            return;
        }
        Vector3 dir = PawnFlyer_VolunHijackCharge.Direction(caster.Position, target.Cell, caster.Rotation);
        IntVec3 end = ScrapMovementUtility.TraceRayLastStandable(target.Cell, dir, Props.carryDistance, caster.Map);
        GenDraw.DrawTargetHighlight(end);
        GenDraw.DrawRadiusRing(end, Props.explosionRadius);
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);
        if (CanReach(parent?.pawn, target.Pawn))
        {
            PawnFlyer_VolunHijackCharge.Begin(parent.pawn, target.Pawn, Props);
        }
    }
}
