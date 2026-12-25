using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>所有坐标沿用设计图，(30,30) 为阵地中心。每增加一对炮台外墙向外扩一格。</summary>
internal sealed class BlackoutBase
{
    private static readonly (int x, int y)[] Lights = { (10,9), (14,51), (28,48), (7,40), (24,54), (6,19) };
    private static readonly (int x, int y)[] Heavies = { (13,36), (20,39) };
    private static readonly (int x, int y, int length, bool vertical)[] Cover =
    {
        (8,24,5,true), (18,12,5,false), (9,16,4,true), (26,19,4,true),
        (15,31,5,false), (22,42,5,false), (28,23,5,false), (24,28,5,true)
    };

    private static readonly (int x, int y)[] WingPosts =
    {
        (25,21), (20,13), (9,26), (10,18), (18,30), (25,19), (19,13), (11,18),
        (19,30), (10,24), (20,14), (9,22), (24,20)
    };
    private static readonly (int x, int y)[] CenterPosts =
    {
        (30,25), (30,35), (27,30), (33,30), (36,27), (24,33),
        (31,25), (29,35), (32,30), (28,29), (31,31)
    };

    private readonly Map map;
    private readonly QuestPart_VolunBlackout task;
    private readonly Faction enemy;
    private readonly ThingDef stone = ThingDef.Named("BlocksSandstone");
    private readonly Rot4 rot;
    private readonly IntVec3 center;
    private readonly int radius;
    private readonly List<Thing> structures = new();
    private readonly List<Pawn> soldiers = new();
    private BlackoutPlan Plan => task.Plan;

    private BlackoutBase(Map map, QuestPart_VolunBlackout task, Faction enemy, int attempt)
    {
        this.map = map;
        this.task = task;
        this.enemy = enemy;
        rot = new Rot4((map.uniqueID + attempt) & 3);
        radius = 26 + Plan.Light + Plan.Heavy - 3;
        int shift = attempt == 0 ? 0 : Math.Clamp(Math.Min(map.Size.x, map.Size.z) / 2 - radius - 8, 0, 10);
        center = map.Center + new IntVec3(shift, 0, shift).RotatedBy(rot);
    }

