using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>战场上的人由地图或运输队持有，接应后由任务持有。通关时再移交指挥部。</summary>
public sealed class FortressRescue : IExposable
{
    private enum Outcome { Waiting, Saved, Dead, Missing }

    private sealed class Detainee : IExposable
    {
        internal Pawn Person;
        internal string Name;
        internal Outcome Result;
        internal bool Joined;

        internal void CheckLoss()
        {
            if (Result != Outcome.Waiting) return;
            if (Person?.Dead == true) Result = Outcome.Dead;
            else if (Person == null || Person.Destroyed || Person.Discarded) Result = Outcome.Missing;
        }

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving) CheckLoss();
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref Result, "result");
            Scribe_Values.Look(ref Joined, "joined");
            if (Result == Outcome.Saved) Scribe_Deep.Look(ref Person, "evacuated");
            else if (Result == Outcome.Waiting) Scribe_References.Look(ref Person, "pawn");
        }

        internal string Status
        {
            get
            {
                string key = Result switch
                {
                    Outcome.Saved => "Saved",
                    Outcome.Dead => "Dead",
                    Outcome.Missing => "Missing",
                    _ when Person?.IsPrisonerOfColony == true || Person?.IsSlaveOfColony == true => "Release",
                    _ when HeldByOthers(Person) => "Captured",
                    _ when !Joined => "Locked",
                    _ when Person?.IsPrisoner == true => "Captured",
                    _ when Person?.Downed == true => "Carry",
                    _ => "Walk"
                };
                return ("Volun.Q3.Rescue." + key).Translate();
            }
        }
    }

    private static readonly string[] Roles = ["Courier", "Mechanist", "Drummer", "JailDoctor"];
    private static HediffDef Restraints => HediffDef.Named("Volun_Q3Restraints");
    private List<Detainee> roster = new();
    private QuestPart_ExtraFaction guests;
    private bool opened;
    internal int Saved => roster.Count(x => x.Result == Outcome.Saved);
    internal int Dead => roster.Count(x => x.Result == Outcome.Dead);
    internal bool Failed => Dead == Roles.Length || roster.Any(x => x.Result == Outcome.Missing);
    private static bool HeldByOthers(Pawn p) =>
        p?.ParentHolder is Pawn_CarryTracker carrier && carrier.pawn.Faction != Faction.OfPlayer;

    internal string Summary
    {
        get
        {
            int missing = roster.Count(x => x.Result == Outcome.Missing);
            string text = "Volun.Q3.Rescue.Summary".Translate(Saved.Named("SAFE"), Dead.Named("DEAD"),
                (roster.Count - Saved - Dead - missing).Named("WAITING"));
            for (int i = 0; i < roster.Count; i++)
            {
                var record = roster[i];
                text += "\n" + "Volun.Q3.Rescue.Row".Translate(record.Name.Named("NAME"),
                    ("Volun.Q3.Rescue." + Roles[i]).Translate().Named("ROLE"), record.Status.Named("STATE"));
                if (!opened) text += "  " + ("Volun.Q3.Rescue.Clue" + Roles[i]).Translate();
            }
            return text;
        }
    }

    public void ExposeData()
    {
        Scribe_Collections.Look(ref roster, "roster", LookMode.Deep);
        Scribe_References.Look(ref guests, "guestPart");
        Scribe_Values.Look(ref opened, "opened");
        if (Scribe.mode == LoadSaveMode.PostLoadInit) roster ??= new();
    }

    // 必须随任务注册，QuestManager 在登记时才会缓存临时成员的原派系。
    internal static void AddGuestPart(Quest quest)
    {
        var allies = Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction)
            ?? throw new InvalidOperationException("Missing volunteers for the fortress.");
        var part = quest.AddPart<QuestPart_ExtraFaction>();
        part.extraFaction = new ExtraFaction(allies, ExtraFactionType.HomeFaction);
        part.inSignalEnable = quest.InitiateSignal;
        quest.GetFirstPartOfType<QuestPart_VolunQ3>().Rescue.guests = part;
    }

    internal bool Build(Map map)
    {
        if (roster.Count != 0) return roster.Count == Roles.Length;
        var enemy = QuestPart_VolunQ3.For(map)?.Enemy;
        var allies = guests?.extraFaction?.faction;
        if (enemy == null || allies == null) return false;
        var beds = new List<Building_Bed>();
        bool built = false;
        try
        {
            for (int i = 0; i < Roles.Length; i++)
            {
                var pawn = Generate(map, allies, i);
                if (pawn == null) return false;
                roster.Add(new Detainee { Person = pawn, Name = pawn.LabelShortCap });
                var bed = (Building_Bed)ThingMaker.MakeThing(ThingDef.Named("Bed"), ThingDefOf.Steel);
                bed.SetFactionDirect(enemy);
                var cell = map.Center + new IntVec3(-13 + i * 3, 0, 12);
                GenSpawn.Spawn(bed, cell, map, Rot4.South);
                beds.Add(bed);
                bed.ForPrisoners = true;
                GenSpawn.Spawn(pawn, bed.GetSleepingSlotPos(0), map);
                if (pawn.Map != map || pawn.Dead) return false;
                pawn.guest.SetGuestStatus(enemy, GuestStatus.Prisoner);
            }
            built = true;
            return true;
        }
        finally
        {
            if (!built)
            {
                foreach (var record in roster) Discard(record.Person);
                roster.Clear();
                foreach (var bed in beds) if (bed.Spawned) bed.Destroy();
            }
        }
    }

    private static void Discard(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.Discarded) return;
        if (pawn.Spawned) pawn.DeSpawn();
        if (!pawn.IsWorldPawn()) Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
    }

    private static Pawn Generate(Map map, Faction allies, int index)
    {
        var kind = DefDatabase<PawnKindDef>.GetNamed("Volun_Q3" + Roles[index]);
        var request = new PawnGenerationRequest(kind, allies, PawnGenerationContext.NonPlayer, map.Tile,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false,
            forbidAnyTitle: true, forceRecruitable: true, dontGiveWeapon: true, onlyUseForcedBackstories: true);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var pawn = PawnGenerator.GeneratePawn(request);
            if (pawn == null) return null;
            pawn.ChangeKind(VolunDefOf.Volun_ExiledMilira);
            pawn.equipment?.DestroyAllEquipment();
            float originalChance = pawn.health.overrideDeathOnDownedChance;
            pawn.health.overrideDeathOnDownedChance = 0f;
            try
            {
                if (!pawn.Downed && pawn.health.hediffSet.BleedRateTotal == 0 && (index != 1 || WoundLegs(pawn)))
                {
                    pawn.health.AddHediff(Restraints);
                    if (!pawn.Dead) return pawn;
                }
            }
            finally { pawn.health.overrideDeathOnDownedChance = originalChance; }
            Discard(pawn);
        }
        return null;
    }

    // 先验证伤势本身足以暂时倒地，再给四人统一施加拘束，避免开锁后伤员立刻站起。
    private static bool WoundLegs(Pawn pawn)
    {
        var set = pawn.health.hediffSet;
        var legs = set.GetNotMissingParts().Where(p => p.def == BodyPartDefOf.Leg
            && !set.PartOrAnyAncestorHasDirectlyAddedParts(p) && set.GetPartHealth(p) >= 20f).ToList();
        if (legs.Count != 2) return false;
        foreach (var leg in legs)
        {
            var wound = HediffMaker.MakeHediff(HediffDef.Named("Bruise"), pawn, leg);
            wound.Severity = set.GetPartHealth(leg) - 3f;
            if (pawn.health.WouldDieAfterAddingHediff(wound)) return false;
            pawn.health.AddHediff(wound);
            wound.Tended(0.8f, 1f);
        }
        return !pawn.Dead && pawn.Downed && set.BleedRateTotal == 0f;
    }

    private static void RemoveRestraints(Pawn p)
    {
        if (p.health.hediffSet.GetFirstHediffOfDef(Restraints) is Hediff restraint)
            p.health.RemoveHediff(restraint);
    }

    private void Join(Detainee record)
    {
        var p = record.Person;
        // 只解除这座要塞的监押，不从其他派系、奴役关系或玩家监狱中强行夺人。
        if (p.IsSlave || (p.IsPrisoner && p.HostFaction != guests.quest.GetFirstPartOfType<QuestPart_VolunQ3>()?.Enemy))
            return;
        if (p.IsPrisoner) p.guest.SetGuestStatus(null);
        p.guest.Released = false;
        if (!guests.affectedPawns.Contains(p)) guests.affectedPawns.Add(p);
        if (p.Faction != Faction.OfPlayer) p.SetFaction(Faction.OfPlayer);
        RemoveRestraints(p);
        if (p.Spawned && !p.Downed && !p.InMentalState && p.drafter != null)
            p.drafter.Drafted = true;
        record.Joined = true;
    }

    internal void Observe(Map map, bool released, bool secured)
    {
        if (released && !opened)
        {
            opened = true;
            var door = (map.Center + new IntVec3(-9, 0, 9)).GetDoor(map);
            if (door != null && door.Faction != Faction.OfPlayer) door.SetFaction(Faction.OfPlayer);
        }
        foreach (var record in roster)
        {
            record.CheckLoss();
            if (record.Result != Outcome.Waiting || !released) continue;
            Pawn p = record.Person;
            if (p.teleporting || HeldByOthers(p)) continue;
            Map held = p.SpawnedParentOrMe?.Map ?? p.MapHeld;
            bool evacuated = held != null ? held != map && held.IsPlayerHome && held.Parent is not Site
                : p.GetCaravan() is { Spawned: true, IsPlayerControlled: true }
                    || ThingOwnerUtility.GetAnyParent<TravellingTransporters>(p) is { Spawned: true, IsPlayerControlled: true };
            if (held != map && !evacuated) continue;
            if (!record.Joined) Join(record);
            if (!record.Joined || p.IsPrisoner || p.IsSlave || (!evacuated && !secured)) continue;
            if (!TakeCustody(p)) continue;
            record.Result = Outcome.Saved;
        }
    }

    private bool TakeCustody(Pawn p)
    {
        // 只从已交给世界层的远行队、运输舱或本图背负者接人，不能拆出飞行中的跳跃者。
        if (p.GetCaravan() is Caravan party && party.ContainsPawn(p))
        {
            var members = party.PawnsListForReading;
            if (members.Count > 1 && members.All(q => q == p || !party.IsOwner(q))) return false;
            if (members.Count > 1) CaravanInventoryUtility.MoveAllInventoryToSomeoneElse(p, members);
            party.RemovePawn(p);
            if (members.Count == 0 && party.Spawned) party.Destroy();
        }
        else if (p.Spawned)
        {
            p.DropAndForbidEverything();
            p.DeSpawn();
        }
        else if (p.ParentHolder is Pawn_CarryTracker or ActiveTransporterInfo)
        {
            if (p.holdingOwner?.Remove(p) != true) return false;
        }
        else return false;
        if (p.IsWorldPawn()) Find.WorldPawns.RemovePawn(p);
        ReturnToVolunteers(p);
        return true;
    }

    private void ReturnToVolunteers(Pawn p)
    {
        var allies = guests.extraFaction?.faction;
        if (allies != null && p.Faction == Faction.OfPlayer) p.SetFaction(allies);
        guests.affectedPawns.Remove(p);
    }

    internal void Finish(bool success)
    {
        foreach (var record in roster)
        {
            if (record.Person is not { Dead: false, Destroyed: false, Discarded: false } p) continue;
            if (record.Result == Outcome.Saved)
            {
                if (success) Placements.Accept(p);
                else Find.WorldPawns.PassToWorld(p);
                record.Person = null;
            }
            else if (record.Result == Outcome.Waiting)
            {
                RemoveRestraints(p);
                if (record.Joined) ReturnToVolunteers(p);
            }
        }
        guests?.affectedPawns.Clear();
    }

    private static FortressRescuePlacements Placements => Current.Game?.GetComponent<FortressRescuePlacements>();
    internal static bool HasPlacement => Placements?.Pending == true;
    internal static void OpenPlacement(Map destination = null)
    {
        if (HasPlacement) Placements.Show(destination ?? Find.CurrentMap);
    }
}
