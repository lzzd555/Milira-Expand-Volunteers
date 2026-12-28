using System;
using AncotLibrary;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_ScrapRoundShield : CompProperties_PhysicalShield
{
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
    // Ancot 在消耗率属性之外还会按盾牌利器护甲应用一次修正。
    private static readonly Func<CompPhysicalShield, float> ArmorCostFactor =
        AccessTools.MethodDelegate<Func<CompPhysicalShield, float>>(AccessTools.DeclaredPropertyGetter(typeof(CompPhysicalShield), "staminaConsumeFactor"));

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
        absorbed = TryBlock(defender, dinfo.Instigator, angle, null, dinfo.Amount, dinfo.ArmorPenetrationInt);
    }

    internal bool TryParry(Pawn defender, Verb_MeleeAttack attack)
    {
        Pawn attacker = attack.CasterPawn;
        return TryBlock(defender, attacker, (attacker.Position - defender.Position).AngleFlat, attack);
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

    // 近战前缀会拦下整次命中。仅普通格挡时按本次实际攻击部位和武器计算主伤害，
    // 沿用原版伤害浮动与 Ancot 蓄力倍率，不再次执行攻击、触发特效或枚举追加伤害。
    private float NormalBlockCost(Verb_MeleeAttack attack, float damage, float penetration)
    {
        if (attack != null)
        {
            Pawn attacker = attack.CasterPawn;
            float amount = attack.verbProps.AdjustedMeleeDamageAmount(attack, attacker);
            penetration = attack.verbProps.AdjustedArmorPenetration(attack, attacker);
            damage = Rand.Range(amount * 0.8f, amount * 1.2f);
            if (attack is Verb_MeleeAttackDamage_Charged charged)
            {
                damage *= charged.ChargedDamageFactor();
                penetration *= charged.ChargedArmorPenetrationFactor();
            }
            damage = Mathf.Max(1f, damage);
        }
        StatDef rate = attack != null ? AncotDefOf.Ancot_PhysicalShieldStaminaCost_Melee
                                      : AncotDefOf.Ancot_PhysicalShieldStaminaCost_Ranged;
        float cap = MaxStamina * parent.GetStatValue(AncotDefOf.Ancot_PhysicalShieldStaminaCostThershold);
        return Mathf.Clamp(damage * Mathf.Max(0f, penetration) * parent.GetStatValue(rate) * ArmorCostFactor(this), 0f, cap);
    }

    private bool TryBlock(Pawn defender, Thing source, float angle, Verb_MeleeAttack attack,
        float damage = 0f, float penetration = 0f)
    {
        bool melee = attack != null;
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

        float cost = outcome == Outcome.Block ? NormalBlockCost(attack, damage, penetration) : 0f;
        defender.mindState.lastHarmTick = Find.TickManager.TicksGame;
        if (!melee)
        {
            defender.mindState.lastRangedHarmTick = Find.TickManager.TicksGame;
        }
        impactAngleVect = Vector3Utility.HorizontalVectorFromAngle(angle + 180f);
        // Ancot 的格挡与破盾特效都自带金属弹开声，破盾时只触发后者。
        if (outcome == Outcome.Perfect || Stamina > cost)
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
            Drain(this, defender, cost);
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
