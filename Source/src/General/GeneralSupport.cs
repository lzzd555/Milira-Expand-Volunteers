using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

public sealed class CompProperties_AbilityVolunteerReinforcements : CompProperties_AbilityEffect
{
    public int count;

    public CompProperties_AbilityVolunteerReinforcements()
    {
        compClass = typeof(CompAbilityEffect_VolunteerReinforcements);
    }
}

public sealed class CompProperties_AbilityMiliraReinforcements : CompProperties_AbilityEffect
{
    public int count = 6;

    public CompProperties_AbilityMiliraReinforcements()
    {
        compClass = typeof(CompAbilityEffect_MiliraReinforcements);
    }
}

public sealed class CompProperties_AbilityVolunteerOrbitalStrike : CompProperties_AbilityEffect
{
    public CompProperties_AbilityVolunteerOrbitalStrike()
    {
        compClass = typeof(CompAbilityEffect_VolunteerOrbitalStrike);
    }
}

public abstract class CompAbilityEffect_GeneralSupport : CompAbilityEffect
{
    protected abstract bool IsUnlocked(VolunteerSystemComponent system);
    protected abstract string UnavailableOn(Map map);
    protected abstract string InvalidTarget(Map map, IntVec3 cell);
    protected abstract bool TrySend(Map map, IntVec3 cell);

    private string Unavailable()
    {
        Pawn general = parent.pawn;
        if (general?.Spawned != true || general.Downed || !general.IsColonistPlayerControlled
            || general.abilities?.GetAbility(parent.def) != parent
            || VolunteerSystemComponent.GetOrCreate() is not { } system
            || system.Command.General != general || !IsUnlocked(system))
            return "Volun_SupportUnavailable";

        Map map = general.Map;
        if (map.IsPocketMap || map.Tile.LayerDef.isSpace) return "Volun_SupportSurfaceOnly";
        return UnavailableOn(map);
    }

    public override bool CanCast => Unavailable() == null;

    public override bool GizmoDisabled(out string reason)
    {
        string problem = Unavailable();
        reason = problem?.Translate().ToString();
        return problem != null;
    }

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        if (!base.Valid(target, throwMessages)) return false;
        string problem = Unavailable();
        if (problem == null)
        {
            Map map = parent.pawn.Map;
            problem = !target.IsValid || !target.Cell.InBounds(map) || target.Cell.Fogged(map)
                ? "Volun_SupportUnseen" : InvalidTarget(map, target.Cell);
        }
        if (problem == null) return true;
        if (throwMessages)
            Messages.Message(problem.Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
        return false;
    }

    public sealed override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
    {
        // 预热期间可能换将、升级、目标移动或威胁消失。原版在调用 Apply 前已经进入冷却。
        if (!Valid(target, true))
        {
            parent.ResetCooldown();
            return;
        }
        if (!TrySend(parent.pawn.Map, target.Cell))
        {
            parent.ResetCooldown();
            Messages.Message("Volun_SupportFailed".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
            return;
        }
        base.Apply(target, dest);
    }
}

public sealed class CompAbilityEffect_VolunteerReinforcements : CompAbilityEffect_GeneralSupport
{
    private const float LandingRadius = 7f;
    private int Count => ((CompProperties_AbilityVolunteerReinforcements)props).count;
    private static Faction Volunteers => Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction);

    public override string ExtraTooltipPart()
    {
        var upgrades = VolunteerSystemComponent.GetOrCreate()?.Upgrades;
        if (upgrades == null) return null;
        var effects = new List<string>();
        foreach (var upgrade in new[] { MilitaryUpgrade.Medicine, MilitaryUpgrade.Weapons,
            MilitaryUpgrade.Armor, MilitaryUpgrade.Response, MilitaryUpgrade.Elite })
            if (upgrades.Has(upgrade)) effects.Add(("Volun.Store." + upgrade + ".Desc").Translate());
        return string.Join("\n", effects);
    }

    protected override bool IsUnlocked(VolunteerSystemComponent system) =>
        system.GeneralAbilityTier is 1 or 2 && Count == system.GeneralAbilityTier * 4;

    protected override string UnavailableOn(Map map) => CheckAidUnavailable(map);

    internal static string CheckAidUnavailable(Map map)
    {
        var allies = Volunteers;
        if (allies == null || allies.HostileTo(Faction.OfPlayer) || !map.CanEverExit)
            return "Volun_SupportNoAllies";
        return HasCommonThreat(map, allies) ? null : "Volun_SupportNoCommonThreat";
    }

    internal static bool HasCommonThreat(Map map, Faction allies)
    {
        foreach (var enemy in map.attackTargetsCache.TargetsHostileToColony)
            if (enemy.Thing.HostileTo(allies) && GenHostility.IsActiveThreatToPlayer(enemy)) return true;
        return false;
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        if (target.IsValid) GenDraw.DrawRadiusRing(target.Cell, LandingRadius);
    }

