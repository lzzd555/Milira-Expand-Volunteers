using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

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
        if (map == null || VolunDefOf.Volun_ScrapClusterMine == null || !target.Cell.InBounds(map))
        {
            return;
        }

        SoundDef shot = caster.equipment?.Primary?.def.Verbs.FirstOrDefault()?.soundCast;
        shot.PlayAt(caster.Position, map, 0.7f);
        map.GetComponent<MapComponent_VolunDeployments>().Launch(parent.def, caster, target.Cell);
    }

    private static bool CanPlace(Map map, IntVec3 cell) =>
        cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null &&
        cell.GetFirstThing(map, VolunDefOf.Volun_ScrapClusterMine) == null;

    internal static List<IntVec3> Scatter(Map map, IntVec3 center, CompProperties_AbilityVolunClusterMines settings)
    {
        var cells = new List<IntVec3>();
        int step = settings.spacing > 0 ? settings.spacing : 3;
        int rInt = UnityEngine.Mathf.FloorToInt(settings.radius);
        float rSq = settings.radius * settings.radius;
        for (int dx = -rInt; dx <= rInt; dx += step)
        {
            for (int dz = -rInt; dz <= rInt; dz += step)
            {
                if (dx * dx + dz * dz > rSq)
                {
                    continue;
                }
                IntVec3 cell = center + new IntVec3(dx, 0, dz);
                if (CanPlace(map, cell))
                {
                    cells.Add(cell);
                }
            }
        }
        return cells;
    }

    internal static void Land(Map map, IntVec3 center, List<IntVec3> cells, Faction owner,
        CompProperties_AbilityVolunClusterMines settings)
    {
        SoundDefOf.TrapArm.PlayAt(center, map);
        foreach (IntVec3 cell in cells)
        {
            // 两发集群弹可能重叠，着地时再次检查，不覆盖已落地的地雷和建筑。
            if (CanPlace(map, cell) && GenSpawn.Spawn(VolunDefOf.Volun_ScrapClusterMine, cell, map)
                is Building_VolunClusterMine mine)
            {
                mine.SetFaction(owner);
                mine.ownerFaction = owner;
                mine.ticksRemaining = settings.mineDurationTicks;
                mine.explosionRadius = settings.explosionRadius;
                mine.explosionDamage = settings.explosionDamage;
                mine.explosionArmorPen = settings.explosionArmorPen;
                FleckMaker.ThrowMicroSparks(mine.DrawPos, map);
                mine.CheckForTrigger();
            }
        }
    }
}
