using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>接头前由义勇军守住营地。仅首次给灰雀施伤、配发武器和创建废品Ⅱ。</summary>
public class GenStep_VolunRaidSite : GenStep
{
    // 固定围攻编队（约 1000 袭击点：1 百夫长 288 + 3 士兵 I 型 432 + 2 士兵 II 型 288 = 1008 点）
    private static readonly (string defName, int count)[] FixedAssaultSquad =
    {
        ("Milian_Mechanoid_PawnIV", 1), // 百夫长
        ("Milian_Mechanoid_PawnI", 3),  // 士兵 I 型
        ("Milian_Mechanoid_PawnII", 2), // 士兵 II 型
    };

    // 敌军待机时长（进图后多少 tick 才总攻；7200=120 秒，给玩家布阵先手的窗口）
    private const int AssaultDelayTicks = 7200;

    internal static bool IsAssaultKind(Pawn pawn)
    {
        foreach (var (defName, _) in FixedAssaultSquad)
            if (pawn.kindDef?.defName == defName) return true;
        return false;
    }

    // 与营地建筑共用预制体坐标和朝向。
    private static readonly IntVec3 GunnerSpot = new(9, 0, 5);
    private static readonly IntVec3 ResearcherSpot = new(14, 0, 5);
    private static readonly IntVec3 ScrapSpot = new(12, 0, 6);
    private static readonly IntVec3[] CorpseSpots = { new(9, 0, 1), new(12, 0, 1) };

    public override int SeedPart => 761234501;

