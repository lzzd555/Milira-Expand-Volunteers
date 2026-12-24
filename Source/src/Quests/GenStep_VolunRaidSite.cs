using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>
/// Q1 遇袭营地内容生成（PLAN §2.1 + 用户定制：PrefabDef 固定布局）：
/// 放置居中阵地，薇拉与奥托落图后先处理入队、伤势与围攻，最后布置护卫和阵亡士兵。
/// 进图即临时入队。灰雀首次入场时负伤倒地，扳手与护卫可直接指挥。
/// 幂等：战斗已结束只放空营地；二人已随玩家（战斗中离图再进）不重复定点重生。
/// </summary>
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

    // 与营地建筑共用预制体坐标和朝向。
    private static readonly IntVec3 GunnerSpot = new(9, 0, 5);
    private static readonly IntVec3 ResearcherSpot = new(14, 0, 5);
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

        Pawn gunner = story.GetOrCreateNpc(NpcIdentity.GunnerTag);
        Pawn researcher = story.GetOrCreateNpc(NpcIdentity.ResearcherTag);
        if (gunner == null || researcher == null)
        {
            Log.Error("[MiliraVolunteers] Q1 story npcs unavailable — raid site generated empty");
            return;
        }
        // 不对已死亡的剧情人物重复生成战斗。
        if (gunner.Dead || researcher.Dead)
        {
            return;
        }

        // 二人已随玩家（战斗未结束离图后再进：随远征队进场，或已被接回殖民地）
        // → 不再定点重生，只重建敌军围攻；否则落图后立即临时入队
        if (gunner.Faction != Faction.OfPlayer)
        {
            SpawnStoryNpc(map, gunner, Q1Camp.LocalToWorld(anchor, GunnerSpot));
        }
        if (researcher.Faction != Faction.OfPlayer)
        {
            SpawnStoryNpc(map, researcher, Q1Camp.LocalToWorld(anchor, ResearcherSpot));
        }
        bool firstRescue = story.GetFlag(StoryFlags.Q1Stage) == 1;
        if (firstRescue)
        {
            Equip(gunner, "Gun_BoltActionRifle");
            Equip(researcher, "Gun_Revolver");
        }

        // 玩家派系才能正常初始化机械师与受控机兵的动态组件。
        Q1Finale.RecruitToPlayer(gunner);
        Q1Finale.RecruitToPlayer(researcher);
        if (firstRescue && gunner.MapHeld == map)
        {
            WoundGunner(gunner);
        }
        story.SetFlag(StoryFlags.Q1Stage, 2);
        Messages.Message("Volunteers.Q1.TempRecruited".Translate(), MessageTypeDefOf.PositiveEvent, false);

        SpawnAssault(map, anchor, gunner, researcher);
        if (firstRescue && researcher.MapHeld == map && ModsConfig.BiotechActive)
        {
            try
            {
                SpawnOttoScrapUnit(map, anchor, researcher);
            }
            catch (System.Exception ex)
            {
                Log.Error($"[MiliraVolunteers] Q1 Scrap-II setup failed: {ex}");
            }
        }
        SpawnFallenSoldiers(map, anchor);
    }

    private static void SpawnAssault(Map map, IntVec3 anchor, Pawn gunner, Pawn researcher)
    {
        Faction milira = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Milira_Faction"));
        if (milira == null)
        {
            Log.Error("[MiliraVolunteers] Milira_Faction missing — raid site generated without attackers");
            return;
        }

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
            new List<Thing> { gunner, researcher },
            staging,
            AssaultDelayTicks);
        LordMaker.MakeNewLord(milira, lordJob, map, enemies);
        if (Prefs.DevMode)
        {
            Log.Message($"[MiliraVolunteers] Q1 camp={anchor}, attackers={enemies.Count}, staging={staging}, gunnerDowned={gunner.Downed}");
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

    /// <summary>世界 pawn 落图（PLAN §3.2 规范4：Spawn 前必须 RemovePawn，防双重持有）。</summary>
    private static void SpawnStoryNpc(Map map, Pawn pawn, IntVec3 cell)
    {
        if (pawn.Spawned)
        {
            pawn.DeSpawn();
        }
        if (pawn.IsWorldPawn())
        {
            Find.WorldPawns.RemovePawn(pawn);
        }
        if (!cell.Standable(map))
        {
            cell = CellFinder.RandomClosewalkCellNear(cell, map, 6);
        }
        GenSpawn.Spawn(pawn, cell, map);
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

    private static readonly IntVec3 ScrapSpot = new(12, 0, 6);

    private static void SpawnOttoScrapUnit(Map map, IntVec3 anchor, Pawn researcher)
    {
        var hediffs = researcher.health.hediffSet;
        if (!hediffs.HasHediff(HediffDefOf.MechlinkImplant))
        {
            researcher.health.AddHediff(HediffDefOf.MechlinkImplant, hediffs.GetBrain());
        }
        if (!MechanitorUtility.IsMechanitor(researcher) || VolunDefOf.Volun_Scrap_II == null)
        {
            Log.Error("[MiliraVolunteers] Q1 mechanitor or Scrap-II unavailable");
            return;
        }
        if (researcher.mechanitor.OverseenPawns.Any(p => p.kindDef == VolunDefOf.Volun_Scrap_II && !p.Dead))
        {
            return;
        }

        var request = new PawnGenerationRequest(VolunDefOf.Volun_Scrap_II, Faction.OfPlayer,
            PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
            allowDead: false, allowDowned: false);
        Pawn scrap = PawnGenerator.GeneratePawn(request);
        if (scrap == null)
        {
            Log.Error("[MiliraVolunteers] Q1 Scrap-II generation failed");
            return;
        }
        IntVec3 cell = Q1Camp.LocalToWorld(anchor, ScrapSpot);
        if (!cell.InBounds(map) || !cell.Standable(map))
        {
            cell = CellFinder.RandomClosewalkCellNear(researcher.Position, map, 4);
        }
        GenSpawn.Spawn(scrap, cell, map);
        Equip(scrap, "Volun_Weapon_ScrapArcCarbine");
        AssignEscort(researcher, scrap);
    }

    private static void AssignEscort(Pawn researcher, Pawn scrap)
    {
        // AddDirectRelation 会先写入一方再访问另一方，必须先确认两侧均可完成绑定。
        // 原版 PawnRelationWorker_Overseer 负责分组与带宽更新。
        if (researcher.relations == null || scrap.relations == null || !researcher.mechanitor.CanOverseeSubject(scrap))
        {
            Log.Error("[MiliraVolunteers] Q1 Scrap-II missing relations, overseer component or bandwidth");
            return;
        }
        if (scrap.GetOverseer() == null)
        {
            researcher.relations.AddDirectRelation(PawnRelationDefOf.Overseer, scrap);
        }
        if (scrap.GetOverseer() != researcher || !scrap.IsColonyMechPlayerControlled)
        {
            Log.Error("[MiliraVolunteers] Q1 Scrap-II is not under Otto's control after assignment");
        }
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
