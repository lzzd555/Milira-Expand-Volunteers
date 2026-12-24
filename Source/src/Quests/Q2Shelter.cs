using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>地下救护所。坐标与 Ruins.html 一致，左上角为原点，向南递增。</summary>
public sealed class GenStep_Q2Shelter : GenStep
{
    public override int SeedPart => 346601951;
    private const int Side = 41;

    private static IntVec3 Cell(int x, int y) => new(x, 0, Side - 1 - y);

    internal enum Tile { Rock, Floor, Wall, Door }

    // 全部房间先画到格子上，最后只生成一次实体，避免重叠边界擦除相邻门和陈设。
    internal static Tile[,] Layout()
    {
        var tiles = new Tile[Side, Side];

        void Room(int left, int top, int right, int bottom)
        {
            for (int x = left; x <= right; x++)
            for (int y = top; y <= bottom; y++)
                tiles[x, y] = x == left || x == right || y == top || y == bottom
                    ? Tile.Wall : Tile.Floor;
        }

        void Clear(int left, int top, int right, int bottom)
        {
            for (int x = left; x <= right; x++)
            for (int y = top; y <= bottom; y++)
                tiles[x, y] = Tile.Floor;
        }

        Room(3, 32, 9, 38); // 返程平台
        Room(7, 28, 9, 32);
        Room(7, 28, 13, 30);
        Room(11, 25, 13, 30);
        Room(6, 25, 13, 27);
        Room(6, 22, 8, 27);
        Room(3, 15, 24, 23); // 分诊厅
        Room(5, 4, 15, 15); // 旧病房
        Room(17, 8, 27, 12);
        Room(17, 8, 21, 15);
        Room(26, 3, 37, 17); // 休眠舱
        Room(15, 23, 24, 33); // 执事值房
        Room(24, 25, 28, 29);
        Room(27, 21, 36, 33); // 机房

        Clear(7, 23, 7, 26);
        Clear(7, 26, 12, 26);
        Clear(12, 26, 12, 29);
        Clear(8, 29, 12, 29);
        Clear(8, 29, 8, 32);
        Clear(18, 12, 20, 15);
        Clear(21, 9, 21, 11);

        // 实体门将初始迷雾分开。通过门、拆墙或破门都可触发原版揭雾。
        tiles[7, 23] = tiles[10, 15] = tiles[26, 10] = Tile.Door;
        tiles[19, 23] = tiles[24, 27] = tiles[27, 27] = Tile.Door;
        return tiles;
    }