    internal static bool Build(Map map, QuestPart_VolunBlackout task)
    {
        if (task.Plan?.Valid != true) return false;
        var enemy = RescueBattle.Attackers(Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction));
        if (enemy == null) return false;
        // 同一张地图生成时最多换位两次。不重抽敌军、不重算报价，不在玩家进图后再刷兵。
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var field = new BlackoutBase(map, task, enemy, attempt);
            try
            {
                field.BuildSite();
                return true;
            }
            catch (Exception ex)
            {
                field.Rollback();
                if (attempt == 2) Log.Error($"[MiliraVolunteers] Blackout deployment failed after three attempts: {ex}");
                else Log.Warning($"[MiliraVolunteers] Retrying Blackout deployment elsewhere: {ex}");
            }
        }
        return false;
    }

    private void Rollback()
    {
        foreach (var p in soldiers)
        {
            if (p.Spawned) p.DeSpawn();
            if (!p.Destroyed && !p.Discarded && !p.IsWorldPawn())
                Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Discard);
        }
        foreach (var b in structures)
            if (b.Spawned) b.Destroy(DestroyMode.Vanish);
        task.TowerA = task.TowerB = null;
        task.Terminal = null;
    }

    private IntVec3 At(int x, int y, int side = 1) =>
        center + new IntVec3((x - 30) * side, 0, (30 - y) * side).RotatedBy(rot);

    private void BuildSite()
    {
        var yard = CellRect.CenteredOn(center, radius + 4);
        if (!yard.InBounds(map)) throw new InvalidOperationException("Blackout site is larger than map.");
        foreach (var c in yard)
            foreach (var thing in c.GetThingList(map))
                if (thing.Faction == Faction.OfPlayer)
                    throw new InvalidOperationException($"Blackout site overlaps player assets at {c}.");
        Clear(yard);
        PlaceBuildings();
        Deploy(Plan.Wing, WingPosts, 1, task.TowerA.Position);
        Deploy(Plan.Wing, WingPosts, -1, task.TowerB.Position);
        Deploy(Plan.Center, CenterPosts, 1, center);
        MapGenerator.UsedRects.Add(yard);
        MapGenerator.rootsToUnfog.Add(center);
    }

    private void Clear(CellRect yard)
    {
        foreach (var c in yard)
        {
            if (c.Roofed(map)) map.roofGrid.SetRoof(c, null);
            var list = c.GetThingList(map);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var t = list[i];
                if (t.def.destroyable && t.Faction == null && (t is Building or Plant || t.def.category == ThingCategory.Item))
                    t.Destroy(DestroyMode.Vanish);
            }
            if (!c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy)) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
        }
    }

    private void PlaceBuildings()
    {
        // 两个供能室、一个情报站，门格不另造墙。所有房间露天。
        Room(30, 30, 4, 3, 1, At(30, 27), At(30, 33));
        task.Terminal = (Building_BlackoutTerminal)Place(center, ThingDef.Named("Volun_BlackoutTerminal"));
        task.TowerA = Wing(1);
        task.TowerB = Wing(-1);
    }

    private Building_BlackoutTower Wing(int side)
    {
        int low = 30 - radius, high = 30 + radius;
        for (int k = low; k <= high; k++)
        {
            if (Math.Abs(k - 18) > 3 && Math.Abs(k - 32) > 3 && Math.Abs(k - 46) > 3)
                Place(At(low, k, side), ThingDefOf.Wall, stone);
            if (k != low && k != high && Math.Abs(k - 16) > 3 && Math.Abs(k - 30) > 3 && Math.Abs(k - 50) > 3)
                Place(At(k, high, side), ThingDefOf.Wall, stone);
        }
        Room(18, 21, 5, 5, side, At(23, 23, side));
        var tower = (Building_BlackoutTower)Place(At(18, 21, side), ThingDef.Named("Volun_BlackoutTower"));
        tower.Wing = side > 0 ? "A" : "B";

        foreach (var (x, y, length, vertical) in Cover)
            for (int j = 0; j < length; j++) Bag(x + (vertical ? 0 : j), y + (vertical ? j : 0));
        for (int i = 0; i < Plan.Light; i++)
        {
            var (x, y) = Lights[i];
            Gun(x, y, BlackoutPlan.LightDef);
            int sx = Math.Sign(x - 30), sy = Math.Sign(y - 30);
            for (int n = -1; n <= 1; n++) Bag(x + n, y + sy);
            if (i == 2) { Bag(x - 1, y); Bag(x + 1, y); }
            else { Bag(x + sx, y); Bag(x + sx, y - sy); }
        }
        for (int i = 0; i < Plan.Heavy; i++)
        {
            var (x, y) = Heavies[i];
            Gun(x, y, BlackoutPlan.HeavyDef);
            for (int dx = -2; dx <= 2; dx++)
            for (int dy = -2; dy <= 2; dy++)
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == 2 && !(dx == 2 && Math.Abs(dy) < 2))
                    Bag(x + dx, y + dy);
        }
        return tower;

        void Bag(int x, int y) => Place(At(x, y, side), ThingDefOf.Sandbags, ThingDefOf.Cloth);
        void Gun(int x, int y, string kind)
        {
            var turret = Building_BlackoutGun.Make(ThingDef.Named(kind), tower);
            Spawn(turret, At(x, y, side));
            turret.TryGetComp<CompCanBeDormant>()?.WakeUp();
        }
    }

    private void Room(int x, int y, int w, int h, int side, params IntVec3[] doors)
    {
        for (int u = -w; u <= w; u++)
        for (int v = -h; v <= h; v++)
        {
            IntVec3 cell = At(x + u, y + v, side);
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.PavedTile);
            if (Math.Abs(u) != w && Math.Abs(v) != h) continue;
            if (Array.IndexOf(doors, cell) >= 0) Place(cell, ThingDefOf.Door, ThingDefOf.Steel);
            else Place(cell, ThingDefOf.Wall, stone);
        }
    }

    private Thing Place(IntVec3 cell, ThingDef def, ThingDef stuff = null) => Spawn(ThingMaker.MakeThing(def, stuff), cell);

    private Thing Spawn(Thing t, IntVec3 cell)
    {
        if (t is not Building_BlackoutTerminal) t.SetFactionDirect(enemy);
        GenSpawn.Spawn(t, cell, map, Rot4.North);
        structures.Add(t);
        if (!t.Spawned) throw new InvalidOperationException($"Cannot place {t.def.defName} at {cell}");
        return t;
    }

    private void Deploy(List<PawnKindDef> roster, (int x, int y)[] posts, int side, IntVec3 objective)
    {
        for (int i = 0; i < roster.Count; i++)
        {
            var (x, y) = posts[i];
            IntVec3 post = At(x, y, side);
            var job = new LordJob_BlackoutGuard(center, task.TowerA.Position, objective, post, radius);
            if (post.GetFirstPawn(map) != null || !post.Standable(map))
            {
                if (!CellFinder.TryRandomClosewalkCellNear(post, map, 4, out post,
                    c => job.Inside(c) && c.GetFirstPawn(map) == null && c.GetEdifice(map) == null))
                    throw new InvalidOperationException("Blackout guard post blocked.");
            }
            var request = new PawnGenerationRequest(roster[i], enemy, PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true);
            var pawn = PawnGenerator.GeneratePawn(request) ?? throw new InvalidOperationException("Guard generation failed.");
            soldiers.Add(pawn);
            GenSpawn.Spawn(pawn, post, map);
            if (pawn.Map != map || pawn.Dead || pawn.Downed) throw new InvalidOperationException("Guard did not spawn.");
            pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
            LordMaker.MakeNewLord(enemy, job, map, new[] { pawn });
        }
    }
}
