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
/// 放置 Volun_RaidCamp 预制阵地（沙袋弧形防线+战斗痕迹）→ 薇拉+奥托落图（规范4）+ 武装
/// → 阵亡者尸体（叙事：缺口处两名义勇军士兵）→ 米莉拉 Combat 组从北面缺口外涌入围攻。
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

    // 预制阵地局部坐标（相对锚点，North 朝向；锚点=prefab 中心）
    private static readonly IntVec3 GunnerSpot = new(9, 0, 5);
    private static readonly IntVec3 ResearcherSpot = new(14, 0, 5);
    private static readonly IntVec3[] CorpseSpots = { new(9, 0, 1), new(12, 0, 2) };

    public override int SeedPart => 761234501;

    public override void Generate(Map map, GenStepParams parms)
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null)
        {
            return;
        }

        // 固定布局：地图中心附近找可放置锚点（地形边缘/水域等场景偏移重试）
        if (!TryPlaceCampPrefab(map, out IntVec3 anchor))
        {
            Log.Warning("[MiliraVolunteers] failed to place Volun_RaidCamp prefab — falling back without it");
            anchor = map.Center;
        }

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
            SpawnStoryNpc(map, gunner, LocalToWorld(anchor, GunnerSpot));
        }
        if (researcher.Faction != Faction.OfPlayer)
        {
            SpawnStoryNpc(map, researcher, LocalToWorld(anchor, ResearcherSpot));
        }
        bool firstRescue = story.GetFlag(StoryFlags.Q1Stage) == 1;
        if (firstRescue)
        {
            Equip(gunner, "Gun_BoltActionRifle");
            Equip(researcher, "Gun_Revolver");
        }
        SpawnFallenSoldiers(map, anchor);
        if (researcher.MapHeld == map)
        {
            SpawnOttoScrapUnit(map, anchor, researcher);
        }

        // 临时入队（用户定制）：进图即可指挥。RecruitToPlayer 幂等，奥托的废品护卫随行转派系
        Q1Finale.RecruitToPlayer(gunner);
        Q1Finale.RecruitToPlayer(researcher);
        if (firstRescue && gunner.MapHeld == map)
        {
            WoundGunner(gunner);
        }
        story.SetFlag(StoryFlags.Q1Stage, 2);
        Messages.Message("Volunteers.Q1.TempRecruited".Translate(), MessageTypeDefOf.PositiveEvent, false);

        Faction milira = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Milira_Faction"));
        if (milira == null)
        {
            Log.Error("[MiliraVolunteers] Milira_Faction missing — raid site generated without attackers");
            return;
        }

        List<Pawn> enemies = GenerateFixedAssaultSquad(map, milira);
        if (enemies.Count == 0)
        {
            Log.Warning("[MiliraVolunteers] Q1 assault group generated empty");
            return;
        }

        // 敌人在阵地北面（缺口方向）80 格外集结待机，AssaultDelayTicks 后远程压境——
        // 刷太近则总攻瞬间接火，待机窗口失去布防意义（用户定制）
        IntVec3 staging = anchor + new IntVec3(0, 0, -80);
        foreach (Pawn enemy in enemies)
        {
            IntVec3 cell = FindEnemyCell(map, staging);
            GenSpawn.Spawn(enemy, cell, map);
        }

        // 两段式 AI（用户定制）：待机集结 → 定时总攻二人；玩家先手时待机单位会还击
        var lordJob = new LordJob_VolunTimedAssault(
            milira,
            new List<Thing> { gunner, researcher },
            staging,
            AssaultDelayTicks);
        LordMaker.MakeNewLord(milira, lordJob, map, enemies);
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
                    Log.Warning($"[MiliraVolunteers] Q1 enemy {defName} generation failed: {ex.Message}");
                }
            }
        }
        return enemies;
    }

    /// <summary>prefab 局部坐标 → 世界坐标（SpawnPrefab 的 pos 为中心，root=左下角=中心-size/2）。</summary>
    private static IntVec3 LocalToWorld(IntVec3 anchor, IntVec3 local)
    {
        PrefabDef prefab = VolunDefOf.Volun_RaidCamp;
        IntVec3 half = new(prefab.size.x / 2, 0, prefab.size.z / 2);
        return anchor + (local - half);
    }

    /// <summary>
    /// 放置营地 prefab：①中心区域随机采样 100 次（十字螺旋对山地/湖泊地形覆盖差）；
    /// ②仍失败则在地图中心清障（DeSpawn 天然岩石）后强放——岩石山地形的主要失败因是
    /// CollapsedRocks 占位，而非地形本身；③水域等无法放置时返回 false（战斗照常，无建筑）。
    /// </summary>
    private static bool TryPlaceCampPrefab(Map map, out IntVec3 anchor)
    {
        PrefabDef prefab = VolunDefOf.Volun_RaidCamp;
        if (prefab == null)
        {
            anchor = IntVec3.Invalid;
            return false;
        }
        int minX = Mathf.Min(25, map.Size.x / 4);
        int minZ = Mathf.Min(25, map.Size.z / 4);
        for (int attempt = 0; attempt < 100; attempt++)
        {
            IntVec3 pos = new(Rand.RangeInclusive(minX, map.Size.x - minX), 0, Rand.RangeInclusive(minZ, map.Size.z - minZ));
            if (PrefabUtility.CanSpawnPrefab(prefab, map, pos, Rot4.North))
            {
                PrefabUtility.SpawnPrefab(prefab, map, pos, Rot4.North);
                anchor = pos;
                return true;
            }
        }
        // 清障兜底：中心区域 DeSpawn 天然岩石后强放（Wall 生成自带地基亲和检查会跳过极少数水格）
        IntVec3 best = map.Center;
        CellRect rect = CellRect.CenteredOn(best, prefab.size.x, prefab.size.z);
        foreach (IntVec3 cell in rect)
        {
            Building rock = cell.GetFirstBuilding(map);
            if (rock != null && !rock.Destroyed)
            {
                rock.Destroy();
            }
        }
        if (PrefabUtility.CanSpawnPrefab(prefab, map, best, Rot4.North))
        {
            PrefabUtility.SpawnPrefab(prefab, map, best, Rot4.North);
            anchor = best;
            return true;
        }
        // 水域/极端地形：无建筑开战（战斗生成不受影响）
        anchor = map.Center;
        return false;
    }

    /// <summary>敌人生成格：集结点周边（±6 格），可站立。</summary>
    private static IntVec3 FindEnemyCell(Map map, IntVec3 staging)
    {
        for (int attempt = 0; attempt < 60; attempt++)
        {
            IntVec3 candidate = staging + new IntVec3(Rand.RangeInclusive(-6, 6), 0, Rand.RangeInclusive(-6, 6));
            if (candidate.InBounds(map) && candidate.Standable(map))
            {
                return candidate;
            }
        }
        return CellFinder.RandomClosewalkCellNear(staging, map, 10);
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

    // 废品2 站位（墙围据守角内，奥托身旁）
    private static readonly IntVec3 ScrapSpot = new(12, 0, 6);

    /// <summary>
    /// 奥托的机械中枢与废品护卫（用户定制）：奥托自带 Mechlink（机械师），
    /// 控制一只手持废品弧脉冲卡宾枪的 Volun_Scrap_II 废品米莉安，随他守在据守角内。
    /// 入队时废品随奥托一并转玩家派系（Q1Finale.RecruitToPlayer）。
    /// 幂等：已有存活废品护卫（战斗中随队离图再进）不重复生成。
    /// </summary>
    private static void SpawnOttoScrapUnit(Map map, IntVec3 anchor, Pawn researcher)
    {
        if (researcher.mechanitor != null && researcher.mechanitor.ControlledPawns.Any())
        {
            return;
        }
        if (ModsConfig.BiotechActive
            && !researcher.health.hediffSet.HasHediff(HediffDefOf.MechlinkImplant))
        {
            // 原版 Mechlink 植入部位：大脑（CompProperties_UseEffectInstallImplant.bodyPart=Brain）
            BodyPartDef brainDef = DefDatabase<BodyPartDef>.GetNamedSilentFail("Brain");
            BodyPartRecord brain = brainDef == null ? null : researcher.RaceProps.body.GetPartsWithDef(brainDef).FirstOrFallback();
            researcher.health.AddHediff(HediffDefOf.MechlinkImplant, brain);
        }
        // 原版 ShouldBeMechanitor 要求玩家派系才建 tracker（义勇军时期的奥托不满足），
        // 手动补建；入队后 ShouldBeMechanitor 转 true，动态组件检查幂等无缝衔接
        researcher.mechanitor ??= new Pawn_MechanitorTracker(researcher);
        if (researcher.mechanitor == null || VolunDefOf.Volun_Scrap_II == null)
        {
            Log.Warning("[MiliraVolunteers] Otto mechanitor/scrap kind unavailable — scrap escort skipped");
            return;
        }
        var request = new PawnGenerationRequest(VolunDefOf.Volun_Scrap_II, researcher.Faction, PawnGenerationContext.NonPlayer, map.Tile)
        {
            ForceGenerateNewPawn = true,
            AllowDead = false,
            AllowDowned = false,
        };
        Pawn scrap;
        try
        {
            scrap = PawnGenerator.GeneratePawn(request);
        }
        catch (System.Exception ex)
        {
            Log.Warning($"[MiliraVolunteers] scrap escort generation failed: {ex.Message}");
            return;
        }
        IntVec3 cell = LocalToWorld(anchor, ScrapSpot);
        if (!cell.InBounds(map) || !cell.Standable(map))
        {
            cell = CellFinder.RandomClosewalkCellNear(LocalToWorld(anchor, ResearcherSpot), map, 4);
        }
        GenSpawn.Spawn(scrap, cell, map);
        Equip(scrap, "Volun_Weapon_ScrapArcCarbine");
        // 建立控制关系（本体规范：QuestPart_AssignMechToMechanitor 同款，Overseer 关系 reflexive 双向可查；
        // removeOnDeath=true，废品阵亡自动清理）。只 AssignPawnControlGroup 不建关系 = 无主人废品，不可指挥
        if (scrap.GetOverseer() == null)
        {
            researcher.relations.AddDirectRelation(PawnRelationDefOf.Overseer, scrap);
        }
        // 收入控制组（工作模式分组；内部 Notify_BandwidthChanged 同步 controlledPawns，带宽 2/6）
        researcher.mechanitor.AssignPawnControlGroup(scrap);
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
            IntVec3 cell = LocalToWorld(anchor, spot);
            if (!cell.InBounds(map) || !cell.Standable(map))
            {
                cell = CellFinder.RandomClosewalkCellNear(anchor, map, 10);
            }
            GenSpawn.Spawn(fallen, cell, map);
            fallen.Kill(null);
        }
    }
}