    public override void Generate(Map map, GenStepParams parms)
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null)
        {
            return;
        }

        IntVec3 anchor = Q1Camp.Place(map);

        // 清场或撤离已结算，重建地图时只留空营地。
        if (story.GetFlag(StoryFlags.Q1Stage) >= 3)
        {
            return;
        }

        bool firstRescue = story.GetFlag(StoryFlags.Q1Stage) == 1;
        Faction volunteers = Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction);
        if (volunteers == null)
        {
            Log.Error("[MiliraVolunteers] Q1 cannot deploy defenders without Volun_Faction.");
            return;
        }

        // 二次进图只取原有对象。即使尸体已经被清理，也不能再创建同名角色。
        Pawn gunner = Survivor(NpcIdentity.GunnerTag);
        Pawn researcher = Survivor(NpcIdentity.ResearcherTag);
        if (gunner == null && researcher == null) return;

        Deploy(gunner, NpcIdentity.GunnerTag, GunnerSpot);
        Deploy(researcher, NpcIdentity.ResearcherTag, ResearcherSpot);
        if (firstRescue)
        {
            if (gunner?.Map == map)
            {
                Equip(gunner, "Gun_BoltActionRifle");
                WoundGunner(gunner);
            }
            if (researcher?.Map == map) Equip(researcher, "Gun_Revolver");
        }

        story.SetFlag(StoryFlags.Q1Stage, 2);
        if (ModsConfig.BiotechActive)
        {
            try
            {
                story.TryGetRegisteredNpc(Q1Guard.ScrapTag, out var scrap);
                if (firstRescue && researcher?.Map == map && scrap == null)
                {
                    var request = new PawnGenerationRequest(VolunDefOf.Volun_Scrap_II, volunteers,
                        PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                        allowDead: false, allowDowned: false);
                    scrap = PawnGenerator.GeneratePawn(request);
                }
                Deploy(scrap, Q1Guard.ScrapTag, ScrapSpot);
                if (scrap?.Map == map)
                {
                    if (firstRescue)
                    {
                        story.RegisterStoryNpc(Q1Guard.ScrapTag, scrap);
                        Equip(scrap, "Volun_Weapon_ScrapArcCarbine");
                    }
                    scrap.TryGetComp<CompCanBeDormant>()?.WakeUp();
                }
            }
            catch (System.Exception ex)
            {
                // 上游机体或装备生成异常时，仍生成敌军，让救援可以继续。
                Log.Error($"[MiliraVolunteers] Q1 Scrap-II setup failed: {ex}");
            }
        }

        if (story.GetFlag(StoryFlags.Q1Contacted) == 0 && researcher?.Map == map)
            Messages.Message("Volunteers.Q1.ContactHint".Translate(), researcher, MessageTypeDefOf.NeutralEvent, false);
        if (story.GetFlag(StoryFlags.Q1Cleared) == 0)
            SpawnAssault(map, anchor, gunner, researcher);
        SpawnFallenSoldiers(map, anchor);

        Pawn Survivor(string tag)
        {
            story.TryGetRegisteredNpc(tag, out var pawn);
            if (firstRescue && pawn == null) pawn = story.GetOrCreateNpc(tag);
            return pawn?.Dead == false ? pawn : null;
        }

        void Deploy(Pawn pawn, string tag, IntVec3 local)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.Spawned) return;
            // 不从玩家远行队、在途运输舱、家园或其他地图拉回已经撤出的角色。
            string stored = Q1Guard.StoredKey(tag);
            if (pawn.Faction == Faction.OfPlayer && story.GetFlag(stored) != pawn.thingIDNumber) return;
            if (pawn.ParentHolder != null && pawn.ParentHolder is not WorldPawns) return;
            if (pawn.IsWorldPawn()) Find.WorldPawns.RemovePawn(pawn);
            if (pawn.Dead || pawn.Destroyed) return;
            IntVec3 cell = Q1Camp.LocalToWorld(anchor, local);
            if (!cell.Standable(map)) cell = CellFinder.RandomClosewalkCellNear(cell, map, 4);
            GenSpawn.Spawn(pawn, cell, map);
            story.SetFlag(stored, 0);
            if (pawn.Faction == volunteers)
                LordMaker.MakeNewLord(volunteers, new LordJob_Q1Guard(cell), map, new[] { pawn });
        }
    }

    private static void SpawnAssault(Map map, IntVec3 anchor, Pawn gunner, Pawn researcher)
    {
        Faction milira = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Milira_Faction"));
        if (milira == null)
        {
            Log.Error("[MiliraVolunteers] Milira_Faction missing — raid site generated without attackers");
            return;
        }

        var targets = new List<Thing>();
        if (gunner?.Map == map) targets.Add(gunner);
        if (researcher?.Map == map) targets.Add(researcher);
        if (targets.Count == 0) return;

        List<Pawn> enemies = GenerateFixedAssaultSquad(map, milira);
        if (enemies.Count == 0)
        {
            Log.Error("[MiliraVolunteers] Q1 assault group generated empty");
            return;
        }

        IntVec3 staging = FindStaging(map, anchor);
        foreach (Pawn enemy in enemies)
        {
            if (!CellFinder.TryRandomClosewalkCellNear(staging, map, 6, out var cell,
                    c => c.GetFirstPawn(map) == null))
            {
                cell = staging;
            }
            GenSpawn.Spawn(enemy, cell, map);
        }

        // 两段式 AI（用户定制）：待机集结 → 定时总攻二人；玩家先手时待机单位会还击
        var lordJob = new LordJob_VolunTimedAssault(
            milira,
            targets,
            staging,
            AssaultDelayTicks);
        var part = Q1Rescue.ActivePart();
        if (part != null && part.site == map.Parent) part.RegisterAssault(enemies);
        LordMaker.MakeNewLord(milira, lordJob, map, enemies);
        if (Prefs.DevMode)
        {
            Log.Message($"[MiliraVolunteers] Q1 camp={anchor}, attackers={enemies.Count}, staging={staging}, gunnerDowned={gunner?.Downed}");
        }
    }

    /// <summary>按固定编队生成 Q1 围攻米莉安（1 百夫长 + 3 士兵 I + 2 士兵 II）。</summary>
    private static List<Pawn> GenerateFixedAssaultSquad(Map map, Faction milira)
    {
        var enemies = new List<Pawn>();
        foreach ((string defName, int count) in FixedAssaultSquad)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
            if (kind == null)
            {
                Log.Warning($"[MiliraVolunteers] Q1 enemy kind {defName} missing — skipped");
                continue;
            }
            for (int i = 0; i < count; i++)
            {
                var request = new PawnGenerationRequest(
                    kind,
                    milira,
                    PawnGenerationContext.NonPlayer,
                    map.Tile,
                    forceGenerateNewPawn: true,
                    allowDead: false,
                    allowDowned: false,
                    mustBeCapableOfViolence: true);
                try
                {
                    Pawn enemy = PawnGenerator.GeneratePawn(request);
                    if (enemy != null)
                    {
                        enemies.Add(enemy);
                    }
                }
                catch (System.Exception ex)
                {
                    Log.Error($"[MiliraVolunteers] Q1 enemy {defName} generation failed: {ex}");
                }
            }
        }
        return enemies;
    }

    // 从营地沿可通行格搜索。优先正北 80 格，山体截断时保持布防距离并向两侧绕行。
    private static IntVec3 FindStaging(Map map, IntVec3 anchor)
    {
        int distance = Mathf.Min(80, map.Size.z - anchor.z - 8);
        IntVec3 target = anchor + IntVec3.North * distance;
        IntVec3 best = anchor;
        float bestCost = float.MaxValue;
        map.floodFiller.FloodFill(anchor, c => c.Walkable(map) && c.GetDoor(map) == null, c =>
        {
            if (!c.Standable(map) || c.DistanceToEdge(map) < 4 || c.GetFirstPawn(map) != null)
            {
                return false;
            }
            float cost = Mathf.Abs(c.DistanceTo(anchor) - distance) + c.DistanceTo(target) * 0.25f;
            if (cost < bestCost)
            {
                bestCost = cost;
                best = c;
            }
            return c == target;
        });
        return best;
    }

    /// <summary>双腿受伤，再叠加疼痛与失血造成的意识下降。由原版移动能力判定倒地。</summary>
    private static void WoundGunner(Pawn gunner)
    {
        var health = gunner.health;
        var parts = health.hediffSet;
        var legs = parts.GetNotMissingParts()
            .Where(p => p.def == BodyPartDefOf.Leg && !parts.PartOrAnyAncestorHasDirectlyAddedParts(p))
            .OrderByDescending(p => parts.GetPartHealth(p))
            .Take(2).ToList();
        var bruise = DefDatabase<HediffDef>.GetNamed("Bruise");

        // 原版人腿 30 HP，保留各 9 HP。仅一处割伤流血，其余为自然愈合的挫伤。
        for (int i = 0; i < legs.Count; i++)
        {
            BodyPartRecord leg = legs[i];
            float targetHp = Mathf.Max(1f, Mathf.Round(leg.def.GetMaxHealth(gunner) * 0.30f));
            if (i == 0)
            {
                AddInjury(HediffDefOf.Cut, leg, Mathf.Min(8f, parts.GetPartHealth(leg) - targetHp));
            }
            AddInjury(bruise, leg, parts.GetPartHealth(leg) - targetHp);
        }

        // 32% 失血使意识降低 20 个百分点。正常人形约为意识 61%、移动 14%。
        const float initialBloodLoss = 0.32f;
        float loss = parts.GetFirstHediffOfDef(HediffDefOf.BloodLoss)?.Severity ?? 0f;
        if (loss < initialBloodLoss)
        {
            HealthUtility.AdjustSeverity(gunner, HediffDefOf.BloodLoss, initialBloodLoss - loss);
        }

        if (!gunner.Downed || !health.capacities.CanBeAwake || health.InPainShock
            || health.capacities.CapableOf(PawnCapacityDefOf.Moving) || parts.BleedRateTotal <= 0f)
        {
            Log.Warning($"[MiliraVolunteers] Unexpected Q1 injury state: downed={gunner.Downed}, "
                + $"consciousness={health.capacities.GetLevel(PawnCapacityDefOf.Consciousness)}, "
                + $"moving={health.capacities.GetLevel(PawnCapacityDefOf.Moving)}, bleed={parts.BleedRateTotal}");
        }

        void AddInjury(HediffDef def, BodyPartRecord leg, float severity)
        {
            if (severity <= 0f) return;
            Hediff wound = HediffMaker.MakeHediff(def, gunner, leg);
            wound.Severity = severity;
            if (!health.WouldDieAfterAddingHediff(wound))
            {
                health.AddHediff(wound);
            }
        }
    }

    private static void Equip(Pawn pawn, string thingDefName)
    {
        if (pawn?.equipment?.Primary != null)
        {
            return; // 已有武器（存读档重建图场景）
        }
        ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(thingDefName);
        if (def == null)
        {
            Log.Warning($"[MiliraVolunteers] weapon def {thingDefName} missing");
            return;
        }
        ThingWithComps weapon = (ThingWithComps)ThingMaker.MakeThing(def);
        pawn.equipment.AddEquipment(weapon);
    }

    /// <summary>阵亡者叙事：缺口处两名义勇军士兵遗体（生成后即 Kill，尸体与随身装备留在原地）。</summary>
    private static void SpawnFallenSoldiers(Map map, IntVec3 anchor)
    {
        Faction volun = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Volun_Faction"));
        if (volun == null)
        {
            return;
        }
        foreach (IntVec3 spot in CorpseSpots)
        {
            PawnKindDef kind = VolunDefOf.Volun_Soldier;
            if (kind == null)
            {
                return;
            }
            var request = new PawnGenerationRequest(kind, volun, PawnGenerationContext.NonPlayer, map.Tile)
            {
                ForceGenerateNewPawn = true,
                AllowDead = false,
                AllowDowned = false,
                DontGiveWeapon = true,
            };
            Pawn fallen;
            try
            {
                fallen = PawnGenerator.GeneratePawn(request);
            }
            catch
            {
                continue; // 氛围件，失败即跳过
            }
            IntVec3 cell = Q1Camp.LocalToWorld(anchor, spot);
            if (!cell.InBounds(map) || !cell.Standable(map))
            {
                cell = CellFinder.RandomClosewalkCellNear(anchor, map, 10);
            }
            GenSpawn.Spawn(fallen, cell, map);
            fallen.Kill(null);
        }
    }
}
