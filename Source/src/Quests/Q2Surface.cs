using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace MiliraVolunteers;

/// <summary>首名玩家自由殖民者进场后布防 45 秒。整支南队只生成一次，也可在待命期间被击退。</summary>
public sealed class Q2Surface : IExposable
{
    private const int TicksPerSecond = 60;
    private const int Preparation = 45 * TicksPerSecond;
    private static readonly (int x, int y)[] StartCells =
        { (11, 16), (17, 16), (13, 15), (15, 15), (12, 12), (16, 12) };
    private static readonly (int x, int y)[] Posts = { (24, 41), (36, 41), (12, 25), (12, 28) };

    private IntVec3 origin = IntVec3.Invalid;
    private int startedAt = -1;
    private int attackTick = -1;
    private int notified;
    private int issuedRefugees;
    private int survivors = -1;
    private List<Pawn> refugees = new();
    private Q2SurfaceSquad assault = new();

    // 旧版三队仅在读档、解析 Pawn 引用期间临时持有。
    private Q2SurfaceSquad[] legacySquads;
    private bool syncOrdersAfterLoad;

    public bool Cleared => survivors >= 0;
    public int Survivors => Math.Max(0, survivors);
    internal bool LegacyBattle => assault?.LegacyBattle == true;
    private int Alive => refugees.Count(p => p != null && !p.Destroyed && !p.Dead);

    public string Status
    {
        get
        {
            if (Cleared || startedAt < 0) return string.Empty;
            int now = Find.TickManager.TicksGame;
            if (now < attackTick)
                return "Volunteers.Q2Surface.Prepare".Translate(SecondsTo(attackTick, now).Named("SECONDS"));
            if (!assault.Ready) return "Volunteers.Q2Surface.Assembling".Translate();
            return "Volunteers.Q2Surface.Remaining".Translate(
                assault.Active.Named("ENEMIES"), Alive.Named("ALIVE"));
        }
    }

    private static int SecondsTo(int due, int now) => (due - now + TicksPerSecond - 1) / TicksPerSecond;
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
            attackTick = now + Preparation;
        }
        if (syncOrdersAfterLoad)
        {
            syncOrdersAfterLoad = false;
            assault.SyncAttackTick(attackTick);
        }

        // 只在首次进场、出发时刻和每秒检查一次。人员或敌军生成失败时仅补缺失的名额。
        int phase = now < attackTick ? 1 : 2;
        if (now != attackTick && (now - startedAt) % TicksPerSecond != 0) return;
        if (issuedRefugees < StartCells.Length) SpawnRefugees(map);
        if (!assault.Ready)
        {
            Faction milira = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("Milira_Faction"));
            if (milira != null)
                assault.Assemble(map, milira, At(30, 26), At(30, 43), attackTick);
        }

        // 布防中的空地图或尚未生成完整的队伍不算胜利。提前清场时不再播报出击。
        if (issuedRefugees == StartCells.Length && assault.Ready && assault.Active == 0)
        {
            survivors = Alive;
            return;
        }
        if (phase != notified && assault.Ready)
        {
            notified = phase;
            string message = phase == 1 ? Status : "Volunteers.Q2Surface.Attack".Translate();
            Messages.Message(message, new TargetInfo(At(14, 16), map),
                phase == 1 ? MessageTypeDefOf.NeutralEvent : MessageTypeDefOf.ThreatSmall, false);
        }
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
        Scribe_Values.Look(ref attackTick, "attackTick", -1);
        Scribe_Values.Look(ref notified, "notified");
        Scribe_Values.Look(ref issuedRefugees, "issuedRefugees");
        Scribe_Values.Look(ref survivors, "survivors", -1);
        Scribe_Collections.Look(ref refugees, "refugees", LookMode.Reference);
        Scribe_Deep.Look(ref assault, "assault");
        if (Scribe.mode == LoadSaveMode.LoadingVars && assault == null)
        {
            legacySquads = new Q2SurfaceSquad[3];
            Scribe_Deep.Look(ref legacySquads[0], "south");
            Scribe_Deep.Look(ref legacySquads[1], "east");
            Scribe_Deep.Look(ref legacySquads[2], "west");
        }
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            if (legacySquads != null)
            {
                assault = Q2SurfaceSquad.FromLegacy(legacySquads);
                legacySquads = null;
                notified = Math.Min(notified, 2);
            }
            if (startedAt >= 0 && attackTick < 0) attackTick = startedAt + Preparation;
            syncOrdersAfterLoad = LegacyBattle && !Cleared;
        }
    }
}

