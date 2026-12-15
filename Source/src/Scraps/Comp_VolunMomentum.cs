using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_VolunMomentum : CompProperties
{
    public float fullChargeSeconds = 5f;
    public float decaySeconds = 2f;
    public float maxMoveSpeedBonus = 5.0f;
    public float ramRange = 1.5f;
    public float ramConeDegrees = 135f;
    public float ramMinMomentum = 0.20f;
    public float ramMomentumLoss = 0.20f;
    public float knockbackExponent = -0.9f;
    public int perTargetCooldownTicks = 25;

    public CompProperties_VolunMomentum()
    {
        compClass = typeof(Comp_VolunMomentum);
    }
}

/// <summary>
/// 甲胄骑兵动能系统（PLAN §2.3）：
/// - 持续移动 5 秒积满 100% 动能，停下后快速衰减；
/// - 移速随动能线性提高，满动能 +5.0；
/// - 冲撞前进方向 135°、范围 1.5 内敌人造成一次当前武器近战伤害 + 体型曲线击退（round(bodySize^-0.9)），
///   每次命中削减 20% 动能，不额外结算撞墙伤害。
/// </summary>
public class Comp_VolunMomentum : ThingComp
{
    private float momentum;
    private IntVec3 lastCell = IntVec3.Invalid;
    private Vector3 lastMoveDir = Vector3.forward;
    private readonly Dictionary<int, int> hitCooldownByPawnId = new Dictionary<int, int>();

    public CompProperties_VolunMomentum Props => (CompProperties_VolunMomentum)props;

    public float Momentum => momentum;

    public float CurrentMoveSpeedBonus => momentum * Props.maxMoveSpeedBonus;

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (parent != null)
        {
            lastCell = parent.Position;
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref momentum, "momentum", 0f);
        Scribe_Values.Look(ref lastCell, "lastCell", IntVec3.Invalid);
        Scribe_Values.Look(ref lastMoveDir, "lastMoveDir", Vector3.forward);
    }

    public override void CompTick()
    {
        base.CompTick();
        if (parent is not Pawn pawn)
        {
            return;
        }
        if (!pawn.Spawned || pawn.Dead || pawn.Downed)
        {
            momentum = 0f;
            SyncMomentumHediff(pawn);
            return;
        }

        IntVec3 currentCell = pawn.Position;
        if (lastCell.IsValid && currentCell != lastCell)
        {
            Vector3 delta = (currentCell - lastCell).ToVector3();
            delta.y = 0f;
            if (delta.sqrMagnitude > 0.001f)
            {
                lastMoveDir = delta.normalized;
            }
        }
        lastCell = currentCell;

        bool isMoving = pawn.pather != null && pawn.pather.MovingNow;
        if (isMoving)
        {
            float gainPerTick = 1f / Mathf.Max(1f, Props.fullChargeSeconds * 60f);
            momentum = Mathf.Clamp01(momentum + gainPerTick);
        }
        else
        {
            float decayPerTick = 1f / Mathf.Max(1f, Props.decaySeconds * 60f);
            momentum = Mathf.Clamp01(momentum - decayPerTick);
        }

        if (isMoving && momentum >= Props.ramMinMomentum && pawn.IsHashIntervalTick(3))
        {
            TryPerformRam(pawn);
        }

        if (pawn.IsHashIntervalTick(15))
        {
            SyncMomentumHediff(pawn);
        }
    }

    private void TryPerformRam(Pawn caster)
    {
        Map map = caster.Map;
        if (map == null || lastMoveDir.sqrMagnitude < 0.001f)
        {
            return;
        }

        int nowTick = Find.TickManager.TicksGame;
        float cosHalfCone = Mathf.Cos(Props.ramConeDegrees * 0.5f * Mathf.Deg2Rad);
        Vector3 casterPos = caster.DrawPos;

        List<Pawn> candidates = new List<Pawn>();
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(caster.Position, Props.ramRange + 0.5f, useCenter: true))
        {
            if (!cell.InBounds(map))
            {
                continue;
            }
            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Pawn p && p != caster && !p.Dead && p.Spawned && p.HostileTo(caster))
                {
                    if (!candidates.Contains(p))
                    {
                        candidates.Add(p);
                    }
                }
            }
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (momentum < Props.ramMinMomentum)
            {
                break;
            }
            Pawn target = candidates[i];
            if (hitCooldownByPawnId.TryGetValue(target.thingIDNumber, out int expireTick) && nowTick < expireTick)
            {
                continue;
            }

            Vector3 toTarget = target.DrawPos - casterPos;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist > Props.ramRange + 0.35f)
            {
                continue;
            }
            if (dist > 0.05f && Vector3.Dot(lastMoveDir, toTarget / dist) < cosHalfCone)
            {
                continue;
            }

            hitCooldownByPawnId[target.thingIDNumber] = nowTick + Props.perTargetCooldownTicks;

            ScrapMovementUtility.ComputePrimaryMeleeDamage(caster, out DamageDef dmgDef, out float dmgAmount, out float ap);
            DamageInfo dinfo = new DamageInfo(dmgDef, dmgAmount, ap, -1f, caster, null, caster.equipment?.Primary?.def);
            target.TakeDamage(dinfo);
            FleckMaker.ThrowMicroSparks(target.DrawPos, map);

            int knockbackCells = ComputeKnockbackCells(target.BodySize, Props.knockbackExponent);
            if (knockbackCells > 0 && !target.Dead && target.Spawned)
            {
                IntVec3 knockDest = ScrapMovementUtility.TraceRayLastStandable(target.Position, lastMoveDir, knockbackCells, map);
                if (knockDest.IsValid && knockDest != target.Position)
                {
                    target.Position = knockDest;
                    target.Notify_Teleported(endCurrentJob: false, resetTweenedPos: false);
                }
            }

            momentum = Mathf.Max(0f, momentum - Props.ramMomentumLoss);
            SyncMomentumHediff(caster);
        }
    }

    public static int ComputeKnockbackCells(float bodySize, float exponent = -0.9f)
    {
        float clampedBody = Mathf.Max(0.05f, bodySize);
        return Mathf.Max(0, Mathf.RoundToInt(Mathf.Pow(clampedBody, exponent)));
    }

    private void SyncMomentumHediff(Pawn pawn)
    {
        HediffDef def = VolunDefOf.Volun_Momentum;
        if (pawn?.health?.hediffSet == null || def == null)
        {
            return;
        }
        Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
        if (momentum <= 0.01f || pawn.Dead)
        {
            if (existing != null)
            {
                pawn.health.RemoveHediff(existing);
            }
            return;
        }
        if (existing == null)
        {
            existing = HediffMaker.MakeHediff(def, pawn);
            pawn.health.AddHediff(existing);
        }
        existing.Severity = Mathf.Max(0.02f, momentum);
    }

    public override string CompInspectStringExtra()
    {
        if (parent is not Pawn)
        {
            return null;
        }
        int pct = Mathf.RoundToInt(momentum * 100f);
        return "Volunteers.Scrap.MomentumInspect".Translate(pct.Named("PCT"), CurrentMoveSpeedBonus.ToString("0.0").Named("BONUS"));
    }
}
