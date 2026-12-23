using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>地表教堂。沿用 Ruins.html 的坐标，图纸左上为 (0, 0)，向东、向南递增。</summary>
public sealed class GenStep_Q2Church : GenStep
{
    public override int SeedPart => 15217062;

    public override void Generate(Map map, GenStepParams parms)
    {
        var area = ChooseArea(map);
        var origin = new IntVec3(area.minX, 0, area.maxZ);
        PrepareGround(map, area);
        new Church(map, origin).Build();
        MapGenerator.UsedRects.Add(area);
        QuestPart_VolunQ2.For(map)?.StartSurface(map, origin);
    }

    // 尽量就地利用开阔地，不让阵地偏向地图边缘而挤占三面敌军的集结区。
    private static CellRect ChooseArea(Map map)
    {
        var best = CellRect.CenteredOn(map.Center, 61, 61);
        int lowest = int.MaxValue;
        foreach (int dx in new[] { 0, -12, 12, -24, 24 })
        foreach (int dz in new[] { 0, -12, 12, -24, 24 })
        {
            var area = CellRect.CenteredOn(map.Center + new IntVec3(dx, 0, dz), 61, 61);
            if (area.minX < 8 || area.minZ < 8 || area.maxX >= map.Size.x - 8 || area.maxZ >= map.Size.z - 8) continue;
            int cost = dx * dx + dz * dz;
            foreach (var c in area)
            {
                if (cost >= lowest) break;
                if (c.GetFirstPawn(map) != null) cost += 50000;
                if (c.Roofed(map)) cost += 4;
                if (c.GetEdifice(map) != null || !c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Heavy))
                    cost += 5;
            }
            if (cost >= lowest) continue;
            lowest = cost;
            best = area;
            if (cost == 0) return best;
        }
        return best;
    }

    private static void PrepareGround(Map map, CellRect area)
    {
        // 先揭屋顶再移除地物，避免断墙与残余山顶重叠。
        foreach (var c in area) map.roofGrid.SetRoof(c, null);
        foreach (var c in area)
        {
            var list = c.GetThingList(map);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var t = list[i];
                if (t.def.destroyable && (t is Building || t is Plant || t.def.category == ThingCategory.Item))
                    t.Destroy();
            }
            if (!c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Heavy))
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
        }
    }

    private sealed class Church
    {
        private readonly Map map;
        private readonly IntVec3 origin;
        private readonly ThingDef stone = ThingDef.Named("BlocksSandstone");
        private readonly Faction allies = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("Volun_Faction"));

        public Church(Map map, IntVec3 origin)
        {
            this.map = map;
            this.origin = origin;
        }

        private IntVec3 Cell(int x, int y) => origin + new IntVec3(x, 0, -y);

        private Thing Place(int x, int y, ThingDef def, ThingDef stuff = null, Rot4? rotation = null, Faction faction = null)
        {
            Thing thing = ThingMaker.MakeThing(def, stuff);
            if (faction != null && def.CanHaveFaction) thing.SetFactionDirect(faction);
            return GenSpawn.Spawn(thing, Cell(x, y), map, rotation ?? Rot4.North);
        }

        private void Wall(int x, int y, int endX, int endY)
        {
            for (int j = y; j <= endY; j++)
            for (int i = x; i <= endX; i++)
            {
                if (Cell(i, j).GetEdifice(map) != null) continue;
                var wall = Place(i, j, ThingDefOf.Wall, stone);
                if (wall != null && Rand.Chance(.42f))
                    wall.HitPoints = (int)(wall.MaxHitPoints * Rand.Range(.53f, .91f));
            }
        }

        private void Floor(int x, int y, int endX, int endY, TerrainDef terrain = null)
        {
            for (int j = y; j <= endY; j++)
            for (int i = x; i <= endX; i++)
                map.terrainGrid.SetTerrain(Cell(i, j), terrain ?? TerrainDefOf.TileSandstone);
        }

        private void Wing(int x, int side, int south)
        {
            Floor(x, 11, x + 12, 21);
            for (int j = 11; j <= 21; j++)
            for (int i = x; i <= x + 12; i++)
            {
                if (i == side && j == 17 || i == south && j == 21)
                    Place(i, j, ThingDefOf.Door, ThingDefOf.WoodLog, faction: allies);
                else if (j == 11 || j == 21 || i == x || i == x + 12)
                    Wall(i, j, i, j);
            }
            for (int j = 11; j <= 21; j++)
            for (int i = x; i <= x + 12; i++)
                map.roofGrid.SetRoof(Cell(i, j), RoofDefOf.RoofConstructed);
            MapGenerator.rootsToUnfog.Add(Cell(x + 6, 16));
        }

        public void Build()
        {
            Floor(8, 21, 52, 31);
            Floor(20, 15, 40, 46);
            Floor(24, 9, 36, 15);
            Floor(26, 7, 34, 9);
            Floor(28, 13, 32, 46, TerrainDefOf.WoodPlankFloor);
            Wing(8, 20, 14);
            Wing(40, 40, 45);

            // 教堂北端的祭台和残破中殿。东西廊各有一处宽缺口，南面正门宽五格。
            Wall(25, 7, 35, 7);
            Wall(24, 8, 25, 8); Wall(35, 8, 36, 8);
            Wall(24, 9, 24, 15); Wall(36, 9, 36, 15);
            Wall(21, 15, 24, 15); Wall(36, 15, 39, 15);
            foreach (int x in new[] { 8, 52 })
            {
                Wall(x, 22, x, 24); Wall(x, 28, x, 31);
            }
            Wall(8, 31, 13, 31); Wall(17, 31, 20, 31);
            Wall(40, 31, 46, 31); Wall(50, 31, 52, 31);
            foreach (int x in new[] { 20, 40 })
            {
                Wall(x, 32, x, 36); Wall(x, 40, x, 46);
            }
            Wall(20, 46, 27, 46); Wall(33, 46, 40, 46);
            foreach (int x in new[] { 26, 34 }) Place(x, 11, ThingDefOf.Column, stone);
            Place(29, 13, ThingDefOf.Table2x2c, stone);
            foreach (int y in new[] { 19, 23, 29, 33, 37, 41, 44 })
            {
                Place(22, y, ThingDefOf.Column, stone);
                if (y != 37) Place(38, y, ThingDefOf.Column, stone);
            }
            foreach (int y in new[] { 32, 35, 38, 41, 44 })
            {
                for (int x = 23; x <= 37; x++)
                {
                    if (x >= 28 && x <= 32 || y == 38 && x >= 25 && x <= 27 || y == 35 && x == 33) continue;
                    // 沙袋内侧留出站位，避免家具与实际防守格重叠。
                    if (y == 41 && (x <= 26 || x >= 34)) continue;
                    Place(x, y, ThingDefOf.Stool, ThingDefOf.WoodLog);
                }
            }
            foreach (int x in new[] { 11, 49 })
            foreach (int y in new[] { 23, 24, 25, 28, 29 })
                Place(x, y, ThingDefOf.Sandbags, ThingDefOf.Cloth);
            foreach (int x in new[] { 24, 25, 26, 34, 35, 36 })
                Place(x, 42, ThingDefOf.Sandbags, ThingDefOf.Cloth);
            foreach (int x in new[] { 14, 15, 16, 17, 42, 43, 44, 45 })
                Place(x, 29, ThingDefOf.Sandbags, ThingDefOf.Cloth);

            // 1×2 床朝南时锚点就是北端床头。四个床头与难民布置共用一套坐标。
            foreach (int x in new[] { 10, 12, 16, 18 })
                Place(x, 12, ThingDefOf.Bed, ThingDefOf.WoodLog, Rot4.South);
            foreach (int x in new[] { 10, 17, 41, 49 })
                Place(x, 19, ThingDefOf.Shelf, ThingDefOf.WoodLog, Rot4.North);
            foreach (int x in new[] { 43, 46, 49 })
            {
                var booth = (Q2Booth)Place(x, 12, ThingDef.Named("Volun_Q2Booth"));
                booth.HasPanel = x == 49;
            }

            // 庭院、墓园与残塔
            foreach (var (x, stop) in new[] { (5,16), (21,31), (36,45), (49,54) }) Wall(x, 3, stop, 3);
            foreach (var (x, stop) in new[] { (5,12), (16,25), (34,44), (49,55) }) Wall(x, 55, stop, 55);
            foreach (int x in new[] { 4, 56 })
            foreach (var (y, stop) in new[] { (4,9), (13,20), (31,41), (46,54) }) Wall(x, y, x, stop);
            foreach (int x in new[] { 10, 13, 16, 44, 47, 50 })
            foreach (int y in new[] { 35, 39, 43 })
            {
                if (Rand.Chance(.18f)) continue;
                Floor(x, y, x, y + 1, TerrainDefOf.Soil);
                Place(x, y, ThingDefOf.Grave, rotation: Rot4.South);
            }
            foreach (int x in new[] { 9, 45 })
            {
                Wall(x, 48, x + 5, 48); Wall(x, 49, x, 52);
                Wall(x + 4, 52, x + 5, 52); Wall(x + 5, 50, x + 5, 51);
            }
            foreach (var (x, y) in new[] { (21,7), (17,37), (35,36), (43,40), (25,39), (53,19), (7,32), (15,46), (21,51), (39,50), (14,32), (39,24), (27,6) })
                FilthMaker.TryMakeFilth(Cell(x, y), map, ThingDefOf.Filth_RubbleBuilding, Rand.RangeInclusive(1, 3));
            MapGenerator.rootsToUnfog.Add(Cell(30, 26));
        }
    }
}
