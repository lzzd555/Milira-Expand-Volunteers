using RimWorld;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

public class CompProperties_AbilityVolunClusterMines : CompProperties_AbilityEffect
{
    public float radius = 7f;
    public int spacing = 3;
    public int mineDurationTicks = 1800;
    public float explosionRadius = 2.4f;
    public int explosionDamage = 24;
    public float explosionArmorPen = 0.25f;

    public CompProperties_AbilityVolunClusterMines()
    {
        compClass = typeof(CompAbilityEffect_VolunClusterMines);
    }
}

/// <summary>
/// 爆破手技能——集群布雷：在 35 格内选定中心，于半径 7 区域内以间隔 3 布设临时地雷（持续 30 秒）。
/// </summary>
public class CompAbilityEffect_VolunClusterMines : CompAbilityEffect
{
    public new CompProperties_AbilityVolunClusterMines Props => (CompProperties_AbilityVolunClusterMines)props;

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        base.DrawEffectPreview(target);
        if (target.IsValid)
        {
            GenDraw.DrawRadiusRing(target.Cell, Props.radius);
        }
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);
        Pawn caster = parent?.pawn;
        Map map = caster?.Map;
        ThingDef mineDef = VolunDefOf.Volun_ScrapClusterMine;
        if (caster == null || map == null || mineDef == null || !target.Cell.InBounds(map))
        {
            return;
        }

        int step = Props.spacing > 0 ? Props.spacing : 3;
        int rInt = UnityEngine.Mathf.FloorToInt(Props.radius);
        float rSq = Props.radius * Props.radius;

        SoundDefOf.TrapArm.PlayOneShot(new TargetInfo(target.Cell, map));

        for (int dx = -rInt; dx <= rInt; dx += step)
        {
            for (int dz = -rInt; dz <= rInt; dz += step)
            {
                if (dx * dx + dz * dz > rSq)
                {
                    continue;
                }
                IntVec3 cell = target.Cell + new IntVec3(dx, 0, dz);
                if (!cell.InBounds(map) || !cell.Standable(map) || cell.GetEdifice(map) != null)
                {
                    continue;
                }
                if (cell.GetFirstThing(map, mineDef) != null)
                {
                    continue;
                }

                if (GenSpawn.Spawn(mineDef, cell, map) is Building_VolunClusterMine mine)
                {
                    mine.SetFaction(caster.Faction);
                    mine.ownerFaction = caster.Faction;
                    mine.ticksRemaining = Props.mineDurationTicks;
                    mine.explosionRadius = Props.explosionRadius;
                    mine.explosionDamage = Props.explosionDamage;
                    mine.explosionArmorPen = Props.explosionArmorPen;
                    FleckMaker.ThrowMicroSparks(mine.DrawPos, map);
                }
            }
        }
    }
}
