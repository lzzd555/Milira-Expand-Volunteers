using System;
using System.Collections.Generic;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>全局仅存待接卡片。进行中的任务以 QuestManager 为准。</summary>
public class VolunteerMissionPool : IExposable
{
    public const int Day = 60000;
    public const int Deadline = 3 * Day;
    private const int RefillDelay = Day / 2;
    private List<VolunteerOffer> offers = new();
    private List<int> refills = new();
    private Dictionary<string, int> lastOffered = new();
    private Dictionary<string, int> retryAfter = new();
    private int smallReadyAt;
    private int largeReadyAt;
    private int nextId = 1;
    private int chapter;
    private int nextCheck;

    public IReadOnlyList<VolunteerOffer> Offers => offers;
    public int PlayableCount
    {
        get
        {
            int count = 0;
            foreach (var offer in offers)
                if (offer.mission.Playable) count++;
            return count;
        }
    }
    public int Capacity => 3 + chapter;
    public int NextRefill => refills.Count > 0 ? refills[0] : -1;
    public int SupplyReadyAt(bool large) => large ? largeReadyAt : smallReadyAt;

    public void ExposeData()
    {
        Scribe_Values.Look(ref chapter, "chapter");
        Scribe_Values.Look(ref nextId, "nextId", 1);
        Scribe_Values.Look(ref smallReadyAt, "smallReadyAt");
        Scribe_Values.Look(ref largeReadyAt, "largeReadyAt");
        Scribe_Collections.Look(ref offers, "offers", LookMode.Deep);
        Scribe_Collections.Look(ref refills, "refills", LookMode.Value);
        Scribe_Collections.Look(ref lastOffered, "lastOffered", LookMode.Value, LookMode.Value);
        Scribe_Collections.Look(ref retryAfter, "retryAfter", LookMode.Value, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            offers ??= new();
            offers.RemoveAll(o => o?.mission == null);
            refills ??= new();
            lastOffered ??= new();
            retryAfter ??= new();
            nextCheck = 0;
        }
    }

    public void Open(int now, int stage)
    {
        if (chapter == 0)
        {
            chapter = 1;
            var initial = DefDatabase<VolunteerMissionDef>.AllDefsListForReading.FindAll(d => d.openingOrder > 0);
            initial.Sort((a, b) => a.openingOrder.CompareTo(b.openingOrder));
            float wealth = VolunteerQuote.RichestWealth();
            bool nearby = HasWorkTile();
            foreach (var def in initial)
                if (def.kind != VolunteerMissionKind.Dispatch || nearby)
                    Add(def, now, wealth, tutorial: true);
            nextCheck = 0;
        }
        Tick(now, stage);
    }

    public void Tick(int now, int stage)
    {
        if (chapter != 0 && (stage != chapter || now >= nextCheck))
            Refresh(now, stage);
    }

    private void Refresh(int now, int stage)
    {
        int previous = chapter;
        chapter = stage;
        offers.RemoveAll(o => o.expiresAt <= now || o.mission.chapter > stage);
        refills.RemoveAll(t => t <= now);
        var defs = DefDatabase<VolunteerMissionDef>.AllDefsListForReading;
        int limit = Math.Max(0, Capacity - refills.Count);
        while (offers.Count > limit) offers.RemoveAt(offers.Count - 1);
        if (offers.Count < limit)
        {
            // 每批新卡只查一次路线和财富，既有卡及接取预留位不变。
            float wealth = VolunteerQuote.RichestWealth();
            bool nearby = HasWorkTile();
            var busy = new HashSet<VolunteerMissionDef>();
            foreach (var part in QuestPart_VolunDispatch.Active()) busy.Add(part.Mission);
            while (offers.Count < limit)
            {
                var next = Pick(defs, now, previous, nearby, busy);
                if (next == null) break;
                Add(next, now, wealth);
            }
        }

        // 名额满时直接等下一次下架或补位。没有候选时每个游戏小时复查一次。
        nextCheck = offers.Count < limit ? now + Day / 24 : int.MaxValue;
        foreach (var offer in offers) nextCheck = Math.Min(nextCheck, offer.expiresAt);
        if (NextRefill >= 0) nextCheck = Math.Min(nextCheck, NextRefill);
        foreach (int t in retryAfter.Values) if (t > now) nextCheck = Math.Min(nextCheck, t);
        if (smallReadyAt > now) nextCheck = Math.Min(nextCheck, smallReadyAt);
        if (largeReadyAt > now) nextCheck = Math.Min(nextCheck, largeReadyAt);
    }

