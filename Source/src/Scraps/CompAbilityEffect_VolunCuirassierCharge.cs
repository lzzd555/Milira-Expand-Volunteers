using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_AbilityVolunCuirassierCharge : CompProperties_AbilityEffect
{
    public float hitRadius = 2.5f;
    public float damageMultiplier = 1.35f;
    public float minMomentum = 1f;
    public float knockbackExponent = -0.9f;

    public CompProperties_AbilityVolunCuirassierCharge()
    {
        compClass = typeof(CompAbilityEffect_VolunCuirassierCharge);
    }
}

/// <summary>
/// 甲胄骑兵快速冲锋飞行体：贴地沿直线高速突进，对路径上全部敌对单位造成伤害与体型曲线击退。
/// </summary>
public partial class PawnFlyer_VolunCuirassierCharge : PawnFlyer
{
    public Vector3 chargeDir = Vector3.forward;
    public Vector3 prevPos = Vector3.zero;
    public float hitRadius = 2.5f;
    public float damageMultiplier = 1.35f;
    public float knockbackExponent = -0.9f;
    private List<int> hitPawnIds = new List<int>();

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref chargeDir, "chargeDir", Vector3.forward);
        Scribe_Values.Look(ref prevPos, "prevPos", Vector3.zero);
        Scribe_Values.Look(ref hitRadius, "hitRadius", 2.5f);
        Scribe_Values.Look(ref damageMultiplier, "damageMultiplier", 1.35f);
        Scribe_Values.Look(ref knockbackExponent, "knockbackExponent", -0.9f);
        Scribe_Collections.Look(ref hitPawnIds, "hitPawnIds", LookMode.Value);
        hitPawnIds ??= new List<int>();
    }

    protected override void TickInterval(int delta)
    {
        Pawn caster = FlyingPawn;
        Map map = Map;

        base.TickInterval(delta);

        if (Destroyed || !Spawned || map == null || caster == null)
        {
            return;
        }

        Vector3 curPos = DrawPos;
        curPos.y = 0f;
        if (prevPos == Vector3.zero)
        {
            prevPos = new Vector3(startVec.x, 0f, startVec.z);
        }

        SweepSegment(prevPos, curPos, caster, map, chargeDir, hitRadius, damageMultiplier, knockbackExponent, hitPawnIds);
        prevPos = curPos;
        FleckMaker.ThrowDustPuff(DrawPos, map, 0.9f);
    }

    protected override void RespawnPawn()
    {
        Pawn caster = FlyingPawn;
        Map map = Map;
        Vector3 endPos = DestinationPos;
        endPos.y = 0f;
        if (prevPos == Vector3.zero)
        {
            prevPos = new Vector3(startVec.x, 0f, startVec.z);
        }

        base.RespawnPawn();

        if (caster != null && map != null)
        {
            SweepSegment(prevPos, endPos, caster, map, chargeDir, hitRadius, damageMultiplier, knockbackExponent, hitPawnIds);
            FleckMaker.ThrowDustPuffThick(endPos, map, 1.4f, Color.gray);
        }
    }

    public static void SweepSegment(
        Vector3 fromPos,
        Vector3 toPos,
        Pawn caster,
        Map map,
        Vector3 chargeDir,
        float hitRadius,
        float damageMultiplier,
        float knockbackExponent,
        List<int> hitPawnIds)
    {
        if (caster == null || map == null || hitPawnIds == null)
        {
            return;
        }

        fromPos.y = 0f;
        toPos.y = 0f;
        float segLen = Vector3.Distance(fromPos, toPos);
        int steps = Mathf.Max(1, Mathf.CeilToInt(segLen / 0.5f));
        float scanRadius = hitRadius + 2.2f;
        // A player mech in PawnFlyer is unspawned. GenHostility.HostileTo(Thing, Thing)
        // treats it as uncontrolled even with an overseer, skipping every mid-flight hit.
        Faction airborneFaction = !caster.Spawned && MechanitorUtility.IsPlayerOverseerSubject(caster)
            ? caster.Faction : null;

        List<Pawn> candidates = new List<Pawn>();
        for (int s = 0; s <= steps; s++)
        {
            float t = (float)s / steps;
            Vector3 sample = Vector3.Lerp(fromPos, toPos, t);
            IntVec3 sampleCell = sample.ToIntVec3();
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(sampleCell, scanRadius, useCenter: true))
            {
                if (!cell.InBounds(map))
                {
                    continue;
                }
                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is not Pawn p || p == caster || p.Dead || !p.Spawned)
                    {
                        continue;
                    }
                    if (hitPawnIds.Contains(p.thingIDNumber) || candidates.Contains(p))
                    {
                        continue;
                    }
                    Vector3 pPos = ScrapMovementUtility.MovementPosition(p);
                    pPos.y = 0f;
                    if (DistancePointToSegmentXZ(pPos, fromPos, toPos) <= hitRadius
                        && (airborneFaction != null ? p.HostileTo(airborneFaction) : p.HostileTo(caster))
                        && GenSight.LineOfSight(sampleCell, p.Position, map))
                    {
                        candidates.Add(p);
                    }
                }
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        ScrapMovementUtility.ComputePrimaryMeleeDamage(caster, out DamageDef dmgDef, out float dmgAmount, out float ap);
        float finalDmg = Mathf.Max(1f, dmgAmount * damageMultiplier);
        caster.TryGetComp<Comp_VolunMomentum>()?.PlayRamImpact(candidates[0]);

        for (int i = 0; i < candidates.Count; i++)
        {
            Pawn target = candidates[i];
            if (!target.Spawned || target.Dead || target.Map != map)
            {
                continue;
            }
            hitPawnIds.Add(target.thingIDNumber);

            DamageInfo dinfo = new DamageInfo(dmgDef, finalDmg, ap, -1f, caster, null, caster.equipment?.Primary?.def);
            Comp_VolunMomentum.StrikeAndPush(target, map, dinfo, chargeDir, knockbackExponent);
        }
    }

    private static float DistancePointToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        ab.y = 0f;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f)
        {
            return Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(a.x, 0f, a.z));
        }
        Vector3 ap = p - a;
        ap.y = 0f;
        float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / lenSq);
        Vector3 proj = a + ab * t;
        proj.y = 0f;
        return Vector3.Distance(new Vector3(p.x, 0f, p.z), proj);
    }
}

