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
    private bool rescueAccepted;
    private string lastFieldMission;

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
        Scribe_Values.Look(ref rescueAccepted, "rescueAccepted");
        Scribe_Values.Look(ref lastFieldMission, "lastFieldMission");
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
            if (lastFieldMission == null && (rescueAccepted || lastOffered.ContainsKey("Volun_Mission_Rescue")))
                lastFieldMission = "Volun_Mission_Rescue";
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
        // 开窗立即复查待接防御，避免旧档或财富下降后无效委托占位。
        if (offers.Exists(o => o.mission.IsHome)) nextCheck = 0;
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
        // 旧档预览仅补一次编制，保留原编号和过期时间。
        foreach (var offer in offers)
        {
            if (offer.mission.IsRescue && offer.rescue == null)
                offer.rescue = RescuePlan.Create(VolunteerQuote.RichestWealth(), !rescueAccepted);
            if (offer.mission.IsManifest && offer.manifest == null)
                offer.manifest = ManifestPlan.Create(VolunteerQuote.RichestWealth());
            if (offer.mission.IsTransmission)
            {
                offer.transmission ??= TransmissionPlan.Create(VolunteerQuote.RichestWealth(), chapter >= 3);
                // 扩池只影响待接名单，且只从本单原财富追加第四段。
                if (chapter >= 3) offer.transmission.UnlockFourth();
                else if (offer.transmission.Waves?.Count == 4) offer.transmission.Waves.RemoveAt(3);
            }
            if (offer.mission.IsBlackout && offer.blackout == null)
                offer.blackout = BlackoutPlan.Create(VolunteerQuote.RichestWealth());
        }
        var defs = DefDatabase<VolunteerMissionDef>.AllDefsListForReading;
        int limit = Math.Max(0, Capacity - refills.Count);
        while (offers.Count > limit) offers.RemoveAt(offers.Count - 1);
        bool insufficientPoints = false;
        bool homeAvailable = chapter >= 2 && (offers.Count < limit || offers.Exists(o => o.mission.IsHome))
            && HomeDefense.CanOffer(out insufficientPoints);
        // 按自然下架处理，空位本轮补入；不动接取预留位，也不触发失败冷却。
        if (insufficientPoints) offers.RemoveAll(o => o.mission.IsHome);
        if (offers.Count < limit)
        {
            // 每批新卡只查一次路线和财富，既有卡及接取预留位不变。
            float wealth = VolunteerQuote.RichestWealth();
            bool nearby = HasWorkTile();
            var busy = new HashSet<VolunteerMissionDef>();
            foreach (var part in QuestPart_VolunDispatch.Active()) busy.Add(part.Mission);
            bool fieldAvailable = chapter >= 2 && FieldExpedition.CanOffer;
            if (chapter >= 2)
            {
                if (QuestPart_VolunFieldRescue.Active is { } rescue) busy.Add(rescue.Mission);
                if (QuestPart_VolunManifest.Active is { } convoy) busy.Add(convoy.Mission);
                if (QuestPart_VolunTransmission.Active is { } radio) busy.Add(radio.Mission);
                if (QuestPart_VolunHome.Active is { } raid) busy.Add(raid.Mission);
                if (QuestPart_VolunBlackout.Active is { } towers) busy.Add(towers.Mission);
            }
            while (offers.Count < limit)
            {
                var next = Pick(defs, now, previous, nearby, busy, fieldAvailable, homeAvailable);
                if (next == null) break;
                Add(next, now, wealth);
            }
        }

        // 本土防御按实时威胁计价，有待接防御或空位时每游戏小时复查一次。
        nextCheck = offers.Count < limit || offers.Exists(o => o.mission.IsHome) ? now + Day / 24 : int.MaxValue;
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
        bool nearby, HashSet<VolunteerMissionDef> busy, bool fieldAvailable, bool homeAvailable)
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
            if (!d.Playable || d.chapter > chapter || retryAfter.GetValueOrDefault(d.defName) > now
                || busy.Contains(d) || offers.Exists(o => o.mission == d)) continue;
            if (d.kind == VolunteerMissionKind.Dispatch && (dispatch >= 4 || !nearby)) continue;
            if (d.kind == VolunteerMissionKind.Supply && !SupplyAvailable(d, now)) continue;

            int rank = 1;
            if (d.kind == VolunteerMissionKind.Combat)
            {
                if (combat >= chapter - 1 || (d.IsHome ? !homeAvailable : !fieldAvailable)) continue;
                // 首次营救、Q3 扩池破袭优先。之后轮换，已在执行的任务不参与抽选。
                if (d.IsRescue && lastFieldMission == null) rank = 5;
                else if (d.chapterDebut && d.chapter > previous) rank = 4;
                else if (d.defName == lastFieldMission) continue;
                else if (combat == 0)
                    rank = !lastOffered.ContainsKey(d.defName) && (d.IsRescue || d.IsManifest || d.IsTransmission) ? 3 : 2;
            }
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
        // 轮换按入池时刻记录，过期下架也不会立即重抽同类外勤。
        if (def.kind == VolunteerMissionKind.Combat && def.Playable) lastFieldMission = def.defName;
        lastOffered[def.defName] = nextId;
        offers.Add(new VolunteerOffer
        {
            id = nextId++, mission = def, createdAt = now, expiresAt = now + duration,
            quote = def.kind != VolunteerMissionKind.Combat ? VolunteerQuote.Create(def, wealth, tutorial) : null,
            rescue = def.IsRescue ? RescuePlan.Create(wealth, !rescueAccepted) : null,
            manifest = def.IsManifest ? ManifestPlan.Create(wealth) : null,
            transmission = def.IsTransmission ? TransmissionPlan.Create(wealth, chapter >= 3) : null,
            blackout = def.IsBlackout ? BlackoutPlan.Create(wealth) : null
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
        else if (offer.mission.IsRescue)
        {
            if (!destination.HasValue || !FieldRescue.TryStart(hq, offer, destination.Value)) return false;
            rescueAccepted = true;
        }
        else if (offer.mission.IsManifest)
        {
            if (!destination.HasValue || !FieldManifest.TryStart(hq, offer, destination.Value)) return false;
        }
        else if (offer.mission.IsTransmission)
        {
            if (!destination.HasValue || !FieldTransmission.TryStart(hq, offer, destination.Value)) return false;
        }
        else if (offer.mission.IsBlackout)
        {
            if (!destination.HasValue || !FieldBlackout.TryStart(hq, offer, destination.Value)) return false;
        }
        else if (offer.mission.IsHome)
        {
            if (destination.HasValue || !HomeDefense.TryStart(hq, offer)) return false;
        }
        else return false;
        offers.Remove(offer);
        refills.Add(now + RefillDelay);
        nextCheck = Math.Min(nextCheck, now + RefillDelay);
        return true;
    }

    internal void RecordMissionResult(VolunteerMissionDef def, bool success, int now)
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
