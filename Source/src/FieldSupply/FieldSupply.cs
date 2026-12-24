using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

public enum FieldAction
{
    FirstAid, Repair, Cover, Turret, EMP, Evacuation, Barrage
}

public sealed class CompProperties_FieldSupply : CompProperties
{
    public FieldAction action;
    public CompProperties_FieldSupply() => compClass = typeof(CompFieldSupply);
}

/// <summary>物品随远征队运输。落地后选择目标，成功执行才消耗一件。</summary>
public sealed class CompFieldSupply : ThingComp
{
    private const float PulseRadius = 6f;
    private const float ScatterRadius = 7f;
    private const int ShellCount = 4;
    private FieldAction Action => ((CompProperties_FieldSupply)props).action;
    private static ThingDef Shell => DefDatabase<ThingDef>.GetNamedSilentFail("Milira_ChurchBombardmentI");
    private bool TargetsPawn => Action is FieldAction.FirstAid or FieldAction.Repair;
    private bool AirSupport => Action is FieldAction.Evacuation or FieldAction.Barrage;
    private float Range => Action switch
    {
        FieldAction.EMP => 24f,
        FieldAction.Turret or FieldAction.Cover => 8f,
        FieldAction.FirstAid or FieldAction.Repair => 4f,
        _ => 0f
    };

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!parent.Spawned) yield break;
        if (Action == FieldAction.Cover)
        {
            yield return Command("Volun_Field.Horizontal", false);
            yield return Command("Volun_Field.Vertical", true);
        }
        else yield return Command("Volun_Field.Use" + Action, false);
    }

    private Command_Action Command(string key, bool vertical)
    {
        Map map = parent.Map;
        var command = new Command_Action
        {
            defaultLabel = key.Translate(),
            defaultDesc = parent.def.description,
            icon = parent.def.uiIcon,
            alsoClickIfOtherInGroupClicked = false,
            action = () => Begin(map, vertical)
        };
        string error = Unavailable(map);
        if (error != null) command.Disable(error.Translate());
        return command;
    }

    private Pawn Operator(Map map)
    {
        foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            if (p.IsColonistPlayerControlled && !p.Downed && p.Awake() && !p.IsQuestLodger()
                && p.Position.InHorDistOf(parent.Position, 4f) && GenSight.LineOfSight(p.Position, parent.Position, map, true))
                return p;
        return null;
    }

    private string Unavailable(Map map)
    {
        if (map == null || !parent.Spawned || parent.Map != map || map != Find.CurrentMap || parent.stackCount <= 0)
            return "Volun_Field.Moved";
        if (AirSupport && (map.IsPocketMap || map.generatorDef?.isUnderground == true || map.Tile.LayerDef.isSpace))
            return "Volun_Field.Surface";
        if (Action == FieldAction.Evacuation && (!ModsConfig.RoyaltyActive || TransportShipDefOf.Ship_Shuttle == null
                || ThingDefOf.Shuttle == null || map.Parent == null))
            return "Volun_Field.NoShuttle";
        if (Action == FieldAction.Barrage && Shell?.skyfaller == null)
            return "Volun_Field.NoArtillery";
        return Operator(map) == null ? "Volun_Field.Requirements" : null;
    }

    private void Begin(Map map, bool vertical)
    {
        var parameters = new TargetingParameters
        {
            canTargetLocations = !TargetsPawn,
            canTargetPawns = TargetsPawn,
            canTargetBuildings = false,
            mapObjectTargetsMustBeAutoAttackable = false
        };
        Find.Targeter.BeginTargeting(parameters, t => Apply(map, t, vertical),
            t => Preview(map, t, vertical), t => Validate(map, t, vertical));
    }

    private void Preview(Map map, LocalTargetInfo target, bool vertical)
    {
        if (!parent.Spawned || parent.Map != map || map != Find.CurrentMap) return;
        if (Range > 0f) GenDraw.DrawRadiusRing(parent.Position, Range);
        if (!target.IsValid || !target.Cell.InBounds(map)) return;
        var cell = target.Cell;
        switch (Action)
        {
            case FieldAction.Cover:
                GenDraw.DrawFieldEdges(CoverCells(cell, vertical).Where(c => c.InBounds(map)).ToList());
                break;
            case FieldAction.EMP:
                GenDraw.DrawRadiusRing(cell, PulseRadius);
                break;
            case FieldAction.Barrage:
                GenDraw.DrawRadiusRing(cell, ScatterRadius);
                GenDraw.DrawRadiusRing(cell, ScatterRadius + Shell.skyfaller.explosionRadius, UnityEngine.Color.red);
                break;
            case FieldAction.Evacuation:
                RoyalTitlePermitWorker_CallShuttle.DrawShuttleGhost(target, map, ThingDefOf.Shuttle, ThingDefOf.Shuttle.defaultPlacingRot);
                break;
            default:
                GenDraw.DrawTargetHighlight(target);
                break;
        }
    }

    private static IEnumerable<IntVec3> CoverCells(IntVec3 center, bool vertical)
    {
        IntVec3 step = vertical ? IntVec3.North : IntVec3.East;
        for (int i = -2; i <= 2; i++) yield return center + step * i;
    }

    private static bool IsWound(Hediff h) =>
        (h is Hediff_Injury || h is Hediff_MissingPart) && h.TendableNow();

    // 不调用原版缺武器时的补枪分支，避免从可换装机兵无限取得装备。
    private static bool Damaged(Pawn mech) => mech.health.hediffSet.hediffs.Any(h => h is Hediff_Injury or Hediff_MissingPart);

    private static bool CanPlace(Map map, IntVec3 c, ThingDef def)
    {
        if (!c.InBounds(map) || c.Fogged(map) || !c.Standable(map) || c.ContainsStaticFire(map)
            || !c.GetAffordances(map).Contains(def.terrainAffordanceNeeded)) return false;
        foreach (Thing thing in c.GetThingList(map))
            if (thing is Pawn or Building or Skyfaller || thing.def.IsBlueprint || thing.def.IsFrame
                || (thing.def.category != ThingCategory.Filth && GenSpawn.SpawningWipes(def, thing.def)))
                return false;
        return true;
    }

    private static ThingDef Fortification(bool cover) =>
        DefDatabase<ThingDef>.GetNamed(cover ? "Volun_FieldSandbags" : "Volun_FieldAutoTurret");

    private bool Validate(Map map, LocalTargetInfo target, bool vertical)
    {
        string error = Unavailable(map);
        if (error != null) return Reject(error.Translate());
        var c = target.Cell;
        if (!target.IsValid || !c.InBounds(map) || c.Fogged(map) ||
            (Range > 0f && (!c.InHorDistOf(parent.Position, Range) || !GenSight.LineOfSight(parent.Position, c, map, true))))
            return Reject("Volun_Field.OutOfRange".Translate());

        if (TargetsPawn)
        {
            Pawn p = target.Pawn;
            if (p == null || p.Dead || p.Map != map || p.HostileTo(Faction.OfPlayer))
                return Reject("Volun_Field.InvalidPatient".Translate());
            if (Action == FieldAction.FirstAid)
                return (p.RaceProps.IsFlesh && p.health.hediffSet.hediffs.Any(IsWound))
                    || Reject("Volun_Field.NoWounds".Translate());
            return (p.IsColonyMech && Damaged(p)) || Reject("Volun_Field.NoDamage".Translate());
        }

        switch (Action)
        {
            case FieldAction.Cover:
                return CoverCells(c, vertical).All(pos => CanPlace(map, pos, Fortification(true)))
                    || Reject("Volun_Field.Obstructed".Translate());
            case FieldAction.Turret:
                return CanPlace(map, c, Fortification(false)) || Reject("Volun_Field.Obstructed".Translate());
            case FieldAction.Evacuation:
                var shuttle = ThingDefOf.Shuttle;
                var report = RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere(c, map, shuttle);
                if (!report.Accepted) return Reject(report.Reason);
                var area = GenAdj.OccupiedRect(c, shuttle.defaultPlacingRot, shuttle.size);
                if (area.Any(pos => pos.Roofed(map) || pos.GetThingList(map).Any(t => t is Pawn || t.def.IsBlueprint || t.def.IsFrame || t.def.category == ThingCategory.Item)))
                    return Reject("Volun_Field.Landing".Translate());
                return true;
            case FieldAction.Barrage:
                if (c.Roofed(map) || !map.attackTargetsCache.TargetsHostileToColony.Any(t =>
                        t.Thing.Position.InHorDistOf(c, ScatterRadius) && GenHostility.IsActiveThreatToPlayer(t)))
                    return Reject("Volun_Field.NoEnemy".Translate());
                float danger = ScatterRadius + Shell.skyfaller.explosionRadius;
                return !map.mapPawns.AllPawnsSpawned.Any(p => p.Position.InHorDistOf(c, danger)
                        && p.Faction != null && !p.HostileTo(Faction.OfPlayer))
                    || Reject("Volun_Field.Unsafe".Translate());
            case FieldAction.EMP:
                return true;
            default:
                return false;
        }
    }

    private static bool Reject(string reason)
    {
        Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
        return false;
    }

    private void Apply(Map map, LocalTargetInfo target, bool vertical)
    {
        // 由 Targeter 在同一次点击中先调用 Validate，失败时保持选点并保留库存。
        var c = target.Cell;
        switch (Action)
        {
            case FieldAction.FirstAid:
                int index = 0;
                foreach (Hediff wound in target.Pawn.health.hediffSet.hediffs.Where(IsWound).ToList())
                    wound.Tended(0.75f, 0.75f, index++);
                break;
            case FieldAction.Repair:
                for (int i = 0; i < 30 && Damaged(target.Pawn); i++)
                    MechRepairUtility.RepairTick(target.Pawn);
                break;
            case FieldAction.Cover:
            case FieldAction.Turret:
                bool cover = Action == FieldAction.Cover;
                IEnumerable<IntVec3> cells = cover ? CoverCells(c, vertical) : Gen.YieldSingle(c);
                foreach (var pos in cells)
                {
                    var structure = ThingMaker.MakeThing(Fortification(cover));
                    structure.SetFactionDirect(Faction.OfPlayer);
                    GenSpawn.Spawn(structure, pos, map);
                }
                break;
            case FieldAction.EMP:
                GenExplosion.DoExplosion(c, map, PulseRadius, DamageDefOf.EMP, Operator(map), damAmount: 30);
                break;
            case FieldAction.Evacuation:
                // 与原版穿梭机许可相同的装载、发射、卸载和离场流程。无需授予爵位。
                var ship = TransportShipMaker.MakeTransportShip(TransportShipDefOf.Ship_Shuttle, null);
                ship.ShuttleComp.permitShuttle = true;
                ship.ShuttleComp.acceptChildren = true;
                ship.ArriveAt(c, map.Parent);
                ship.AddJobs(ShipJobDefOf.WaitForever, ShipJobDefOf.Unload_Destination, ShipJobDefOf.FlyAway);
                break;
            case FieldAction.Barrage:
                var spots = GenRadial.RadialCellsAround(c, ScatterRadius, true)
                    .Where(pos => pos.InBounds(map) && !pos.Fogged(map) && !pos.Roofed(map))
                    .InRandomOrder().Take(ShellCount).ToList();
                if (spots.Count < ShellCount)
                {
                    Reject("Volun_Field.Obstructed".Translate());
                    return;
                }
                foreach (var pos in spots) SkyfallerMaker.SpawnSkyfaller(Shell, pos, map);
                break;
            default:
                return;
        }
        string itemLabel = parent.LabelNoCount;
        parent.SplitOff(1).Destroy(DestroyMode.Vanish);
        Messages.Message("Volun_Field.Used".Translate(itemLabel.Named("ITEM")),
            new TargetInfo(c, map), MessageTypeDefOf.NeutralEvent, false);
    }
}