/// <summary>
/// 甲胄骑兵技能——动能冲锋：满动能且装备冲锋甲与冲锋骑枪时，沿直线高速冲锋并对路径上全部敌人造成伤害与击退，消耗全部动能。
/// </summary>
public class CompAbilityEffect_VolunCuirassierCharge : CompAbilityEffect
{
    public new CompProperties_AbilityVolunCuirassierCharge Props => (CompProperties_AbilityVolunCuirassierCharge)props;

    private bool TryCheckConditions(out string disabledReason)
    {
        Pawn pawn = parent?.pawn;
        Comp_VolunMomentum comp = pawn?.TryGetComp<Comp_VolunMomentum>();
        if (comp == null)
        {
            disabledReason = null;
            return false;
        }
        if (!comp.HasRequiredArmor(pawn))
        {
            disabledReason = "Volunteers.Scrap.NeedArmor".Translate(comp.RequiredArmorDef?.LabelCap ?? TaggedString.Empty);
            return false;
        }
        if (!comp.HasRequiredLance(pawn))
        {
            disabledReason = "Volunteers.Scrap.NeedWeapon".Translate(comp.RequiredLanceDef?.LabelCap ?? TaggedString.Empty);
            return false;
        }
        if (comp.Momentum < Props.minMomentum)
        {
            int pct = comp.MomentumPercent;
            disabledReason = "Volunteers.Scrap.NeedFullMomentum".Translate(pct.Named("PCT"));
            return false;
        }
        disabledReason = null;
        return true;
    }

    public override bool CanCast => base.CanCast && TryCheckConditions(out _);

    public override bool GizmoDisabled(out string reason)
    {
        if (!TryCheckConditions(out reason))
        {
            return true;
        }
        return base.GizmoDisabled(out reason);
    }

    public override bool AICanTargetNow(LocalTargetInfo target)
    {
        return TryCheckConditions(out _) && base.AICanTargetNow(target);
    }

    private IntVec3 ResolveDestination(Pawn caster, IntVec3 targetCell, out Vector3 dir)
    {
        dir = (targetCell - caster.Position).ToVector3();
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = caster.Rotation.FacingCell.ToVector3();
            dir.y = 0f;
        }
        dir.Normalize();

