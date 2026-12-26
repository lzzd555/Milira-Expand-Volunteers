using System;
using AncotLibrary;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_ScrapRoundShield : CompProperties_PhysicalShield
{
    public float blockCost;
    public float counterFraction;
    public float perfectChance;
    public int perfectStunTicks;

    public CompProperties_ScrapRoundShield()
    {
        compClass = typeof(Comp_ScrapRoundShield);
    }
}

public sealed class Comp_ScrapRoundShield : CompPhysicalShield
{
    // 沿用 Ancot 的破盾硬直和重置计时。只把架势设为 0 会在下一 tick 重新回复。
    private static readonly Action<CompPhysicalShield> BreakShield =
        AccessTools.MethodDelegate<Action<CompPhysicalShield>>(AccessTools.DeclaredMethod(typeof(CompPhysicalShield), "Break"));

    public override void Initialize(CompProperties props)
    {
        base.Initialize(props);
        holdShield = true;
    }

    // 近战命中在 Patch_RoundShield 按整次攻击判定。这里只接收直接远程伤害。
    public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        absorbed = false;
        if (!dinfo.Def.isRanged || dinfo.Def.isExplosive || !dinfo.Def.harmsHealth || dinfo.IgnoreArmor)
        {
            return;
        }

        Pawn defender = PawnOwner;
        if (defender == null || !defender.Spawned || defender.def != VolunDefOf.Volun_Scrap_Bodyguard?.race)
        {
            return;
        }
        float angle;
        if (dinfo.Angle >= 0f)
        {
            angle = dinfo.Angle + 180f;
        }
        else if (dinfo.Instigator is { Spawned: true } source && source.Map == defender.Map)
        {
            angle = (source.Position - defender.Position).AngleFlat;
        }
        else
        {
            return;
        }
        absorbed = TryBlock(defender, dinfo.Instigator, angle, melee: false);
    }

    public bool TryParry(Pawn defender, Pawn attacker)
    {
        return TryBlock(defender, attacker, (attacker.Position - defender.Position).AngleFlat, melee: true);
    }

    internal enum Outcome { Miss, Block, Perfect }

    // 两段互斥区间，只抽一次。完美格挡是额外的绝对概率，不是普通成功后的二次判定。
    internal static Outcome Resolve(float roll, float normal, float perfect)
    {
        if (roll < normal)
        {
            return Outcome.Block;
        }
        return roll < normal + perfect ? Outcome.Perfect : Outcome.Miss;
    }

    private bool TryBlock(Pawn defender, Thing source, float angle, bool melee)
    {
        if (ShieldState != An_ShieldState.Active || defender.Downed || !defender.Awake()
            || defender.stances.stunner.Stunned)
        {
            return false;
        }
        float halfArc = parent.GetStatValue(AncotDefOf.Ancot_PhysicalShieldBlockAngle) * 0.5f;
        if (Mathf.Abs(Mathf.DeltaAngle(defender.Rotation.AsAngle, angle)) > halfArc)
        {
            return false;
        }

        var settings = (CompProperties_ScrapRoundShield)props;
        StatDef chance = melee ? AncotDefOf.Ancot_PhysicalShieldBlockChance_Melee
                               : AncotDefOf.Ancot_PhysicalShieldBlockChance_Ranged;
        Outcome outcome = Resolve(Rand.Value, parent.GetStatValue(chance), melee ? settings.perfectChance : 0f);
        if (outcome == Outcome.Miss)
        {
            return false;
        }

        defender.mindState.lastHarmTick = Find.TickManager.TicksGame;
        if (!melee)
        {
            defender.mindState.lastRangedHarmTick = Find.TickManager.TicksGame;
        }
        impactAngleVect = Vector3Utility.HorizontalVectorFromAngle(angle + 180f);
        // Ancot 的格挡与破盾特效都自带金属弹开声，破盾时只触发后者。
        if (outcome == Outcome.Perfect || Stamina > settings.blockCost)
        {
            blockEffecter.Spawn().Trigger(defender, source ?? defender);
        }
        if (outcome == Outcome.Perfect && source is Pawn attacker)
        {
            SoundDefOf.MetalHitImportant.PlayAt(defender.Position, defender.Map);
            MoteMaker.ThrowText(defender.DrawPos, defender.Map, "Volunteers.Scrap.PerfectBlock".Translate(), Color.yellow, 1.9f);
            ApplyCounter(defender, attacker, settings);
        }
        else
        {
            MoteMaker.ThrowText(defender.DrawPos, defender.Map, "Ancot.TextMote_Block".Translate(), 1.9f);
            Drain(this, defender, settings.blockCost);
        }
        return true;
    }

    private static void ApplyCounter(Pawn defender, Pawn attacker, CompProperties_ScrapRoundShield settings)
    {
        if (attacker.HostileTo(defender))
        {
            attacker.stances?.stunner?.StunFor(settings.perfectStunTicks, defender, addBattleLog: false);
        }

        CompPhysicalShield other = FindShield(attacker);
        if (other != null && other.Stamina > 0f && other.ticksToReset <= 0)
        {
            Drain(other, attacker, other.MaxStamina * settings.counterFraction);
        }
    }

    private static CompPhysicalShield FindShield(Pawn pawn)
    {
        if (pawn.apparel != null)
        {
            foreach (Apparel apparel in pawn.apparel.WornApparel)
            {
                if (apparel.TryGetComp<CompPhysicalShield>() is { } shield)
                {
                    return shield;
                }
            }
        }
        return pawn.TryGetComp<CompPhysicalShield>();
    }

    private static void Drain(CompPhysicalShield shield, Pawn owner, float amount)
    {
        shield.Stamina = Mathf.Max(0f, shield.Stamina - amount);
        if (shield.Stamina <= 0f)
        {
            BreakShield(shield);
            shield.breakEffecter.Spawn().Trigger(owner, owner);
            ScrapSounds.BuildingDestroyed_Metal_Small.PlayAt(owner.Position, owner.Map);
            MoteMaker.ThrowText(owner.DrawPos, owner.Map, "Ancot.TextMote_Break".Translate(), Color.red, 1.9f);
        }
    }
}
