using RimWorld;
using Verse;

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

    internal static bool Friendly(Pawn caster, Pawn target)
    {
        Faction faction = caster.Faction;
        return faction != null && target.Faction != null &&
            (target.Faction == faction || faction.RelationKindWith(target.Faction) == FactionRelationKind.Ally);
    }

    internal static bool Eligible(Pawn caster, Thing target)
    {
        return caster != null && caster.Spawned && !caster.DeadOrDowned
            && target != null && target.Spawned && target.Map == caster.Map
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

        caster.Map.GetComponent<MapComponent_VolunGrapples>().Launch(
            caster, target.Thing, parent.verb.EffectiveRange, Props);
    }

    // 飞钩挂住后只调用一次。返回实际牵引的飞行体，让绳端随被拉动者移动。
    internal static PawnFlyer Pull(Pawn caster, Thing target, int stabDamage, float armorPenetration)
    {
        Map map = caster.Map;
        if (target is Building building)
        {
            IntVec3 landing = LandingCell(caster, building);
            return landing.IsValid ? Reel(caster, landing, map, VolunDefOf.Volun_GrappleFlyer) : null;
        }

        Pawn victim = (Pawn)target;
        if (Friendly(caster, victim))
        {
            IntVec3 rescue = ScrapMovementUtility.FindLandingCellNear(caster.Position, victim.Position, map, maxRadius: 2);
            return rescue.IsValid && rescue != victim.Position
                ? Reel(victim, rescue, map, VolunDefOf.Volun_GrappleFlyer)
                : null;
        }

        var hit = new DamageInfo(DamageDefOf.Stab, stabDamage, armorPenetration,
            instigator: caster, weapon: caster.equipment?.Primary?.def);
        hit.SetAngle(victim.DrawPos - caster.DrawPos);
        victim.TakeDamage(hit);
        if (!Eligible(caster, victim) || Friendly(caster, victim))
        {
            return null;
        }

        IntVec3 pullCell = ScrapMovementUtility.FindLandingCellNear(caster.Position, victim.Position, map, maxRadius: 2);
        ThingDef pullFlyer = VolunDefOf.Volun_GrapplePullFlyer;
        if (pullCell.IsValid && pullCell != victim.Position)
        {
            PawnFlyer flyer = Reel(victim, pullCell, map, pullFlyer);
            if (flyer != null) return flyer;
        }
        victim.stances?.stunner?.StunFor(pullFlyer.pawnFlyer.stunDurationTicksRange.RandomInRange, caster, addBattleLog: false);
        return null;
    }

    private static PawnFlyer Reel(Pawn pawn, IntVec3 dest, Map map, ThingDef flyer)
    {
        return ScrapMovementUtility.TryLaunchFlyer(pawn, dest, map, flyer,
            landSound: ScrapSounds.Metal_Drop, launchSound: ScrapSounds.Volun_GrappleReel);
    }
}
