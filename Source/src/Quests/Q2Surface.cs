using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>Q2 的时间线只看地表首次进图时间。死亡、读档或进入子地图都不推进或重置波次。</summary>
public sealed class Q2Surface : IExposable
{
    private const int Preparation = 7200;
    private const int FollowUp = 1800;
    private static readonly (int x, int y)[] StartCells =
        { (11, 16), (17, 16), (13, 15), (15, 15), (12, 12), (16, 12) };
    private static readonly (int x, int y)[] Posts = { (24, 41), (36, 41), (12, 25), (12, 28) };

    // 依次为士兵 I、士兵 II、禁卫军、百夫长、骑士 I、骑士 II。
    private static readonly int[] South = { 5, 2, 3, 0, 0, 0 }; // 1656
    private static readonly int[] East  = { 2, 1, 3, 1, 0, 0 }; // 1368
    private static readonly int[] West  = { 0, 0, 1, 0, 2, 2 }; // 1176

    private IntVec3 origin = IntVec3.Invalid;
    private int startedAt = -1;
    private int notified;
    private int issuedRefugees;
    private bool reinforced;
    private int survivors = -1;
    private List<Pawn> refugees = new();
    private Q2SurfaceSquad south = new(), east = new(), west = new();

    public bool Cleared => survivors >= 0;
    public int Survivors => Math.Max(0, survivors);
    private int FirstAttack => startedAt + Preparation;
    private int SecondAttack => FirstAttack + FollowUp;
    private int Alive => refugees.Count(p => p != null && !p.Destroyed && !p.Dead);

    public string Status
    {
        get
        {
            if (Cleared || startedAt < 0) return string.Empty;
            int now = Find.TickManager.TicksGame;
            if (now < FirstAttack)
                return "Volunteers.Q2Surface.Prepare".Translate(SecondsTo(FirstAttack, now).Named("SECONDS"));
            if (now < SecondAttack)
                return "Volunteers.Q2Surface.Flanks".Translate(SecondsTo(SecondAttack, now).Named("SECONDS"));
            return "Volunteers.Q2Surface.Remaining".Translate(
                (south.Active + east.Active + west.Active).Named("ENEMIES"), Alive.Named("ALIVE"));
        }
    }

    private static int SecondsTo(int due, int now) => (due - now + 59) / 60;
    private IntVec3 At(int x, int y) => origin + new IntVec3(x, 0, -y);

    public void Start(Map map, IntVec3 origin)
    {
        if (startedAt < 0 && !Cleared) this.origin = origin;
    }

