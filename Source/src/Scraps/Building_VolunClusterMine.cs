using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 爆破手集群临时地雷：仅对施放阵营的敌人触发爆炸，30 秒（1800 tick）后自动消散。
/// </summary>
public class Building_VolunClusterMine : Building
{
    public int ticksRemaining = 1800;
    public Faction ownerFaction;
    public float explosionRadius = 2.4f;
    public int explosionDamage = 24;
    public float explosionArmorPen = 0.25f;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", 1800);
        Scribe_References.Look(ref ownerFaction, "ownerFaction");
        Scribe_Values.Look(ref explosionRadius, "explosionRadius", 2.4f);
        Scribe_Values.Look(ref explosionDamage, "explosionDamage", 24);
        Scribe_Values.Look(ref explosionArmorPen, "explosionArmorPen", 0.25f);
    }

    protected override void Tick()
    {
        base.Tick();
        if (!Spawned)
        {
            return;
        }

        ticksRemaining--;
        if (ticksRemaining <= 0)
        {
            Map map = Map;
            UnityEngine.Vector3 drawPos = DrawPos;
            Destroy(DestroyMode.Vanish);
            if (map != null)
            {
                FleckMaker.ThrowMicroSparks(drawPos, map);
            }
            return;
        }

        if (this.IsHashIntervalTick(5) && HasHostileTrigger(Map))
        {
            Detonate();
        }
    }

    private bool HasHostileTrigger(Map map)
    {
        if (map == null)
        {
            return false;
        }

        foreach (IntVec3 cell in GenRadial.RadialCellsAround(Position, 0.9f, useCenter: true))
        {
            if (!cell.InBounds(map))
            {
                continue;
            }
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Pawn p && !p.Dead && p.Spawned && IsHostileTarget(p))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool IsHostileTarget(Pawn p)
    {
        Faction refFaction = ownerFaction ?? Faction;
        if (refFaction == null)
        {
            return p.HostileTo(Faction.OfPlayer);
        }
        return p.Faction != refFaction && p.HostileTo(refFaction);
    }

    private void Detonate()
    {
        Map map = Map;
        IntVec3 center = Position;
        Faction instigatorFaction = ownerFaction ?? Faction;
        Destroy(DestroyMode.Vanish);

        if (map != null && center.InBounds(map))
        {
            GenExplosion.DoExplosion(
                center: center,
                map: map,
                radius: explosionRadius,
                damType: DamageDefOf.Bomb,
                instigator: null,
                damAmount: explosionDamage,
                armorPenetration: explosionArmorPen,
                intendedTarget: null,
                weapon: null,
                projectile: null,
                postExplosionSpawnThingDef: null,
                postExplosionSpawnChance: 0f,
                postExplosionSpawnThingCount: 1,
                postExplosionGasType: null,
                applyDamageToExplosionCellsNeighbors: false,
                preExplosionSpawnThingDef: null,
                preExplosionSpawnChance: 0f,
                preExplosionSpawnThingCount: 1,
                chanceToStartFire: 0f,
                damageFalloff: true,
                direction: null,
                ignoredThings: null,
                affectedAngle: null,
                doVisualEffects: true,
                propagationSpeed: 1f,
                excludeRadius: 0f,
                doSoundEffects: true,
                postExplosionSpawnThingDefWater: null,
                screenShakeFactor: 1f,
                flammabilityChanceCurve: null,
                overrideCells: null);
            _ = instigatorFaction;
        }
    }

    public override string GetInspectString()
    {
        string baseStr = base.GetInspectString();
        string remain = "Volunteers.Scrap.MineRemaining".Translate(
            ticksRemaining.ToStringTicksToPeriod(allowSeconds: true, shortForm: true, canUseDecimals: false));
        return baseStr.NullOrEmpty() ? remain : baseStr + "\n" + remain;
    }
}
