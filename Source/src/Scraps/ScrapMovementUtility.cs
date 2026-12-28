using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安位移、弹道选点与近战伤害计算辅助。
/// </summary>
public static class ScrapMovementUtility
{
    public static IntVec3 FindLandingCellNear(IntVec3 origin, IntVec3 preferToward, Map map, int maxRadius = 2)
    {
        if (map == null || !origin.InBounds(map))
        {
            return IntVec3.Invalid;
        }

        IntVec3 bestUnoccupied = IntVec3.Invalid;
        float bestUnoccupiedDist = float.MaxValue;
        IntVec3 bestFallback = IntVec3.Invalid;
        float bestFallbackDist = float.MaxValue;

        foreach (IntVec3 cell in GenRadial.RadialCellsAround(origin, maxRadius, useCenter: false))
        {
            if (!cell.InBounds(map) || !cell.Standable(map) || cell.Impassable(map))
            {
                continue;
            }
            float dist = cell.DistanceToSquared(preferToward);
            if (cell.GetFirstPawn(map) == null)
            {
                if (dist < bestUnoccupiedDist)
                {
                    bestUnoccupiedDist = dist;
                    bestUnoccupied = cell;
                }
            }
            else if (dist < bestFallbackDist)
            {
                bestFallbackDist = dist;
                bestFallback = cell;
            }
        }

        return bestUnoccupied.IsValid ? bestUnoccupied : bestFallback;
    }

    public static IntVec3 TraceRayLastStandable(IntVec3 start, Vector3 normalizedDir, int maxCells, Map map)
    {
        if (map == null || !start.InBounds(map) || maxCells <= 0)
        {
            return start;
        }

        Vector3 dir = new Vector3(normalizedDir.x, 0f, normalizedDir.z);
        if (dir.sqrMagnitude < 0.0001f)
        {
            return start;
        }
        // Round the displacement, not the absolute position. Truncating a vector from
        // a cell corner used to make short diagonal pushes vanish in one direction.
        dir = dir.normalized * maxCells;
        IntVec3 end = start + new IntVec3(Mathf.RoundToInt(dir.x), 0, Mathf.RoundToInt(dir.z));
        return TraceToCell(start, end, map);
    }

    public static IntVec3 TraceToCell(IntVec3 start, IntVec3 end, Map map)
    {
        IntVec3 lastValid = start;
        foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(start, end))
        {
            if (cell == start)
            {
                continue;
            }
            if (!cell.InBounds(map) || !cell.Standable(map) || cell.Impassable(map)
                || cell.GetEdifice(map) is Building_Door { Open: false })
            {
                break;
            }
            lastValid = cell;
        }

        return lastValid;
    }

    // Rendering can lag behind simulation or stop entirely outside the viewport.
    public static Vector3 MovementPosition(Pawn pawn)
    {
        Vector3 center = pawn.Position.ToVector3Shifted();
        var path = pawn.pather;
        if (path != null && path.MovingNow && path.nextCell.IsValid
            && path.nextCell.DistanceToSquared(pawn.Position) <= 2)
        {
            return Vector3.Lerp(center, path.nextCell.ToVector3Shifted(), path.MovePercentage);
        }
        return center;
    }

    public static PawnFlyer TryLaunchFlyer(
        Pawn pawn,
        IntVec3 dest,
        Map map,
        ThingDef flyerDef = null,
        SoundDef landSound = null,
        SoundDef launchSound = null)
    {
        if (pawn == null || map == null || !dest.IsValid || !dest.InBounds(map))
        {
            return null;
        }

        IntVec3 origin = pawn.Position;
        ThingDef resolvedDef = flyerDef ?? ThingDefOf.PawnFlyer;
        PawnFlyer flyer = PawnFlyer.MakeFlyer(resolvedDef, pawn, dest, null, landSound);
        if (flyer != null)
        {
            GenSpawn.Spawn(flyer, dest, map);
            launchSound?.PlayAt(origin, map);
            return flyer;
        }

        pawn.Position = dest;
        pawn.Notify_Teleported(endCurrentJob: true, resetTweenedPos: false);
        return null;
    }

    public static void ComputePrimaryMeleeDamage(
        Pawn caster,
        out DamageDef damageDef,
        out float damageAmount,
        out float armorPen)
    {
        damageDef = DamageDefOf.Blunt;
        damageAmount = 14f;
        armorPen = 0.15f;

        if (caster == null)
        {
            return;
        }

        ThingWithComps primary = caster.equipment?.Primary;
        var tools = primary?.def?.tools;
        if (tools == null || tools.Count == 0)
        {
            tools = caster.def?.tools;
        }

        Tool bestTool = null;
        if (tools != null && tools.Count > 0)
        {
            bestTool = tools.OrderByDescending(t => t.power).FirstOrDefault();
        }

        if (bestTool != null)
        {
            float meleeFactor = caster.GetStatValue(StatDefOf.MeleeDamageFactor);
            damageAmount = Mathf.Max(1f, bestTool.power * Mathf.Max(0.25f, meleeFactor));
            armorPen = bestTool.armorPenetration >= 0f
                ? bestTool.armorPenetration
                : Mathf.Max(0.05f, bestTool.power * 0.015f);

            ToolCapacityDef cap = bestTool.capacities?.FirstOrDefault();
            if (cap != null)
            {
                ManeuverDef maneuver = DefDatabase<ManeuverDef>.AllDefsListForReading
                    .FirstOrDefault(m => m.requiredCapacity == cap && m.verb?.meleeDamageDef != null);
                if (maneuver != null)
                {
                    damageDef = maneuver.verb.meleeDamageDef;
                }
            }
        }
    }
}