    public void Tick(Map map)
    {
        if (map == null || Cleared || !origin.IsValid) return;
        int now = Find.TickManager.TicksGame;
        if (startedAt < 0)
        {
            if (!map.mapPawns.AnyFreeColonistSpawned) return;
            startedAt = now;
        }
        // 以绝对时刻为准；本任务不会被第一波的 AllEnemiesDefeated 信号直接结算。
        int phase = now < FirstAttack ? 1 : now < SecondAttack ? 2 : 3;
        if (phase == notified && (now - startedAt) % 60 != 0) return;
        if (issuedRefugees < StartCells.Length) SpawnRefugees(map);
        if (!south.Ready || (phase >= 2 && (!east.Ready || !west.Ready)))
        {
            Faction milira = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("Milira_Faction"));
            if (milira == null) return;
            IntVec3 center = At(30, 26);
            south.Assemble(map, milira, South, center, IntVec3.South, At(30, 43), FirstAttack);
            if (phase >= 2)
            {
                east.Assemble(map, milira, East, center, IntVec3.East, At(46, 26), SecondAttack);
                west.Assemble(map, milira, West, center, IntVec3.West, At(14, 26), SecondAttack);
            }
        }
        if (phase != notified)
        {
            notified = phase;
            string message = phase == 3 ? "Volunteers.Q2Surface.Attack".Translate() : Status;
            Messages.Message(message, new TargetInfo(At(14, 16), map),
                phase == 1 ? MessageTypeDefOf.NeutralEvent : MessageTypeDefOf.ThreatSmall, false);
        }
        if (phase < 2 || !south.Ready || south.Active > 0) return;
        if (!reinforced)
        {
            // 南面已经解除威胁，原步枪手可向中殿回援。没有召回倒地、离场或已被救走的人。
            for (int i = 0; i < 2 && i < refugees.Count; i++)
            {
                Pawn p = refugees[i];
                if (p?.Map != map || p.Downed || p.Dead ||
                    p.GetLord()?.CurLordToil is not LordToil_DefendPoint defend) continue;
                IntVec3 post = At(i == 0 ? 26 : 34, 23);
                if (!p.CanReach(post, PathEndMode.OnCell, Danger.Some)) continue;
                defend.SetDefendPoint(post);
                defend.UpdateAllDuties();
            }
            reinforced = true;
        }
        if (phase == 3 && issuedRefugees == 6 && east.Ready && west.Ready && east.Active == 0 && west.Active == 0)
            survivors = Alive;
    }

    private void SpawnRefugees(Map map)
    {
        Faction allies = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("Volun_Faction"));
        if (allies == null) return;
        PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("Volun_Q2Refugee");
        while (issuedRefugees < StartCells.Length)
        {
            int i = issuedRefugees;
            bool fighter = i < Posts.Length;
            (int x, int y) = StartCells[i];
            IntVec3 cell = At(x, y);
            Building_Bed bed = !fighter ? cell.GetFirstBuilding(map) as Building_Bed : null;
            if (bed != null) cell = bed.GetSleepingSlotPos(0);
            else if (!cell.Standable(map)) cell = CellFinder.RandomClosewalkCellNear(cell, map, 4);
            var request = new PawnGenerationRequest(kind, allies, PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true, mustBeCapableOfViolence: fighter, dontGiveWeapon: true,
                allowAddictions: false, validatorPreGear: p => fighter || HealthyLegs(p).Count() >= 2);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null) return;
            if (fighter)
            {
                pawn.skills.GetSkill(SkillDefOf.Shooting).Level = Rand.RangeInclusive(4, 6);
                ThingDef gun = DefDatabase<ThingDef>.GetNamed(i < 2 ? "Gun_BoltActionRifle" : "Gun_Revolver");
                pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(gun));
            }
            GenSpawn.Spawn(pawn, cell, map);
            refugees.Add(pawn);
            issuedRefugees++;
            if (fighter)
            {
                var post = Posts[i];
                LordMaker.MakeNewLord(allies, new LordJob_DefendPoint(At(post.x, post.y),
                    wanderRadius: 1.5f, defendRadius: 5f, addFleeToil: false), map, new[] { pawn });
            }
            else
            {
                // 双腿已止血的重挫伤，不附加倒计时失血；保留自然救治、搬运和伤势判定。
                foreach (BodyPartRecord leg in HealthyLegs(pawn).Take(2).ToList())
                {
                    Hediff injury = HediffMaker.MakeHediff(DefDatabase<HediffDef>.GetNamed("Bruise"), pawn, leg);
                    injury.Severity = pawn.health.hediffSet.GetPartHealth(leg) - 2f;
                    pawn.health.AddHediff(injury, leg);
                }
                if (bed != null) RestUtility.TuckIntoBed(bed, pawn, pawn, rescued: false);
            }
        }
    }

    private static IEnumerable<BodyPartRecord> HealthyLegs(Pawn pawn) =>
        pawn.health.hediffSet.GetNotMissingParts().Where(p => p.def == BodyPartDefOf.Leg
            && pawn.health.hediffSet.GetPartHealth(p) > 4f && !pawn.health.hediffSet.PartOrAnyAncestorHasDirectlyAddedParts(p));

    public void ExposeData()
    {
        Scribe_Values.Look(ref origin, "origin", IntVec3.Invalid);
        Scribe_Values.Look(ref startedAt, "startedAt", -1);
        Scribe_Values.Look(ref notified, "notified");
        Scribe_Values.Look(ref issuedRefugees, "issuedRefugees");
        Scribe_Values.Look(ref reinforced, "reinforced");
        Scribe_Values.Look(ref survivors, "survivors", -1);
        Scribe_Collections.Look(ref refugees, "refugees", LookMode.Reference);
        Scribe_Deep.Look(ref south, "south");
        Scribe_Deep.Look(ref east, "east");
        Scribe_Deep.Look(ref west, "west");
    }
}