    internal static bool CanLand(Map map, IntVec3 cell) =>
        DropCellFinder.IsGoodDropSpot(cell, map, allowFogged: false, canRoofPunch: false, allowIndoors: false)
        && cell.GetFirstPawn(map) == null && !cell.ContainsStaticFire(map);

    internal static List<IntVec3> FindLandingSpots(Map map, IntVec3 cell, int count)
    {
        var spots = GenRadial.RadialCellsAround(cell, LandingRadius, true)
            .Where(c => CanLand(map, c) && map.reachability.CanReach(cell, c, PathEndMode.OnCell,
                TraverseMode.NoPassClosedDoors, Danger.Deadly))
            .Take(count).ToList();
        return spots.Count == count ? spots : null;
    }

    protected override string InvalidTarget(Map map, IntVec3 cell) =>
        CanLand(map, cell) && map.reachability.CanReachMapEdge(cell, TraverseParms.For(TraverseMode.NoPassClosedDoors))
            ? null : "Volun_SupportBlocked";

    protected override bool TrySend(Map map, IntVec3 cell)
    {
        // 先确定每人一个互不重叠、连通且没有屋顶的舱位，避免普通随机投放失败后改投其他区域。
        var spots = FindLandingSpots(map, cell, Count);
        if (spots == null) return false;

        Faction allies = Volunteers;
        var upgrades = VolunteerSystemComponent.GetOrCreate().Upgrades;
        List<Pawn> troops = new(Count);
        try
        {
            var request = new PawnGenerationRequest(VolunDefOf.Volun_Soldier, allies,
                PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, mustBeCapableOfViolence: true, dontGiveWeapon: true);
            for (int i = 0; i < Count; i++)
            {
                Pawn soldier = PawnGenerator.GeneratePawn(request);
                if (soldier == null) throw new InvalidOperationException("Could not generate volunteer.");
                troops.Add(soldier);
                Equip(soldier, Count >= 8, upgrades);
            }
        }
        catch (Exception ex)
        {
            foreach (var soldier in troops)
                Find.WorldPawns.PassToWorld(soldier, PawnDiscardDecideMode.Discard);
            Log.Error($"[MiliraVolunteers] General reinforcements could not be prepared: {ex}");
            return false;
        }

        for (int i = 0; i < troops.Count; i++)
        {
            var pod = new ActiveTransporterInfo { SingleContainedThing = troops[i], leaveSlag = false };
            DropPodUtility.MakeDropPodAt(spots[i], map, pod, allies);
        }
        LordMaker.MakeNewLord(allies, new LordJob_VolunteerAid(allies, cell), map, troops);
        if (upgrades.Has(MilitaryUpgrade.Response))
            parent.StartCooldown(parent.CooldownTicksRemaining * 4 / 5);
        Messages.Message("Volun_SupportIncoming".Translate(Count.Named("COUNT")),
            new TargetInfo(cell, map), MessageTypeDefOf.PositiveEvent, false);
        return true;
    }

    private static void Equip(Pawn pawn, bool upgraded, MilitaryUpgrades upgrades)
    {
        bool elite = upgrades.Has(MilitaryUpgrade.Elite);
        string weapon = upgrades.Has(MilitaryUpgrade.Weapons) ? "Gun_ChargeRifle" :
            upgraded ? "Gun_AssaultRifle" : "Gun_BoltActionRifle";
        pawn.equipment.AddEquipment(Gear(weapon));
        if (upgrades.Has(MilitaryUpgrade.Armor))
        {
            pawn.apparel.Wear((Apparel)Gear("Apparel_PowerArmor"));
            pawn.apparel.Wear((Apparel)Gear("Apparel_PowerArmorHelmet"));
        }
        else if (upgraded)
        {
            pawn.apparel.Wear((Apparel)Gear("Apparel_FlakVest"));
            pawn.apparel.Wear((Apparel)Gear("Apparel_SimpleHelmet", ThingDefOf.Steel));
        }
        ApplyMedicineAndTraining(pawn, upgrades);

        ThingWithComps Gear(string name, ThingDef stuff = null)
        {
            var item = (ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(name), stuff);
            if (elite) item.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Excellent, ArtGenerationContext.Outsider);
            return item;
        }
    }

    internal static void ApplyMedicineAndTraining(Pawn pawn, MilitaryUpgrades upgrades)
    {
        if (upgrades.Has(MilitaryUpgrade.Medicine))
        {
            var medicine = ThingMaker.MakeThing(ThingDefOf.MedicineIndustrial);
            medicine.stackCount = 2;
            pawn.inventory.innerContainer.TryAdd(medicine);
        }
        if (upgrades.Has(MilitaryUpgrade.Elite))
        {
            Train(SkillDefOf.Shooting);
            Train(SkillDefOf.Melee);
        }

        void Train(SkillDef def)
        {
            var skill = pawn.skills.GetSkill(def);
            if (skill.Level < 12) skill.Level = 12 - skill.Aptitude;
        }
    }
}

