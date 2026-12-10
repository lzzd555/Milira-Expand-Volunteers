using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>
/// Q1 遇袭营地内容生成（PLAN §2.1）：薇拉+奥托落图（规范4：先 RemovePawn）+ 武装，
/// 米莉拉 Combat 组围攻（LordJob_AssaultThings）。幂等：战斗已结束/二人已入队则不再生成。
/// </summary>
public class GenStep_VolunRaidSite : GenStep
{
    // 固定围攻强度（Q1 为开局第 2 天剧情，不随威胁点膨胀）
    private const float AssaultPoints = 450f;

    public override int SeedPart => 761234501;

    public override void Generate(Map map, GenStepParams parms)
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        if (story == null)
        {
            return;
        }
        // 战斗已胜利（含图重建场景）→ 空营地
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
        // 双亡或已入玩家派系（救完再进图）→ 不生成战斗
        if (gunner.Dead || researcher.Dead || gunner.Faction == Faction.OfPlayer || researcher.Faction == Faction.OfPlayer)
        {
            return;
        }

        IntVec3 center = map.Center;
        SpawnStoryNpc(map, gunner, center, 8);
        SpawnStoryNpc(map, researcher, center, 8);
        GiveBattleLoadout(gunner, researcher);

        Faction milira = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Milira_Faction"));
        if (milira == null)
        {
            Log.Error("[MiliraVolunteers] Milira_Faction missing — raid site generated without attackers");
            return;
        }

        var groupParms = new PawnGroupMakerParms
        {
            groupKind = PawnGroupKindDefOf.Combat,
            tile = map.Tile,
            points = AssaultPoints,
            faction = milira,
            generateFightersOnly = true,
        };
        List<Pawn> enemies = PawnGroupMakerUtility.GeneratePawns(groupParms)?.ToList();
        if (enemies == null || enemies.Count == 0)
        {
            Log.Warning("[MiliraVolunteers] Q1 assault group generated empty");
            return;
        }

        foreach (Pawn enemy in enemies)
        {
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(center, map, 32, c => c.Standable(map));
            GenSpawn.Spawn(enemy, cell, map);
        }

        // 围攻二人（玩家参战后自动与袭击者敌对）
        var lordJob = new LordJob_AssaultThings(milira, new List<Thing> { gunner, researcher });
        LordMaker.MakeNewLord(milira, lordJob, map, enemies);

        story.SetFlag(StoryFlags.Q1Stage, 2);
    }

    /// <summary>世界 pawn 落图（PLAN §3.2 规范4：Spawn 前必须 RemovePawn，防双重持有）。</summary>
    private static void SpawnStoryNpc(Map map, Pawn pawn, IntVec3 near, int radius)
    {
        if (pawn.Spawned)
        {
            pawn.DeSpawn();
        }
        if (pawn.IsWorldPawn())
        {
            Find.WorldPawns.RemovePawn(pawn);
        }
        IntVec3 cell = CellFinder.RandomClosewalkCellNear(near, map, radius);
        GenSpawn.Spawn(pawn, cell, map);
    }

    /// <summary>战斗装束：薇拉栓动步枪、奥托左轮（"扳手"的贴身武器）——P4.2 入队后保留。</summary>
    private static void GiveBattleLoadout(Pawn gunner, Pawn researcher)
    {
        Equip(gunner, "Gun_BoltActionRifle");
        Equip(researcher, "Gun_Revolver");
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
}
