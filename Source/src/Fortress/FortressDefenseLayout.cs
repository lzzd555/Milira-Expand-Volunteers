using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using static MiliraVolunteers.FieldUnit;

namespace MiliraVolunteers;

public sealed partial class FortressDefense
{
    internal bool Build(Map map, Faction enemy)
    {
        if (deployed) return true;
        var yard = CellRect.CenteredOn(map.Center, 50);
        if (enemy == null || !yard.InBounds(map)) return false;
        foreach (var cell in yard)
            foreach (var thing in cell.GetThingList(map))
                if (thing.Faction == Faction.OfPlayer) return false;

        var layout = new Layout(map, enemy, this);
        try
        {
            layout.Clear(yard);
            int heavySide = Rand.Range(0, 4);
            for (int side = 0; side < 4; side++) layout.Side(side, side == heavySide);
            layout.Court();
            layout.EnsureApproach();
            MapGenerator.UsedRects.Add(yard);
            // 不让其他地形生成步骤遗留的揭雾点穿过内墙。
            MapGenerator.rootsToUnfog.RemoveAll(c => Radius(map.Center, c) <= 20);
            if (!MapGenerator.PlayerStartSpotValid || Radius(map.Center, MapGenerator.PlayerStartSpot) <= 20)
                MapGenerator.PlayerStartSpot = map.Center + IntVec3.South * 49;
            MapGenerator.rootsToUnfog.Add(map.Center + IntVec3.North * 48);
            deployed = true;
            return true;
        }
        catch (Exception ex)
        {
            layout.Rollback();
            Log.Error($"[MiliraVolunteers] Fortress deployment failed: {ex}");
            return false;
        }
    }

    // 第 11 版图纸以地图中心为原点，局部 y 向南。只旋转四面墙段，内院单独布置。
    private sealed class Layout(Map map, Faction enemy, FortressDefense defense)
    {
        private readonly List<Thing> structures = new();
        private readonly ThingDef stone = ThingDef.Named("BlocksSandstone");
        private readonly ThingDef plasma = ThingDef.Named("MiliraTurret_Plasma");
        private readonly ThingDef railgun = ThingDef.Named("MiliraTurret_HeavyRailGun");
        private readonly ThingDef pull = ThingDef.Named("Milira_TrapAttractive");
        private readonly ThingDef push = ThingDef.Named("Milira_TrapRepulsive");
        private readonly ThingDef cover = ThingDef.Named("Barricade");

        private IntVec3 At(int x, int y, int side = 0) => map.Center + new IntVec3(x, 0, -y).RotatedBy(new Rot4(side));