public sealed class CompAbilityEffect_MiliraReinforcements : CompAbilityEffect_GeneralSupport
{
    private const float LandingRadius = 7f;
    private int Count => ((CompProperties_AbilityMiliraReinforcements)props).count;
    private static Faction Volunteers => Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction);

    public override string ExtraTooltipPart()
    {
        var upgrades = VolunteerSystemComponent.GetOrCreate()?.Upgrades;
        if (upgrades == null) return null;
        var effects = new List<string>();
        foreach (var upgrade in new[] { MilitaryUpgrade.Medicine, MilitaryUpgrade.Response, MilitaryUpgrade.Elite })
            if (upgrades.Has(upgrade)) effects.Add(("Volun.Store." + upgrade + ".Desc").Translate());
        return string.Join("\n", effects);
    }

    protected override bool IsUnlocked(VolunteerSystemComponent system) => system.MiliraSupportUnlocked;

    protected override string UnavailableOn(Map map) => CompAbilityEffect_VolunteerReinforcements.CheckAidUnavailable(map);

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        if (target.IsValid) GenDraw.DrawRadiusRing(target.Cell, LandingRadius);
    }

    protected override string InvalidTarget(Map map, IntVec3 cell) =>
        CompAbilityEffect_VolunteerReinforcements.CanLand(map, cell)
        && map.reachability.CanReachMapEdge(cell, TraverseParms.For(TraverseMode.NoPassClosedDoors))
            ? null : "Volun_SupportBlocked";

    protected override bool TrySend(Map map, IntVec3 cell)
    {
        var spots = CompAbilityEffect_VolunteerReinforcements.FindLandingSpots(map, cell, Count);
        if (spots == null) return false;

        Faction allies = Volunteers;
        var upgrades = VolunteerSystemComponent.GetOrCreate().Upgrades;
        List<Pawn> troops = new(Count);
        try
        {
            var request = new PawnGenerationRequest(VolunDefOf.Volun_ExiledMilira, allies,
                PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, mustBeCapableOfViolence: true, dontGiveWeapon: true,
                forbidAnyTitle: true, onlyUseForcedBackstories: true);
            for (int i = 0; i < Count; i++)
            {
                Pawn soldier = PawnGenerator.GeneratePawn(request);
                if (soldier == null) throw new InvalidOperationException("Could not generate Milira volunteer.");
                troops.Add(soldier);
                EquipMilira(soldier, upgrades);
            }
        }
        catch (Exception ex)
        {
            foreach (var soldier in troops)
                Find.WorldPawns.PassToWorld(soldier, PawnDiscardDecideMode.Discard);
            Log.Error($"[MiliraVolunteers] Milira reinforcements could not be prepared: {ex}");
            return false;
        }

        for (int i = 0; i < troops.Count; i++)
        {
            var pod = new ActiveTransporterInfo { SingleContainedThing = troops[i], leaveSlag = false };
            DropPodUtility.MakeDropPodAt(spots[i], map, pod, allies);
        }
        LordMaker.MakeNewLord(allies, new LordJob_VolunteerAid(allies, cell), map, troops);
        if (upgrades.Has(MilitaryUpgrade.Response))
            parent.StartCooldown(parent.CooldownTicksRemaining * 4 / 5);
        Messages.Message("Volun_SupportMiliraIncoming".Translate(Count.Named("COUNT")),
            new TargetInfo(cell, map), MessageTypeDefOf.PositiveEvent, false);
        return true;
    }

    private static void EquipMilira(Pawn pawn, MilitaryUpgrades upgrades)
    {
        bool elite = upgrades.Has(MilitaryUpgrade.Elite);
        if (MakeGear("Milira_MagneticRailRifle", elite) is { } railRifle)
            pawn.equipment.AddEquipment(railRifle);
        else if (MakeGear("Gun_ChargeRifle", elite) is { } fallbackGun)
            pawn.equipment.AddEquipment(fallbackGun);

        if (MakeGear("Milira_ArtemisArmor", elite) is Apparel armor)
            pawn.apparel.Wear(armor, dropReplacedApparel: false);
        if (MakeGear("Milira_ArtemisHelmet", elite) is Apparel helmet)
            pawn.apparel.Wear(helmet, dropReplacedApparel: false);

        CompAbilityEffect_VolunteerReinforcements.ApplyMedicineAndTraining(pawn, upgrades);

        static ThingWithComps MakeGear(string defName, bool eliteQuality)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null) return null;
            ThingDef stuff = def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null;
            var item = (ThingWithComps)ThingMaker.MakeThing(def, stuff);
            if (eliteQuality)
                item.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Excellent, ArtGenerationContext.Outsider);
            return item;
        }
    }
}