public sealed class Q2SurfaceSquad : IExposable
{
    // Milira 1.7：士兵Ⅰ、士兵Ⅱ、禁卫军、百夫长、骑士Ⅰ、骑士Ⅱ、主教Ⅰ。合计 13 台、2496 战力。
    private static readonly (string kind, int count)[] Roster =
    {
        ("PawnI", 4), ("PawnII", 2), ("PawnIII", 2), ("PawnIV", 1),
        ("KnightI", 2), ("KnightII", 1), ("BishopI", 1)
    };
    private static readonly int Size = Roster.Sum(group => group.count);

    private IntVec3 staging = IntVec3.Invalid;
    private List<Pawn> members = new();
    private int issued;
    private bool legacyBattle;

    public bool Ready => legacyBattle ? issued > 0 : issued == Size;
    internal bool LegacyBattle => legacyBattle;
    // 正常离图会 PassToWorld。短暂离图（例如跳跃）本身不能触发胜利。
    public int Active => members.Count(p => p != null && !p.Dead && !p.Destroyed && !p.Downed
        && (p.MapHeld != null || !p.IsWorldPawn()));

    internal static Q2SurfaceSquad FromLegacy(Q2SurfaceSquad[] squads)
    {
        // 引用解析后再合并。旧档已落地的队伍就是本次全部敌军，不替换旧角色，也不补刷未生成的两翼。
        var result = new Q2SurfaceSquad();
        foreach (var squad in squads)
        {
            if (squad == null) continue;
            result.issued += squad.issued;
            if (squad.members != null) result.members.AddRange(squad.members);
        }
        result.legacyBattle = result.issued > 0;
        return result;
    }

    internal void SyncAttackTick(int tick)
    {
        foreach (Pawn member in members)
            if (member?.Spawned == true && member.GetLord()?.LordJob is LordJob_Q2Advance job)
                job.SyncAttackTick(tick);
    }

    internal void Assemble(Map map, Faction faction, IntVec3 center, IntVec3 gate, int attackTick)
    {
        if (Ready) return;
        if (!staging.IsValid)
        {
            staging = FindStaging(map, center);
            if (!staging.IsValid) return;
        }
        var batch = new List<Pawn>();
        int slot = 0;
        foreach (var (suffix, count) in Roster)
        {
            for (int n = 0; n < count; n++)
            {
                if (slot++ < issued) continue;
                if (!CellFinder.TryRandomClosewalkCellNear(staging, map, 7, out var pos, Vacant)
                    && !CellFinder.TryRandomClosewalkCellNear(staging, map, 14, out pos, Vacant)) break;
                var kind = DefDatabase<PawnKindDef>.GetNamed("Milian_Mechanoid_" + suffix);
                var request = new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                    forceGenerateNewPawn: true, mustBeCapableOfViolence: true);
                Pawn pawn = PawnGenerator.GeneratePawn(request);
                if (pawn == null) break;
                GenSpawn.Spawn(pawn, pos, map);
                if (!pawn.Spawned || pawn.Map != map) break;
                members.Add(pawn);
                batch.Add(pawn);
                issued++;
            }
            if (slot > issued) break;
        }
        if (batch.Count > 0)
            LordMaker.MakeNewLord(faction, new LordJob_Q2Advance(staging, gate, attackTick), map, batch);

        bool Vacant(IntVec3 cell) => cell.GetFirstPawn(map) == null;
    }

    private static IntVec3 FindStaging(Map map, IntVec3 center)
    {
        IntVec3 best = IntVec3.Invalid;
        float bestScore = float.MinValue;
        var players = map.mapPawns.FreeColonistsSpawned;
        // 地形阻塞时扩展至同侧可达空地。优先选 80 格外、与玩家初始队伍相隔至少一个射程的集结点。
        for (int r = 80; r >= 36; r -= 4)
        {
            for (int offset = -68; offset <= 68; offset += 4)
            {
                IntVec3 pos = center + new IntVec3(offset, 0, -r);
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
        // 极小地图或山体封住南面时，退到已整地的南侧院墙以外，也要能通向中殿。
        IntVec3 rim = center + IntVec3.South * 34;
        return CellFinder.TryRandomClosewalkCellNear(rim, map, 3, out var cell,
            c => c.GetFirstPawn(map) == null && map.reachability.CanReach(c, center, PathEndMode.OnCell,
                TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly))) ? cell : IntVec3.Invalid;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref staging, "staging", IntVec3.Invalid);
        Scribe_Collections.Look(ref members, "members", LookMode.Reference);
        Scribe_Values.Look(ref issued, "issued");
        Scribe_Values.Look(ref legacyBattle, "legacyBattle");
    }
}
