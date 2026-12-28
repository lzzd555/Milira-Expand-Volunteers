using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_AbilityVolunNetcast : CompProperties_AbilityEffect
{
    public float radius = 7f;
    public int durationTicks = 300;

    public CompProperties_AbilityVolunNetcast()
    {
        compClass = typeof(CompAbilityEffect_VolunNetcast);
    }
}

/// <summary>
/// 捕网使范围内所有单位的移动能力降至 0%，包括施法者。
/// </summary>
public class CompAbilityEffect_VolunNetcast : CompAbilityEffect
{
    public new CompProperties_AbilityVolunNetcast Props => (CompProperties_AbilityVolunNetcast)props;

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
        if (map == null || !target.Cell.InBounds(map) || VolunDefOf.Volun_NetBound == null)
        {
            return;
        }

        ScrapSounds.Milira_Shot_StunImpulse.PlayAt(caster.Position, map, 0.65f);
        map.GetComponent<MapComponent_VolunDeployments>().Launch(parent.def, caster, target.Cell);
    }

    internal static void Land(Map map, IntVec3 center, CompProperties_AbilityVolunNetcast settings)
    {
        HediffDef netDef = VolunDefOf.Volun_NetBound;
        if (netDef == null)
        {
            return;
        }

        FleckMaker.ThrowDustPuffThick(center.ToVector3Shifted(), map, 2.2f, UnityEngine.Color.gray);
        FleckMaker.ThrowMicroSparks(center.ToVector3Shifted(), map);

        // 移动能力归零可能让单位倒地并掉落物品，先收集目标，避免遍历时修改格内列表。
        HashSet<Pawn> affected = new HashSet<Pawn>();
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, settings.radius, useCenter: true))
        {
            if (!cell.InBounds(map))
            {
                continue;
            }
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Pawn p && !p.Dead && p.health?.hediffSet != null)
                {
                    affected.Add(p);
                }
            }
        }

        if (affected.Count > 0)
        {
            SoundDefOf.EnergyShield_AbsorbDamage.PlayAt(center, map, 0.65f);
        }
        foreach (Pawn p in affected)
        {
            Hediff existing = p.health.hediffSet.GetFirstHediffOfDef(netDef);
            if (existing == null)
            {
                existing = HediffMaker.MakeHediff(netDef, p);
                p.health.AddHediff(existing);
            }
            HediffComp_Disappears disappears = existing.TryGetComp<HediffComp_Disappears>();
            if (disappears != null)
            {
                disappears.ticksToDisappear = settings.durationTicks;
            }
        }
    }
}