        float maxRange = parent?.def?.verbProperties?.range ?? 15.9f;
        return caster.Position.DistanceTo(targetCell) <= maxRange
            ? ScrapMovementUtility.TraceToCell(caster.Position, targetCell, caster.Map)
            : ScrapMovementUtility.TraceRayLastStandable(caster.Position, dir, Mathf.CeilToInt(maxRange), caster.Map);
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        base.DrawEffectPreview(target);
        if (parent?.pawn is Pawn caster && caster.Spawned && caster.Map != null && target.IsValid && target.Cell != caster.Position)
        {
            IntVec3 dest = ResolveDestination(caster, target.Cell, out _);
            GenDraw.DrawLineBetween(caster.TrueCenter(), dest.ToVector3Shifted());
            GenDraw.DrawRadiusRing(dest, Props.hitRadius);
        }
    }

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        if (!base.Valid(target, throwMessages))
        {
            return false;
        }
        if (!TryCheckConditions(out string reason))
        {
            if (throwMessages && !reason.NullOrEmpty())
            {
                Messages.Message(reason, parent?.pawn, MessageTypeDefOf.RejectInput, historical: false);
            }
            return false;
        }
        Pawn caster = parent?.pawn;
        if (caster == null || caster.Map == null || !target.IsValid || !target.Cell.InBounds(caster.Map) || target.Cell == caster.Position)
        {
            return false;
        }
        IntVec3 endCell = ResolveDestination(caster, target.Cell, out _);
        if (endCell == caster.Position)
        {
            if (throwMessages)
            {
                Messages.Message("Volunteers.Scrap.ChargePathBlocked".Translate(), caster, MessageTypeDefOf.RejectInput, historical: false);
            }
            return false;
        }
        return true;
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);
        Pawn caster = parent?.pawn;
        Map map = caster?.Map;
        Comp_VolunMomentum comp = caster?.TryGetComp<Comp_VolunMomentum>();
        if (caster == null || map == null || comp == null)
        {
            return;
        }

        IntVec3 endCell = ResolveDestination(caster, target.Cell, out Vector3 dir);
        if (endCell == caster.Position)
        {
            return;
        }

        Vector3 startPos = caster.Position.ToVector3Shifted();
        startPos.y = 0f;

        comp.ConsumeAllMomentum(caster);

        PawnFlyer flyer = ScrapMovementUtility.TryLaunchFlyer(
            caster,
            endCell,
            map,
            VolunDefOf.Volun_CuirassierChargeFlyer,
            landSound: ScrapSounds.JumpMechLand);

        if (flyer is PawnFlyer_VolunCuirassierCharge chargeFlyer)
        {
            ScrapSounds.Milira_SpearSkill_Fire.PlayAt(startPos.ToIntVec3(), map, 0.55f);
            chargeFlyer.chargeDir = dir;
            chargeFlyer.prevPos = startPos;
            chargeFlyer.hitRadius = Props.hitRadius;
            chargeFlyer.damageMultiplier = Props.damageMultiplier;
            chargeFlyer.knockbackExponent = Props.knockbackExponent;
        }
        else
        {
            Vector3 endPos = endCell.ToVector3Shifted();
            endPos.y = 0f;
            PawnFlyer_VolunCuirassierCharge.SweepSegment(
                startPos,
                endPos,
                caster,
                map,
                dir,
                Props.hitRadius,
                Props.damageMultiplier,
                Props.knockbackExponent,
                new List<int>());
        }
    }

    public override string ExtraTooltipPart()
    {
        Comp_VolunMomentum comp = parent?.pawn?.TryGetComp<Comp_VolunMomentum>();
        ThingDef armor = comp?.RequiredArmorDef ?? VolunDefOf.Volun_Scrap_CuirassierArmor;
        ThingDef lance = comp?.RequiredLanceDef ?? VolunDefOf.Volun_Weapon_ScrapChargeLance;
        return "Volunteers.Scrap.CuirassierChargeTooltip".Translate(
            (armor?.LabelCap ?? TaggedString.Empty).Named("ARMOR"),
            (lance?.LabelCap ?? TaggedString.Empty).Named("WEAPON"));
    }
}

/// <summary>Keep the ability's targeting, key binding, cooldown and disabled reasons.</summary>
public sealed class Command_VolunCharge : Command_Ability
{
    private readonly Comp_VolunMomentum drive;

    public Command_VolunCharge(Ability ability, Pawn pawn) : base(ability, pawn)
    {
        drive = pawn.TryGetComp<Comp_VolunMomentum>();
    }

    public override Color IconDrawColor => drive?.IsFullMomentum == true
        ? new Color(1f, 0.37f, 0.29f) : base.IconDrawColor;

    protected override GizmoResult GizmoOnGUIInt(Rect rect, GizmoRenderParms parms)
    {
        GizmoResult result = base.GizmoOnGUIInt(rect, parms);
        if (drive == null || Event.current.type != EventType.Repaint)
        {
            return result;
        }

        // Command_Ability paints its own cooldown over this pass. Keep the two readings distinct.
        bool cooling = !parms.shrunk && ability.CooldownTicksRemaining > 0;
        Rect fill = rect;
        if (cooling)
        {
            fill.yMin = rect.yMax - 9f;
        }
        if (drive.Momentum > 0f && (!drive.IsFullMomentum || cooling))
        {
            fill.width *= drive.Momentum;
            Widgets.DrawBoxSolid(fill, cooling ? new Color(0.3f, 0.86f, 1f, 0.9f) : new Color32(9, 203, 4, 64));
        }
        if (!parms.shrunk)
        {
            GameFont font = Text.Font;
            TextAnchor anchor = Text.Anchor;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperCenter;
            string percent = drive.MomentumPercent + "%";
            Vector2 size = Text.CalcSize(percent);
            Rect label = new Rect(rect.center.x - size.x / 2f - 2f,
                cooling ? rect.yMax - size.y - 10f : rect.y + 2f, size.x + 4f, size.y);
            GUI.DrawTexture(label, TexUI.GrayTextBG);
            Widgets.Label(label, percent);
            Text.Anchor = anchor;
            Text.Font = font;
        }
        return result;
    }
}