    public override void Generate(Map map, GenStepParams parms)
    {
        var tiles = Layout();
        var rock = ThingDefOf.Granite;
        // isUnderground 已在 MapGenerator 中覆盖厚岩顶。
        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            IntVec3 c = Cell(x, y);
            map.terrainGrid.SetTerrain(c, rock.building.naturalTerrain);
            if (tiles[x, y] != Tile.Rock)
                map.terrainGrid.SetTerrain(c, y >= 23 || tiles[x, y] == Tile.Wall
                    ? TerrainDefOf.AncientConcrete : TerrainDefOf.AncientTile);
        }

        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            switch (tiles[x, y])
            {
                case Tile.Rock:
                    GenSpawn.Spawn(rock, Cell(x, y), map);
                    break;
                case Tile.Wall:
                    GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.BlocksGranite), Cell(x, y), map);
                    break;
                case Tile.Door:
                    GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), Cell(x, y), map);
                    break;
            }
        }

        MapGenerator.PlayerStartSpot = Cell(5, 36);
        Q2Entrance.PlaceExit(map, Cell(5, 37));
        Furnish(map);
        QuestPart_VolunQ2.For(map)?.PlaceCasket(map, Cell(31, 7));
        new GenStep_Fog().Generate(map, parms);
    }

    private static void Furnish(Map map)
    {
        void Put(ThingDef def, int x, int y) => GenSpawn.Spawn(def, Cell(x, y), map);

        // 朝北的 1×2 病床以南半格为锚。保留冷冻室 (32,7) 的开舱操作位。
        foreach (int y in new[] { 7, 10, 13 })
        {
            Put(y == 7 ? ThingDef.Named("Volun_Q2CarvedBed") : ThingDefOf.AncientBed, 6, y);
            Put(ThingDefOf.AncientBed, 13, y);
        }
        foreach (int x in new[] { 4, 6, 8, 10 })
            Put(ThingDefOf.AncientCrate, x, 16);
        Put(ThingDefOf.AncientCrate, 4, 21);
        Put(ThingDefOf.AncientBed, 22, 17);
        Put(ThingDefOf.AncientBed, 22, 21);

        foreach (int x in new[] { 28, 35 })
        {
            Put(ThingDefOf.AncientSystemRack, x, 6);
            Put(ThingDefOf.AncientBed, x, 14);
        }

        Put(ThingDefOf.AncientSystemRack, 16, 26);
        Put(ThingDefOf.AncientSystemRack, 22, 26);
        GenSpawn.Spawn(ThingDef.Named("Volun_Q2ScoreDesk"), Cell(19, 30), map, Rot4.East);
        Put(ThingDefOf.AncientCrate, 18, 30);
        Put(ThingDefOf.AncientCrate, 21, 30);

        Put(ThingDef.Named("Volun_Q2Relay"), 29, 24);
        Put(ThingDefOf.AncientGenerator, 33, 24);
        Put(ThingDefOf.AncientGenerator, 29, 30);
        Put(ThingDefOf.AncientGenerator, 33, 30);

        ThingDef light = ThingDef.Named("Volun_Q2GuideLight");
        foreach (var (x, y) in new[] { (7,22), (10,19), (15,19), (18,15), (18,10), (24,9), (28,9) })
            Put(light, x, y);
    }

    // 物品放在陈设旁的空地上。升级旧档时原位可能已有物品，只在同一间屋内找空位。
    internal static void PlaceDossiers(Map map)
    {
        Place("Volun_Q2WardPage", 7, 7, 6, 5, 14, 14);
        Place("Volun_Q2OldScore", 19, 29, 16, 24, 23, 32);
        Place("Volun_Q2RelayLog", 31, 25, 28, 22, 35, 32);

        void Place(string name, int x, int y, int left, int top, int right, int bottom)
        {
            var def = ThingDef.Named(name);
            if (map.listerThings.ThingsOfDef(def).Count > 0) return;
            var area = CellRect.FromLimits(Cell(left, bottom), Cell(right, top));
            foreach (var c in GenRadial.RadialCellsAround(Cell(x, y), 12f, true))
            {
                if (!area.Contains(c) || !c.InBounds(map) || !c.Standable(map)
                    || c.GetFirstBuilding(map) != null || c.GetFirstItem(map) != null) continue;
                GenSpawn.Spawn(def, c, map);
                return;
            }
            Log.Warning($"[MiliraVolunteers] No free floor space for {name} in the Q2 shelter.");
        }
    }
}

/// <summary>保留旧存档中的建筑类型。揭雾和选中陈设均不阅读卷宗。</summary>
public sealed class Building_Q2ShelterClue : Building
{
    public override string GetInspectString() => def.description;
}

/// <summary>Ancot 卷宗在原版 UseItem 完成时执行此效果。允许带到地表或基地再阅读。</summary>
public sealed class CompUseEffect_Q2ReadScore : CompUseEffect
{
    public override void DoEffect(Pawn usedBy)
    {
        if (usedBy.Faction != Faction.OfPlayer) return;
        foreach (var quest in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (quest.State != QuestState.Ongoing || quest.root != VolunDefOf.Volun_Q2_Ruins) continue;
            quest.GetFirstPartOfType<QuestPart_VolunQ2>()?.ReadScore();
            return;
        }
    }
}