public sealed class Q2SurfaceSquad : IExposable
{
    private static readonly string[] Kinds = { "PawnI", "PawnII", "PawnIII", "PawnIV", "KnightI", "KnightII" };
    private IntVec3 staging = IntVec3.Invalid;
    private List<Pawn> members = new();
    private int issued;
    private bool ready;

    public bool Ready => ready;
    public int Active => members.Count(p => p != null && !p.Dead && !p.Destroyed && !p.Downed && p.MapHeld != null);

    public void Assemble(Map map, Faction faction, int[] counts, IntVec3 center, IntVec3 direction, IntVec3 gate, int attackTick)
    {
        if (ready) return;
        if (!staging.IsValid)
        {
            staging = FindStaging(map, center, direction);
            if (!staging.IsValid) return;
        }
        var batch = new List<Pawn>();
        int slot = 0;
        for (int i = 0; i < Kinds.Length; i++)
        {
            for (int n = 0; n < counts[i]; n++)
            {
                if (slot++ < issued) continue;
                if (!CellFinder.TryRandomClosewalkCellNear(staging, map, 7, out var pos,
                    c => c.Standable(map) && c.GetFirstPawn(map) == null)) pos = staging;
                var kind = DefDatabase<PawnKindDef>.GetNamed("Milian_Mechanoid_" + Kinds[i]);
                var request = new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                    forceGenerateNewPawn: true, mustBeCapableOfViolence: true);
                Pawn pawn = PawnGenerator.GeneratePawn(request);
                if (pawn == null) break;
                GenSpawn.Spawn(pawn, pos, map);
                members.Add(pawn);
                batch.Add(pawn);
                issued++;
            }
            if (slot > issued) break;
        }
        if (batch.Count > 0)
            LordMaker.MakeNewLord(faction, new LordJob_Q2Advance(staging, gate, attackTick), map, batch);
        ready = issued == counts.Sum();
    }

    private static IntVec3 FindStaging(Map map, IntVec3 center, IntVec3 direction)
    {
        IntVec3 side = direction.RotatedBy(Rot4.East);
        IntVec3 best = IntVec3.Invalid;
        float bestScore = float.MinValue;
        var players = map.mapPawns.FreeColonistsSpawned;
        // 地形阻塞时扩展至同侧可达空地。优先选 80 格外、与玩家初始队伍相隔至少一个射程的集结点。
        for (int r = 80; r >= 36; r -= 4)
        {
            for (int offset = -68; offset <= 68; offset += 4)
            {
                IntVec3 pos = center + direction * r + side * offset;
                if (!pos.InBounds(map) || pos.DistanceToEdge(map) < 4 || !pos.Standable(map)) continue;
                float playerDistance = 45f;
                foreach (var colonist in players)
                    playerDistance = Math.Min(playerDistance, colonist.Position.DistanceTo(pos));
                float score = playerDistance - Math.Abs(offset) * .25f - (80 - r) * .5f;
                if (score <= bestScore || !map.reachability.CanReach(pos, center, PathEndMode.OnCell,
                    TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))) continue;
                bestScore = score;
                best = pos;
                if (score >= 45f) return best;
            }
        }
        if (best.IsValid) return best;
        // 极小地图或山体封住整面时，退到已整地的本侧院墙以外，避免永远等不到该波。
        IntVec3 rim = center + direction * 30;
        if (direction == IntVec3.South) rim += IntVec3.South * 4;
        return CellFinder.TryRandomClosewalkCellNear(rim, map, 3, out var cell,
            c => c.Standable(map) && c.GetFirstPawn(map) == null) ? cell : IntVec3.Invalid;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref staging, "staging", IntVec3.Invalid);
        Scribe_Collections.Look(ref members, "members", LookMode.Reference);
        Scribe_Values.Look(ref issued, "issued");
        Scribe_Values.Look(ref ready, "ready");
    }
}
