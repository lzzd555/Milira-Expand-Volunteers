using System;
using System.Collections.Generic;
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
            foreach (var def in initial)
                Add(def, now);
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
        while (offers.Count < limit)
        {
            var next = Pick(defs, now, previous, playableOnly: false);
            if (next == null) break;
            Add(next, now);
        }

        while (offers.Count == limit && limit > 0)
        {
            // 未开放的外派只作预览。交付冷却结束时，不能让预览把可接任务一直挤在池外。
            int preview = offers.FindIndex(o => !o.mission.Playable && o.mission.kind == VolunteerMissionKind.Dispatch);
            if (preview < 0) break;
            var candidate = Pick(defs, now, previous, playableOnly: true);
            if (candidate == null) break;
            offers.RemoveAt(preview);
            Add(candidate, now);
        }

        // 名额满时直接等下一次下架或补位。没有候选时每个游戏小时复查一次。
        nextCheck = offers.Count < limit ? now + Day / 24 : int.MaxValue;
        foreach (var offer in offers) nextCheck = Math.Min(nextCheck, offer.expiresAt);
        if (NextRefill >= 0) nextCheck = Math.Min(nextCheck, NextRefill);
        foreach (int t in retryAfter.Values) if (t > now) nextCheck = Math.Min(nextCheck, t);
        if (smallReadyAt > now) nextCheck = Math.Min(nextCheck, smallReadyAt);
        if (largeReadyAt > now) nextCheck = Math.Min(nextCheck, largeReadyAt);
    }

    private VolunteerMissionDef Pick(List<VolunteerMissionDef> defs, int now, int previous, bool playableOnly)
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
            if (playableOnly && !d.Playable) continue;
            if (d.chapter > chapter || retryAfter.GetValueOrDefault(d.defName) > now
                || offers.Exists(o => o.mission == d)) continue;
            if (d.kind == VolunteerMissionKind.Dispatch && dispatch >= 4) continue;
            if (d.kind == VolunteerMissionKind.Combat && combat >= chapter - 1) continue;
            if (d.kind == VolunteerMissionKind.Supply && !SupplyAvailable(d, now)) continue;

            // 扩池优先展示新章节首项。优先补足可接的交付，再按最近展示顺序轮转。
            int rank = d.chapterDebut && d.chapter > previous ? 3 :
                d.Playable ? 2 : d.kind == VolunteerMissionKind.Combat && combat == 0 ? 1 : 0;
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

    private void Add(VolunteerMissionDef def, int now)
    {
        int minHours = def.kind == VolunteerMissionKind.Supply ? 24 :
            def.kind == VolunteerMissionKind.Dispatch ? 48 : 72;
        int duration = Rand.RangeInclusive(minHours * 2500, (minHours + 24) * 2500);
        lastOffered[def.defName] = nextId;
        offers.Add(new VolunteerOffer { id = nextId++, mission = def, createdAt = now, expiresAt = now + duration });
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

    public bool TryAccept(VolunteerOffer offer, Thing hq, int now)
    {
        if (offer == null || !offers.Contains(offer) || offer.expiresAt <= now
            || !offer.mission.Playable || offer.mission.chapter > chapter
            || !SupplyAvailable(offer.mission, now, offer)) return false;
        if (!QuestPart_VolunSupply.TryStart(hq, offer)) return false;
        offers.Remove(offer);
        refills.Add(now + RefillDelay);
        nextCheck = Math.Min(nextCheck, now + RefillDelay);
        return true;
    }

    public void RecordSupplyResult(VolunteerMissionDef def, bool success, int now)
    {
        if (!success) retryAfter[def.defName] = now + Day;
        else if (def.LargeSupply) largeReadyAt = now + Deadline;
        else smallReadyAt = now + Deadline;
        nextCheck = 0;
    }
}
