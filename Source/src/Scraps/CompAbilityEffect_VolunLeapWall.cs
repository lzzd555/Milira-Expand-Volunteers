using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_VolunTimedDespawn : CompProperties
{
    public int lifespanTicks = 1500;

    public CompProperties_VolunTimedDespawn()
    {
        compClass = typeof(Comp_VolunTimedDespawn);
    }
}

/// <summary>
/// 临时召唤物定时消散组件（用于死侍环形石壁 25 秒后自然坍塌消失）。
/// </summary>
public class Comp_VolunTimedDespawn : ThingComp
{
    public int ticksRemaining = -1;

    public CompProperties_VolunTimedDespawn Props => (CompProperties_VolunTimedDespawn)props;

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (ticksRemaining < 0)
        {
            ticksRemaining = Props.lifespanTicks;
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", -1);
    }

    public override void CompTick()
    {
        base.CompTick();
        if (!parent.Spawned)
        {
            return;
        }
        ticksRemaining--;
        if (ticksRemaining <= 0)
        {
            Map map = parent.Map;
            Vector3 drawPos = parent.DrawPos;
            parent.Destroy(DestroyMode.Vanish);
            if (map != null)
            {
                FleckMaker.ThrowDustPuff(drawPos, map, 1.2f);
            }
        }
    }

    public override string CompInspectStringExtra()
    {
        if (ticksRemaining <= 0)
        {
            return null;
        }
        return "Volunteers.Scrap.WallRemaining".Translate(ticksRemaining.ToStringTicksToPeriod(allowSeconds: true, shortForm: true, canUseDecimals: false));
    }
}

/// <summary>
/// 死侍跃击飞行体：落地对目标造成一次近战伤害，并在其周围升起半径 5 格的空心环形石壁（默认持续 25 秒）。
/// </summary>
public class PawnFlyer_VolunLeapWall : PawnFlyer
{
    public Pawn targetPawn;
    public IntVec3 ringCenter = IntVec3.Invalid;
    public float ringRadius = 5f;
    public int wallDurationTicks = 1500;
    public float fallbackDamage = 26f;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref targetPawn, "targetPawn");
        Scribe_Values.Look(ref ringCenter, "ringCenter", IntVec3.Invalid);
        Scribe_Values.Look(ref ringRadius, "ringRadius", 5f);
        Scribe_Values.Look(ref wallDurationTicks, "wallDurationTicks", 1500);
        Scribe_Values.Look(ref fallbackDamage, "fallbackDamage", 26f);
    }

    protected override void RespawnPawn()
    {
        Pawn caster = FlyingPawn;
        Map map = Map;
        IntVec3 center = ringCenter.IsValid ? ringCenter : Position;

        base.RespawnPawn();

        if (map == null || caster == null)
        {
            return;
        }

        ScrapSounds.Milira_HammerSkill_Landing.PlayAt(Position, map, 0.55f);
        if (targetPawn != null && targetPawn.Spawned && !targetPawn.Dead && targetPawn.Map == map)
        {
            ScrapMovementUtility.ComputePrimaryMeleeDamage(caster, out DamageDef dmgDef, out float dmgAmount, out float ap);
            dmgAmount = Mathf.Max(fallbackDamage, dmgAmount);
            DamageInfo dinfo = new DamageInfo(dmgDef, dmgAmount, ap, -1f, caster, null, caster.equipment?.Primary?.def);
            targetPawn.TakeDamage(dinfo);
            FleckMaker.ThrowMicroSparks(targetPawn.DrawPos, map);
        }

        SpawnHollowRingWalls(center, map);
    }

    private void SpawnHollowRingWalls(IntVec3 center, Map map)
    {
        ThingDef wallDef = VolunDefOf.Volun_ScrapRingWall;
        if (wallDef == null || !center.InBounds(map))
        {
            return;
        }

        float minR = ringRadius - 0.65f;
        float maxR = ringRadius + 0.45f;
        List<IntVec3> ringCells = new List<IntVec3>();

        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, ringRadius + 0.8f, useCenter: false))
        {
            if (!cell.InBounds(map))
            {
                continue;
            }
            float dist = cell.DistanceTo(center);
            if (dist >= minR && dist <= maxR)
            {
                ringCells.Add(cell);
            }
        }

        bool raisedWall = false;
        for (int i = 0; i < ringCells.Count; i++)
        {
            IntVec3 cell = ringCells[i];
            if (cell.Impassable(map) || cell.GetEdifice(map) != null)
            {
                continue;
            }

            // 环格上有单位时轻推一格，避免被石壁卡死
            List<Thing> things = cell.GetThingList(map);
            for (int j = things.Count - 1; j >= 0; j--)
            {
                if (things[j] is Pawn blockingPawn && blockingPawn.Spawned)
                {
                    IntVec3 nudge = ScrapMovementUtility.FindLandingCellNear(cell, center, map, maxRadius: 1);
                    if (nudge.IsValid && nudge != cell)
                    {
                        blockingPawn.Position = nudge;
                        blockingPawn.Notify_Teleported(endCurrentJob: false, resetTweenedPos: false);
                    }
                }
            }

            if (cell.GetFirstPawn(map) != null)
            {
                continue;
            }

            Thing wall = GenSpawn.Spawn(wallDef, cell, map);
            raisedWall |= wall?.Spawned == true;
            Comp_VolunTimedDespawn timer = wall?.TryGetComp<Comp_VolunTimedDespawn>();
            if (timer != null)
            {
                timer.ticksRemaining = wallDurationTicks;
            }
            FleckMaker.ThrowDustPuffThick(cell.ToVector3Shifted(), map, 1.4f, Color.gray);
        }
        if (raisedWall)
        {
            ScrapSounds.PsycastWallraise.PlayAt(center, map);
        }
    }
}

public class CompProperties_AbilityVolunLeapWall : CompProperties_AbilityEffect
{
    public float ringRadius = 5f;
    public int wallDurationTicks = 1500;
    public float fallbackDamage = 26f;

    public CompProperties_AbilityVolunLeapWall()
    {
        compClass = typeof(CompAbilityEffect_VolunLeapWall);
    }
}

/// <summary>
/// 死侍技能——跃击环形壁：跃向 15 格内目标造成一次伤害，并以目标为圆心升起半径 5 空心石壁（持续 25 秒）。
/// </summary>
public class CompAbilityEffect_VolunLeapWall : CompAbilityEffect
{
    public new CompProperties_AbilityVolunLeapWall Props => (CompProperties_AbilityVolunLeapWall)props;

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        base.DrawEffectPreview(target);
        if (target.IsValid)
        {
            GenDraw.DrawRadiusRing(target.Cell, Props.ringRadius);
        }
    }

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

        IntVec3 landCell = ScrapMovementUtility.FindLandingCellNear(victim.Position, caster.Position, map, maxRadius: 2);
        if (!landCell.IsValid)
        {
            return;
        }

        PawnFlyer flyer = ScrapMovementUtility.TryLaunchFlyer(
            caster,
            landCell,
            map,
            VolunDefOf.Volun_LeapWallFlyer,
            launchSound: ScrapSounds.JumpMechLaunch);

        if (flyer is PawnFlyer_VolunLeapWall leapFlyer)
        {
            leapFlyer.targetPawn = victim;
            leapFlyer.ringCenter = victim.Position;
            leapFlyer.ringRadius = Props.ringRadius;
            leapFlyer.wallDurationTicks = Props.wallDurationTicks;
            leapFlyer.fallbackDamage = Props.fallbackDamage;
        }
    }
}
