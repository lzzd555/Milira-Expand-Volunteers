using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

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
/// 捕网技能：在目标点半径 7 格内对敌对单位施加 5 秒禁移状态（MoveSpeed = 0%）。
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
        if (caster == null || map == null || !target.Cell.InBounds(map))
        {
            return;
        }

        FleckMaker.ThrowDustPuffThick(target.Cell.ToVector3Shifted(), map, 2.2f, UnityEngine.Color.gray);
        FleckMaker.ThrowMicroSparks(target.Cell.ToVector3Shifted(), map);
        SoundDefOf.TrapSpring.PlayOneShot(new TargetInfo(target.Cell, map));

        HediffDef netDef = VolunDefOf.Volun_NetBound;
        if (netDef == null)
        {
            return;
        }

        HashSet<Pawn> affected = new HashSet<Pawn>();
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(target.Cell, Props.radius, useCenter: true))
        {
            if (!cell.InBounds(map))
            {
                continue;
            }
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is not Pawn p || p == caster || p.Dead || p.health?.hediffSet == null)
                {
                    continue;
                }
                if (!p.HostileTo(caster))
                {
                    continue;
                }
                if (!affected.Add(p))
                {
                    continue;
                }

                Hediff existing = p.health.hediffSet.GetFirstHediffOfDef(netDef);
                if (existing == null)
                {
                    existing = HediffMaker.MakeHediff(netDef, p);
                    p.health.AddHediff(existing);
                }
                HediffComp_Disappears disappears = existing.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                {
                    disappears.ticksToDisappear = Props.durationTicks;
                }
            }
        }
    }
}
