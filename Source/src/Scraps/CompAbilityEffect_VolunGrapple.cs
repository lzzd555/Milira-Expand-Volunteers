using RimWorld;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

public class CompProperties_AbilityVolunGrapple : CompProperties_AbilityEffect
{
    public int stabDamage;
    public float armorPenetration;

    public CompProperties_AbilityVolunGrapple()
    {
        compClass = typeof(CompAbilityEffect_VolunGrapple);
    }
}

public class CompAbilityEffect_VolunGrapple : CompAbilityEffect
{
    public new CompProperties_AbilityVolunGrapple Props => (CompProperties_AbilityVolunGrapple)props;

    // 从建筑实际占地的外圈选格。只允许落在施法者一侧可见的空格，避免隔墙穿越。
    private static IntVec3 LandingCell(Pawn caster, Building building)
    {
        Map map = caster.Map;
        IntVec3 best = IntVec3.Invalid;
        int bestDistance = int.MaxValue;
        foreach (IntVec3 cell in building.OccupiedRect().ExpandedBy(1).EdgeCells)
        {
            int distance = cell.DistanceToSquared(caster.Position);
            if (distance >= bestDistance || distance == 0 || !cell.InBounds(map) || !cell.Standable(map)
                || cell.Fogged(map) || cell.GetFirstPawn(map) != null
                || !GenSight.LineOfSight(caster.Position, cell, map, skipFirstCell: true))
            {
                continue;
            }
            best = cell;
            bestDistance = distance;
        }
        return best;
    }

    private static bool Friendly(Pawn caster, Pawn target)
    {
        Faction faction = caster.Faction;
        return faction != null && target.Faction != null &&
            (target.Faction == faction || faction.RelationKindWith(target.Faction) == FactionRelationKind.Ally);
    }

    private static bool Eligible(Pawn caster, Thing target)
    {
        return caster != null && caster.Spawned && target != null && target.Spawned && target.Map == caster.Map
            && (target is Building || (target is Pawn victim && victim != caster && !victim.Dead
                && (Friendly(caster, victim) || (!victim.Downed && victim.HostileTo(caster)))));
    }

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        Pawn caster = parent.pawn;
        if (!Eligible(caster, target.Thing) || !base.Valid(target, throwMessages))
        {
            return false;
        }
        if (target.Thing is Building building && !LandingCell(caster, building).IsValid)
        {
            if (throwMessages)
            {
                Messages.Message("Volunteers.Scrap.NoGrappleLanding".Translate(), building,
                    MessageTypeDefOf.RejectInput, historical: false);
            }
            return false;
        }
        return true;
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        base.DrawEffectPreview(target);
        if (target.Thing is Building building && Eligible(parent.pawn, building))
        {
            IntVec3 landing = LandingCell(parent.pawn, building);
            if (landing.IsValid)
            {
                GenDraw.DrawTargetHighlight(landing);
            }
        }
    }

    public override bool AICanTargetNow(LocalTargetInfo target)
    {
        // 友军救援由玩家指定，避免自动战斗打断队友当前任务。
        return target.Pawn is Pawn victim && Eligible(parent.pawn, victim)
            && !Friendly(parent.pawn, victim) && base.AICanTargetNow(target);
    }

    public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        base.Apply(target, dest);
        Pawn caster = parent.pawn;
        if (!Eligible(caster, target.Thing))
        {
            return;
        }

        Map map = caster.Map;
        if (target.Thing is Building building)
        {
            IntVec3 landing = LandingCell(caster, building);
            if (landing.IsValid)
            {
                FleckMaker.ThrowMicroSparks(landing.ToVector3Shifted(), map);
                SoundDefOf.TrapSpring.PlayOneShot(new TargetInfo(caster.Position, map));
                Reel(caster, landing, map, VolunDefOf.Volun_GrappleFlyer);
            }
            return;
        }

        Pawn victim = target.Pawn;
        SoundDefOf.TrapSpring.PlayOneShot(new TargetInfo(caster.Position, map));
        if (Friendly(caster, victim))
        {
            IntVec3 rescue = ScrapMovementUtility.FindLandingCellNear(caster.Position, victim.Position, map, maxRadius: 2);
            if (rescue.IsValid && rescue != victim.Position)
            {
                // 使用无落地硬直的飞行体，不进入刺击或眩晕分支。
                Reel(victim, rescue, map, VolunDefOf.Volun_GrappleFlyer);
            }
            return;
        }

        FleckMaker.ThrowMicroSparks(victim.DrawPos, map);
        var hit = new DamageInfo(DamageDefOf.Stab, Props.stabDamage, Props.armorPenetration,
            instigator: caster, weapon: caster.equipment?.Primary?.def);
        hit.SetAngle(victim.DrawPos - caster.DrawPos);
        victim.TakeDamage(hit);
        if (!Eligible(caster, victim))
        {
            return;
        }

        IntVec3 pullCell = ScrapMovementUtility.FindLandingCellNear(caster.Position, victim.Position, map, maxRadius: 2);
        ThingDef pullFlyer = VolunDefOf.Volun_GrapplePullFlyer;
        if (pullCell.IsValid && pullCell != victim.Position &&
            Reel(victim, pullCell, map, pullFlyer) != null)
        {
            return;
        }
        victim.stances?.stunner?.StunFor(pullFlyer.pawnFlyer.stunDurationTicksRange.RandomInRange, caster, addBattleLog: false);
    }

    private static PawnFlyer Reel(Pawn pawn, IntVec3 dest, Map map, ThingDef flyer)
    {
        return ScrapMovementUtility.TryLaunchFlyer(pawn, dest, map, flyer,
            landSound: ScrapSounds.Metal_Drop, launchSound: ScrapSounds.Volun_GrappleReel);
    }
}