        internal void Clear(CellRect yard)
        {
            foreach (var c in yard) if (c.Roofed(map)) map.roofGrid.SetRoof(c, null);
            foreach (var c in yard)
            {
                var things = c.GetThingList(map);
                for (int i = things.Count - 1; i >= 0; i--)
                {
                    var t = things[i];
                    if (t.def.destroyable && (t is Building or Plant || t.def.category == ThingCategory.Item))
                        t.Destroy(DestroyMode.Vanish);
                }
                if (!c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy))
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.Gravel);
                int r = Radius(map.Center, c);
                if (r <= 20 || r is >= 35 and <= 38 || r is >= 23 and <= 26)
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
            }
        }

        // 外围留有可绕行的空地。仅当山体或深水完全封闭时才为远行队和背负者开路。
        internal void EnsureApproach()
        {
            var outside = At(-24,-48);
            if (map.reachability.CanReachMapEdge(outside, TraverseParms.For(TraverseMode.NoPassClosedDoors))) return;
            for (int y = -51; At(-24,y).InBounds(map); y--)
                for (int x = -25; x <= -23; x++)
                {
                    var c = At(x,y);
                    if (c.GetEdifice(map) is Mineable rock)
                    {
                        map.roofGrid.SetRoof(c, null);
                        rock.Destroy(DestroyMode.Vanish);
                    }
                    if (!c.Walkable(map)) map.terrainGrid.SetTerrain(c, TerrainDefOf.Gravel);
                }
        }

        private Thing Place(IntVec3 cell, ThingDef def, ThingDef stuff = null)
        {
            var thing = ThingMaker.MakeThing(def, stuff);
            if (def.CanHaveFaction) thing.SetFactionDirect(enemy);
            GenSpawn.Spawn(thing, cell, map, Rot4.North);
            structures.Add(thing);
            if (!thing.Spawned) throw new InvalidOperationException($"Cannot place {def.defName} at {cell}.");
            return thing;
        }

        private void Wall(IntVec3 cell, bool door)
        {
            if (door) Place(cell, ThingDefOf.Door, ThingDefOf.Steel);
            else Place(cell, ThingDefOf.Wall, stone);
        }

        private void Gun(ThingDef def, IntVec3 at)
        {
            var gun = (Building_Turret)Place(at, def);
            defense.turrets.Add(gun);
            gun.TryGetComp<CompCanBeDormant>()?.WakeUp();
            var rect = gun.OccupiedRect();
            foreach (var cell in rect.ExpandedBy(1).EdgeCells)
                Place(cell, ThingDefOf.Sandbags, ThingDefOf.Cloth);
        }

        internal void Side(int side, bool fortress)
        {
            IntVec3 Cell(int x, int y) => At(x, y, side);
            foreach (int r in new[] { 46, 45, 20, 19 })
                for (int x = -r; x < r; x++)
                {
                    if (r >= 45 && Math.Abs(Math.Abs(x) - 24) <= 2) continue;
                    Wall(Cell(x, -r), r <= 20 && Math.Abs(x - 9) <= 1);
                }

            foreach (int x in new[] { -24, 24 })
                for (int i = -2; i <= 2; i++)
                    for (int y = -49; y <= -37; y++) map.terrainGrid.SetTerrain(Cell(x+i,y), TerrainDefOf.PavedTile);

            foreach (var (x,y) in new[] { (-27,-39),(-16,-26),(15,-39),(26,-26),(34,-40),(40,-34) })
                Gun(plasma, Cell(x,y));
            // 偶数尺寸且朝北的建筑以占地西南格为锚点，先转两处对角再求最小值。
            var a = Cell(1,-28);
            var b = Cell(2,-27);
            Gun(railgun, new IntVec3(Math.Min(a.x,b.x), 0, Math.Min(a.z,b.z)));
            foreach (var (x,y) in new[] { (-34,-34),(-11,-32),(13,-32) }) Place(Cell(x,y), pull);
            foreach (var (x,y) in new[] { (-22,-32),(1,-34),(25,-34) }) Place(Cell(x,y), push);
            foreach (var (x,y) in new[] { (-32,-36),(-21,-35),(16,-36),(28,-35) })
                for (int i = 0; i < 4; i++) Place(Cell(x+i,y), cover, ThingDefOf.Steel);

            Guard(PawnI, Cell(-25,-28));
            Guard(PawnII, Cell(-14,-39));
            Guard(PawnIII, Cell(-5,-25));
            Guard(BishopI, Cell(10,-39));
            if (fortress)
                defense.rook = Guard(RookIV, Cell(18,-26), FortZone.Artillery);
            else
            {
                Guard(KnightII, Cell(18,-26));
                Guard(PawnIII, Cell(31,-41));
            }
        }

        internal void Court()
        {
            foreach (int sign in new[] { -1, 1 })
            {
                for (int dx = -6; dx <= 6; dx++)
                for (int dy = -6; dy <= 6; dy++)
                {
                    var cell = At(sign * (9 + dx), sign * (8 + dy));
                    map.terrainGrid.SetTerrain(cell, TerrainDefOf.PavedTile);
                    if (Math.Abs(dx) == 6 || Math.Abs(dy) == 6)
                        Wall(cell, dx == -6 && dy == 0 || dy == -6 && dx == 0);
                    else map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                }
            }

            // 北侧只放四张病床与被押者，床、角色、押送台和回传终端由任务各自登记。
            for (int x = -14; x <= -4; x++) Wall(At(x,-9), x == -9);
            Place(At(-12,-6), ThingDefOf.Table2x2c, stone);
            Place(At(-13,-6), ThingDefOf.Stool, ThingDefOf.WoodLog);
            foreach (int x in new[] { 4,8,12 }) Place(At(x,13), ThingDefOf.Shelf, ThingDefOf.Steel);

            Guard(PawnIV, At(-13,-7), FortZone.Watch);
            Guard(PawnIII, At(-12,-4), FortZone.Watch);
            Guard(PawnIII, At(-6,-7), FortZone.Watch);
            Guard(KnightI, At(-5,-4), FortZone.Watch);
            Guard(BishopIII, At(6,6), FortZone.Archive);
            Guard(BishopII, At(12,5), FortZone.Archive);
            Guard(PawnIII, At(12,11), FortZone.Archive);
            Guard(KnightI, At(6,11), FortZone.Archive);

            foreach (int sign in new[] { 1,-1 })
            {
                var squad = sign == 1 ? defense.alpha : defense.beta;
                squad.Add(Guard(KnightIII, At(sign,-3*sign), FortZone.Mobile));
                squad.Add(Guard(KnightI, At(sign,0), FortZone.Mobile));
                squad.Add(Guard(KnightI, At(4*sign,-3*sign), FortZone.Mobile));
            }
        }

        private Pawn Guard(FieldUnit unit, IntVec3 post, FortZone zone = FortZone.Wall)
        {
            if (!post.Standable(map) || post.GetFirstPawn(map) != null)
                throw new InvalidOperationException($"Blocked {unit} post at {post}.");
            var kind = FieldRosters.Kind(unit);
            if (!FieldRosters.Usable(kind)) throw new InvalidOperationException($"Missing guard {unit}.");
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, enemy, PawnGenerationContext.NonPlayer,
                map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true))
                ?? throw new InvalidOperationException($"Cannot generate {unit}.");
            defense.guards.Add(pawn);
            GenSpawn.Spawn(pawn, post, map);
            if (pawn.Map != map || pawn.Dead || pawn.Downed)
                throw new InvalidOperationException($"Failed to deploy {unit} at {post}.");
            pawn.TryGetComp<CompCanBeDormant>()?.WakeUp();
            LordMaker.MakeNewLord(enemy, new LordJob_FortressGuard(map.Center, post, zone), map, new[] { pawn });
            return pawn;
        }

        internal void Rollback()
        {
            foreach (var p in defense.guards)
                if (!p.Destroyed && !p.Discarded) p.Destroy(DestroyMode.Vanish);
            foreach (var t in structures) if (t.Spawned) t.Destroy(DestroyMode.Vanish);
            defense.guards.Clear();
            defense.turrets.Clear();
            defense.alpha.Clear();
            defense.beta.Clear();
            defense.rook = null;
        }
    }
}
