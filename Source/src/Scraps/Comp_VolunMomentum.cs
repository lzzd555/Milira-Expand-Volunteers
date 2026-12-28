using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_VolunMomentum : CompProperties
{
    public float fullChargeSeconds = 5f;
    public float decaySeconds = 2f;
    public float maxMoveSpeedBonus = 6.7f;
    public float ramRange = 2.5f;
    public float ramConeDegrees = 135f;
    public float ramMinMomentum = 0.20f;
    public int ramRecoveryTicks = 30;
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
/// - 冲锋甲承担固定移速修正，动能提供线性加速，卸甲清零；
/// - 持枪移动时撞击并击退前方敌人，按被撞者的体型消耗动能；
/// - 满动能且装备冲锋骑枪时可主动施放快速直线冲锋，对路径上全部敌人造成伤害与击退。
/// </summary>
public class Comp_VolunMomentum : ThingComp
{
    private float momentum;
    private int resumeChargeTick;
    private IntVec3 lastCell = IntVec3.Invalid;
    private Vector3 lastMoveDir = Vector3.forward;
    private readonly Dictionary<int, int> hitCooldownByPawnId = new Dictionary<int, int>();
    private readonly List<Pawn> ramTargets = new List<Pawn>();
    private int nextImpactSoundTick;
    private int nextReadySoundTick;

    public CompProperties_VolunMomentum Props => (CompProperties_VolunMomentum)props;

    public ThingDef RequiredArmorDef => Props.requiredArmor ?? VolunDefOf.Volun_Scrap_CuirassierArmor;

    public ThingDef RequiredLanceDef => Props.requiredRamWeapon ?? VolunDefOf.Volun_Weapon_ScrapChargeLance;

    public float Momentum => momentum;

    public bool IsFullMomentum => momentum >= 1f;

    public int MomentumPercent => IsFullMomentum ? 100 : Mathf.Min(99, Mathf.RoundToInt(momentum * 100f));

    public bool HasRequiredArmor(Pawn pawn) => ScrapMilianUtility.IsWearingApparel(pawn, RequiredArmorDef);

    public bool HasRequiredLance(Pawn pawn) => ScrapMilianUtility.HasEquippedWeapon(pawn, RequiredLanceDef);

    // 未征召（包括暂时失去带宽）时，待机和普通行走仍持枪。搬运、作业等沿用原版规则。
    public override bool WantHoldWeapon(Pawn pawn)
    {
        JobDef job = pawn.CurJobDef;
        return (job == JobDefOf.Wait || job == JobDefOf.Wait_Wander ||
                job == JobDefOf.Goto || job == JobDefOf.GotoWander)
            && pawn.Spawned && !pawn.DeadOrDowned && pawn.GetPosture() == PawnPosture.Standing
            && HasRequiredLance(pawn);
    }

    public float CurrentMoveSpeedBonus =>
        parent is Pawn pawn && HasRequiredArmor(pawn)
            ? Props.maxMoveSpeedBonus * momentum : 0f;

    public void ConsumeAllMomentum(Pawn pawn)
    {
        momentum = 0f;
        resumeChargeTick = 0;
        SyncMomentumHediff(pawn);
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        if (parent != null)
        {
            lastCell = parent.Position;
        }
        if (parent is not Pawn pawn) return;
        SyncMomentumHediff(pawn);
        if (pawn.abilities != null && VolunDefOf.Volun_Ability_CuirassierCharge != null
            && pawn.abilities.GetAbility(VolunDefOf.Volun_Ability_CuirassierCharge) == null)
        {
            pawn.abilities.GainAbility(VolunDefOf.Volun_Ability_CuirassierCharge);
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref momentum, "momentum", 0f);
        Scribe_Values.Look(ref resumeChargeTick, "volunResumeChargeTick");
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
            ConsumeAllMomentum(pawn);
            return;
        }

        if (!HasRequiredArmor(pawn))
        {
            ConsumeAllMomentum(pawn);
            lastCell = pawn.Position;
            return;
        }

        IntVec3 currentCell = pawn.Position;
        bool enteredCell = lastCell.IsValid && currentCell != lastCell
            && lastCell.DistanceToSquared(currentCell) <= 2;
        bool isMoving = pawn.pather != null && pawn.pather.MovingNow;
        if (enteredCell || isMoving)
        {
            Vector3 delta = enteredCell ? (currentCell - lastCell).ToVector3()
                : (pawn.pather.nextCell - currentCell).ToVector3();
            delta.y = 0f;
            if (delta.sqrMagnitude > 0.001f)
            {
                lastMoveDir = delta.normalized;
            }
        }
        lastCell = currentCell;

        bool isCastingAbility = pawn.CurJobDef == JobDefOf.CastAbilityOnThing
            || pawn.CurJobDef == JobDefOf.CastAbilityOnWorldTile
            || pawn.stances?.curStance is Stance_Warmup;

        bool wasFull = IsFullMomentum;
        // Do not gain charge between closely spaced hits. Stopping still drains momentum.
        if (isMoving && Find.TickManager.TicksGame >= resumeChargeTick)
        {
            float gainPerTick = 1f / Mathf.Max(1f, Props.fullChargeSeconds * 60f);
            momentum = Mathf.Clamp01(momentum + gainPerTick);
            if (momentum >= 0.99999f)
            {
                momentum = 1f;
            }
        }
        else if (!isMoving && !isCastingAbility)
        {
            float decayPerTick = 1f / Mathf.Max(1f, Props.decaySeconds * 60f);
            momentum = Mathf.Clamp01(momentum - decayPerTick);
        }

        // An attack job may stop pathing as soon as the last step finishes.
        if ((enteredCell || (isMoving && pawn.IsHashIntervalTick(3)))
            && momentum >= Props.ramMinMomentum && HasRequiredLance(pawn))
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
        Vector3 casterPos = ScrapMovementUtility.MovementPosition(caster);

        ramTargets.Clear();
        // Include pawns partway through a diagonal step. The exact radius is checked below.
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(casterPos.ToIntVec3(), Props.ramRange + 2.2f, useCenter: true))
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
                    if (!ramTargets.Contains(p))
                    {
                        ramTargets.Add(p);
                    }
                }
            }
        }

        for (int i = 0; i < ramTargets.Count; i++)
        {
            if (momentum < Props.ramMinMomentum)
            {
                break;
            }
            Pawn target = ramTargets[i];
            if (!target.Spawned || target.Dead || target.Map != map)
            {
                continue;
            }
            if (hitCooldownByPawnId.TryGetValue(target.thingIDNumber, out int expireTick) && nowTick < expireTick)
            {
                continue;
            }

            Vector3 toTarget = ScrapMovementUtility.MovementPosition(target) - casterPos;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist > Props.ramRange || !GenSight.LineOfSight(caster.Position, target.Position, map))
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
            float cost = RamCost(target.BodySize);
            PlayRamImpact(target);
            StrikeAndPush(target, map, dinfo, lastMoveDir, Props.knockbackExponent);

            momentum = Mathf.Max(0f, momentum - cost);
            resumeChargeTick = nowTick + Props.ramRecoveryTicks + 1;
            SyncMomentumHediff(caster);
        }
        ramTargets.Clear();
    }

    // Linear between the three design points (size, fraction): (0, 0), (1, 1/3), (4, 1).
    internal static float RamCost(float bodySize) => bodySize <= 1f
        ? Mathf.Clamp01(bodySize) / 3f
        : Mathf.Lerp(1f / 3f, 1f, Mathf.InverseLerp(1f, 4f, bodySize));

    public static int ComputeKnockbackCells(float bodySize, float exponent = -0.9f)
    {
        float clampedBody = Mathf.Max(0.05f, bodySize);
        return Mathf.Clamp(Mathf.RoundToInt(3f * Mathf.Pow(clampedBody, exponent)), 1, 5);
    }

    internal static void StrikeAndPush(Pawn target, Map map, DamageInfo hit, Vector3 direction, float exponent)
    {
        IntVec3 origin = target.Position;
        FleckMaker.ThrowMicroSparks(ScrapMovementUtility.MovementPosition(target), map);
        target.TakeDamage(hit);
        if (target.Dead || !target.Spawned || target.Map != map || target.Position != origin)
        {
            return;
        }
        int cells = ComputeKnockbackCells(target.BodySize, exponent);
        IntVec3 dest = ScrapMovementUtility.TraceRayLastStandable(origin, direction, cells, map);
        if (dest != origin && JumpUtility.ValidJumpTarget(target, map, dest))
        {
            ScrapMovementUtility.TryLaunchFlyer(target, dest, map, VolunDefOf.Volun_RamKnockbackFlyer);
        }
    }

    internal void SyncMomentumHediff(Pawn pawn)
    {
        HediffDef def = VolunDefOf.Volun_Momentum;
        if (pawn?.health?.hediffSet == null || def == null)
        {
            return;
        }
        Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
        if (pawn.Dead || !HasRequiredArmor(pawn))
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
        // 原版自动移除严重度为零的状态。显示和移速均直接取真实动能。
        existing.Severity = Mathf.Max(0.0001f, momentum);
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
        int pct = MomentumPercent;
        string speed = CurrentMoveSpeedBonus.ToString("+0.0;-0.0;0.0");
        if (!HasRequiredLance(pawn))
        {
            return "Volunteers.Scrap.MomentumInspectNoLance".Translate(
                pct.Named("PCT"),
                speed.Named("BONUS"),
                (RequiredLanceDef?.LabelCap ?? TaggedString.Empty).Named("WEAPON"));
        }
        return "Volunteers.Scrap.MomentumInspect".Translate(pct.Named("PCT"), speed.Named("BONUS"));
    }
}
