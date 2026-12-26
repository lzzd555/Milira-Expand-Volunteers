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
    public ThingDef requiredArmor;
    public ThingDef requiredRamWeapon;

    public CompProperties_VolunMomentum()
    {
        compClass = typeof(Comp_VolunMomentum);
    }
}

/// <summary>
/// 甲胄骑兵动能系统（PLAN §2.3）：
/// - 仅当穿戴指定冲锋甲（无需头盔）时积累与维持动能，提供最高 +5.0 移速；脱下护甲立即清零；
/// - 拥有动能期间，仅当装备指定冲锋骑枪时被动对前方 135°、范围 1.5 内敌人造成近战伤害与体型曲线击退（非攻击动作），每次命中消耗 20% 动能；
/// - 满动能且装备冲锋骑枪时可主动施放快速直线冲锋，对路径上全部敌人造成伤害与击退。
/// </summary>
public class Comp_VolunMomentum : ThingComp
{
    private float momentum;
    private IntVec3 lastCell = IntVec3.Invalid;
    private Vector3 lastMoveDir = Vector3.forward;
    private readonly Dictionary<int, int> hitCooldownByPawnId = new Dictionary<int, int>();
    private int nextImpactSoundTick;
    private int nextReadySoundTick;

    public CompProperties_VolunMomentum Props => (CompProperties_VolunMomentum)props;

    public ThingDef RequiredArmorDef => Props.requiredArmor ?? VolunDefOf.Volun_Scrap_CuirassierArmor;

    public ThingDef RequiredLanceDef => Props.requiredRamWeapon ?? VolunDefOf.Volun_Weapon_ScrapChargeLance;

    public float Momentum => momentum;

    public bool IsFullMomentum => momentum >= 0.99f;

    public bool HasRequiredArmor(Pawn pawn) => ScrapMilianUtility.IsWearingApparel(pawn, RequiredArmorDef);

    public bool HasRequiredLance(Pawn pawn) => ScrapMilianUtility.HasEquippedWeapon(pawn, RequiredLanceDef);

    public float CurrentMoveSpeedBonus =>
        parent is Pawn pawn && HasRequiredArmor(pawn) ? momentum * Props.maxMoveSpeedBonus : 0f;

    public void ConsumeAllMomentum(Pawn pawn)
    {
        momentum = 0f;
        SyncMomentumHediff(pawn);
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (parent != null)
        {
            lastCell = parent.Position;
        }
        if (parent is Pawn pawn && pawn.abilities != null && VolunDefOf.Volun_Ability_CuirassierCharge != null
            && pawn.abilities.GetAbility(VolunDefOf.Volun_Ability_CuirassierCharge) == null)
        {
            pawn.abilities.GainAbility(VolunDefOf.Volun_Ability_CuirassierCharge);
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

        if (!HasRequiredArmor(pawn))
        {
            if (momentum > 0f)
            {
                momentum = 0f;
            }
            SyncMomentumHediff(pawn);
            lastCell = pawn.Position;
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
        bool isCastingAbility = pawn.CurJobDef == JobDefOf.CastAbilityOnThing
            || pawn.CurJobDef == JobDefOf.CastAbilityOnWorldTile
            || pawn.stances?.curStance is Stance_Warmup;

        bool wasFull = IsFullMomentum;
        if (isMoving)
        {
            float gainPerTick = 1f / Mathf.Max(1f, Props.fullChargeSeconds * 60f);
            momentum = Mathf.Clamp01(momentum + gainPerTick);
            if (momentum >= 0.995f)
            {
                momentum = 1f;
            }
        }
        else if (!isCastingAbility)
        {
            float decayPerTick = 1f / Mathf.Max(1f, Props.decaySeconds * 60f);
            momentum = Mathf.Clamp01(momentum - decayPerTick);
        }

        if (isMoving && momentum >= Props.ramMinMomentum && HasRequiredLance(pawn) && pawn.IsHashIntervalTick(3))
        {
            TryPerformRam(pawn);
        }

        // 先结算本 tick 的撞击消耗，避免刚提示蓄满就失去动能。
        if (!wasFull && IsFullMomentum && Find.TickManager.TicksGame >= nextReadySoundTick)
        {
            ScrapSounds.Milira_BeepA.PlayAt(pawn.Position, pawn.Map, 0.3f);
            nextReadySoundTick = Find.TickManager.TicksGame + 120;
        }

        if (pawn.IsHashIntervalTick(15))
        {
            SyncMomentumHediff(pawn);
        }
    }

    // 主动冲锋和被动冲撞共用单机限频，同一批受击者只响一次。
    internal void PlayRamImpact(Pawn target)
    {
        int now = Find.TickManager.TicksGame;
        if (now >= nextImpactSoundTick)
        {
            ScrapSounds.MeleeHit_BionicPunch.PlayAt(target.Position, target.Map, 1.6f);
            nextImpactSoundTick = now + 8;
        }
    }

    private void TryPerformRam(Pawn caster)
    {
        Map map = caster.Map;
        if (map == null || lastMoveDir.sqrMagnitude < 0.001f || !HasRequiredArmor(caster) || !HasRequiredLance(caster))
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
            PlayRamImpact(target);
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
        if (parent is not Pawn pawn)
        {
            return null;
        }
        if (!HasRequiredArmor(pawn))
        {
            return "Volunteers.Scrap.MomentumNeedArmor".Translate(RequiredArmorDef?.LabelCap ?? string.Empty);
        }
        int pct = Mathf.RoundToInt(momentum * 100f);
        if (!HasRequiredLance(pawn))
        {
            return "Volunteers.Scrap.MomentumInspectNoLance".Translate(
                pct.Named("PCT"),
                CurrentMoveSpeedBonus.ToString("0.0").Named("BONUS"),
                (RequiredLanceDef?.LabelCap ?? TaggedString.Empty).Named("WEAPON"));
        }
        return "Volunteers.Scrap.MomentumInspect".Translate(pct.Named("PCT"), CurrentMoveSpeedBonus.ToString("0.0").Named("BONUS"));
    }
}