// 沿用原版友军的作战、集结、离场、受困与超时处理，只增加战斗结束后的撤离条件。
public sealed class LordJob_VolunteerAid : LordJob_AssistColony
{
    public LordJob_VolunteerAid() { }

    public LordJob_VolunteerAid(Faction faction, IntVec3 dropCenter) : base(faction, dropCenter) { }

    public override bool CanAutoAddPawns => false;

    public override StateGraph CreateGraph()
    {
        StateGraph graph = base.CreateGraph();
        foreach (Transition transition in graph.transitions)
        {
            if (transition.sources.Contains(graph.StartingToil) && transition.triggers.Any(t => t is Trigger_TicksPassed))
                transition.AddTrigger(new Trigger_BattleOver());
        }
        return graph;
    }

    private sealed class Trigger_BattleOver : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal) =>
            signal.type == TriggerSignalType.Tick && lord.ticksInToil > 0 && lord.ticksInToil % 120 == 0
            && lord.ownedPawns.Any(p => p.Spawned)
            && !CompAbilityEffect_VolunteerReinforcements.HasCommonThreat(lord.Map, lord.faction);
    }
}

public sealed class CompAbilityEffect_VolunteerOrbitalStrike : CompAbilityEffect_GeneralSupport
{
    // Milira_ChurchPermit_BombardmentI 的单轮炮击规格。
    private const int Shells = 10;
    private const float Radius = 11.9f;
    private static ThingDef Shell => DefDatabase<ThingDef>.GetNamedSilentFail("Milira_ChurchBombardmentI");
    private static float DangerRadius => Radius + Shell.skyfaller.explosionRadius;

    public override string ExtraTooltipPart() =>
        VolunteerSystemComponent.GetOrCreate()?.Upgrades.Has(MilitaryUpgrade.Orbital) == true
            ? "Volun.Store.Orbital.Desc".Translate().ToString() : null;

    protected override bool IsUnlocked(VolunteerSystemComponent system) => system.OrbitalSupportUnlocked;

    protected override string UnavailableOn(Map map)
    {
        if (Shell?.skyfaller == null) return "Volun_SupportUnavailable";
        return GenHostility.AnyHostileActiveThreatToPlayer(map) ? null : "Volun_SupportNoThreat";
    }

    public override void DrawEffectPreview(LocalTargetInfo target)
    {
        if (!target.IsValid || Shell?.skyfaller == null) return;
        GenDraw.DrawRadiusRing(target.Cell, Radius);
        GenDraw.DrawRadiusRing(target.Cell, DangerRadius, UnityEngine.Color.red);
    }

    protected override string InvalidTarget(Map map, IntVec3 cell)
    {
        if (cell.Roofed(map)) return "Volun_SupportStrikeRoof";
        if (!map.attackTargetsCache.TargetsHostileToColony.Any(t =>
                t.Thing.Position.InHorDistOf(cell, Radius) && GenHostility.IsActiveThreatToPlayer(t)))
            return "Volun_SupportStrikeEnemy";
        foreach (var pawn in map.mapPawns.AllPawnsSpawned)
        {
            if (pawn.Position.InHorDistOf(cell, DangerRadius) && pawn.Faction != null
                && !pawn.HostileTo(Faction.OfPlayer))
                return "Volun_SupportStrikeUnsafe";
        }
        return null;
    }

    protected override bool TrySend(Map map, IntVec3 cell)
    {
        var spots = GenRadial.RadialCellsAround(cell, Radius, true)
            .Where(c => c.InBounds(map) && !c.Roofed(map) && !c.Fogged(map))
            .InRandomOrder().Take(Shells).ToList();
        if (spots.Count != Shells) return false;
        bool fast = VolunteerSystemComponent.GetOrCreate()?.Upgrades.Has(MilitaryUpgrade.Orbital) == true;
        foreach (IntVec3 spot in spots)
        {
            var shell = SkyfallerMaker.SpawnSkyfaller(Shell, spot, map);
            if (fast) shell.ticksToImpact = Math.Max(1, shell.ticksToImpact - 180);
        }
        Messages.Message((fast ? "Volun.Store.FastStrike" : "Volun_SupportStrikeIncoming").Translate(), new TargetInfo(cell, map),
            MessageTypeDefOf.ThreatSmall, false);
        return true;
    }
}