    private static bool HasWorkTile()
    {
        foreach (var map in Find.Maps)
            if (map.IsPlayerHome && DispatchWorld.TryFind(map, out _, out _)) return true;
        return false;
    }

    private VolunteerMissionDef Pick(List<VolunteerMissionDef> defs, int now, int previous,
        bool nearby, HashSet<VolunteerMissionDef> busy)
    {
        int dispatch = 0, combat = 0;
        foreach (var o in offers)
        {
            if (o.mission.kind == VolunteerMissionKind.Dispatch) dispatch++;
            if (o.mission.kind == VolunteerMissionKind.Combat) combat++;
        }

        VolunteerMissionDef best = null;
        int priority = -1, oldest = int.MaxValue, ties = 0;
        foreach (var d in defs)
        {
            if (d.chapter > chapter || retryAfter.GetValueOrDefault(d.defName) > now
                || offers.Exists(o => o.mission == d)) continue;
            if (d.kind == VolunteerMissionKind.Dispatch && (dispatch >= 4 || !nearby || busy.Contains(d))) continue;
            if (d.kind == VolunteerMissionKind.Combat && combat >= chapter - 1) continue;
            if (d.kind == VolunteerMissionKind.Supply && !SupplyAvailable(d, now)) continue;

            // 扩池优先展示新章节首项。外勤仍只预览，物资和外派按最近展示顺序轮转。
            int rank = d.chapterDebut && d.chapter > previous ? 3 :
                d.kind == VolunteerMissionKind.Combat && combat == 0 ? 2 : d.Playable ? 1 : 0;
            int last = lastOffered.GetValueOrDefault(d.defName);
            if (rank < priority || (rank == priority && last > oldest)) continue;
            if (rank == priority && last == oldest)
            {
                if (Rand.Range(0, ++ties) != 0) continue;
            }
            else ties = 1;
            best = d;
            priority = rank;
            oldest = last;
        }
        return best;
    }

    private void Add(VolunteerMissionDef def, int now, float wealth, bool tutorial = false)
    {
        int minHours = def.kind == VolunteerMissionKind.Supply ? 24 :
            def.kind == VolunteerMissionKind.Dispatch ? 48 : 72;
        int duration = Rand.RangeInclusive(minHours * 2500, (minHours + 24) * 2500);
        lastOffered[def.defName] = nextId;
        offers.Add(new VolunteerOffer
        {
            id = nextId++, mission = def, createdAt = now, expiresAt = now + duration,
            quote = def.Playable ? VolunteerQuote.Create(def, wealth, tutorial) : null
        });
    }

    private bool SupplyAvailable(VolunteerMissionDef def, int now, VolunteerOffer except = null)
    {
        if (SupplyReadyAt(def.LargeSupply) > now) return false;
        foreach (var o in offers)
            if (o != except && o.mission.kind == VolunteerMissionKind.Supply && o.mission.LargeSupply == def.LargeSupply)
                return false;
        foreach (var part in QuestPart_VolunSupply.Active())
            if (part.Mission.LargeSupply == def.LargeSupply) return false;
        return true;
    }

    public bool TryAccept(VolunteerOffer offer, Thing hq, int now, PlanetTile? destination = null)
    {
        if (offer == null || !offers.Contains(offer) || offer.expiresAt <= now
            || !offer.mission.Playable || offer.mission.chapter > chapter
            || !QuestPart_VolunSupply.ValidHQ(hq)) return false;
        if (offer.mission.kind == VolunteerMissionKind.Supply)
        {
            if (!SupplyAvailable(offer.mission, now, offer) || !QuestPart_VolunSupply.TryStart(hq, offer))
                return false;
        }
        else if (offer.mission.kind == VolunteerMissionKind.Dispatch)
        {
            if (!destination.HasValue || !QuestPart_VolunDispatch.TryStart(hq, offer, destination.Value))
                return false;
        }
        else return false;
        offers.Remove(offer);
        refills.Add(now + RefillDelay);
        nextCheck = Math.Min(nextCheck, now + RefillDelay);
        return true;
    }

    internal void RecordDispatchResult(VolunteerMissionDef def, bool success, int now)
    {
        if (!success && def != null) retryAfter[def.defName] = now + Day;
        nextCheck = 0;
    }

    public void RecordSupplyResult(VolunteerMissionDef def, bool success, int now)
    {
        if (!success) retryAfter[def.defName] = now + Day;
        else if (def.LargeSupply) largeReadyAt = now + Deadline;
        else smallReadyAt = now + Deadline;
        nextCheck = 0;
    }
}
