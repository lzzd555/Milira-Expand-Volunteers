using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>按唯一 questTag 与本次实际生成名单追踪袭击。整张地图上的其他威胁不参与结算。</summary>
public sealed class QuestPart_VolunHome : QuestPart_Delay
{
    internal VolunteerMissionDef Mission;
    internal string Tag;
    private int mapId, offerId;
    private float raidPoints;
    private int reward;
    private bool started, settled, reminded, landed;
    private List<Pawn> raiders = new();
    private HashSet<int> exited = new();

    internal bool Started => started;

    internal static QuestPart_VolunHome Active
    {
        get
        {
            foreach (var q in Find.QuestManager.ActiveQuestsListForReading)
            {
                if (q?.State != QuestState.Ongoing || q.root != VolunDefOf.Volun_HomeDefense) continue;
                var part = q.GetFirstPartOfType<QuestPart_VolunHome>();
                if (part != null && !part.settled) return part;
            }
            return null;
        }
    }

    internal void Initialize(Map map, VolunteerOffer offer, string tag)
    {
        mapId = map.uniqueID;
        Mission = offer.mission;
        offerId = offer.id;
        Tag = tag;
    }

    private Map Home
    {
        get
        {
            foreach (var map in Find.Maps)
                if (map.uniqueID == mapId && map.IsPlayerHome) return map;
            return null;
        }
    }

    private bool Matches(IncidentParms parms) => !settled && !Tag.NullOrEmpty() && parms.quest == quest
        && parms.questTag == Tag && parms.target is Map map && map.uniqueID == mapId;

    internal void Capture(IncidentParms parms, List<Pawn> pawns)
    {
        if (!Matches(parms) || pawns.NullOrEmpty()) return;
        foreach (Pawn p in pawns) Register(p, parms);
    }

    internal void BindGroups(Map map, IncidentParms parms)
    {
        if (!Matches(parms)) return;
        foreach (var lord in map.lordManager.lords)
        {
            if (lord.questTags == null || !lord.questTags.Contains(Tag)) continue;
            foreach (var p in lord.ownedPawns) Register(p, parms);
        }
    }

    private void Register(Pawn pawn, IncidentParms parms)
    {
        if (pawn == null || raiders.Contains(pawn)) return;
        if (!started)
        {
            raidPoints = parms.points;
            reward = HomeDefense.Reward(raidPoints);
            started = true;
        }
        raiders.Add(pawn);
        QuestUtility.AddQuestTag(pawn, Tag);
        if (pawn.Spawned && pawn.Map.uniqueID == mapId) landed = true;
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get { if (!settled && Home?.Parent is MapParent home) yield return home; }
    }

    public override string DescriptionPart => !started || settled ? null :
        "Volun.Home.Actual".Translate(raidPoints.ToString("0.##").Named("POINTS"), reward.Named("REWARD"));

    protected override void ProcessQuestSignal(Signal signal)
    {
        base.ProcessQuestSignal(signal);
        // 每个 Lord 都可能先后发出 AllEnemiesDefeated。只以锁定成员的状态作最终判定。
        if (!started || settled || !signal.args.TryGetArg("SUBJECT", out Pawn pawn) || !raiders.Contains(pawn)) return;
        if (signal.tag == Tag + ".Spawned" && pawn.Map?.uniqueID == mapId)
        {
            landed = true;
            exited.Remove(pawn.thingIDNumber);
        }
        if (signal.tag == Tag + ".LeftMap" && !pawn.teleporting && pawn.IsWorldPawn())
            exited.Add(pawn.thingIDNumber);
    }

    private bool Repelled(Map map)
    {
        bool active = false;
        foreach (Pawn p in raiders)
        {
            if (p == null || p.Destroyed || p.Dead) continue;
            if (p.Spawned && p.Map == map) landed = true;
            if (p.Downed || p.IsPrisoner || p.Faction == Faction.OfPlayer || exited.Contains(p.thingIDNumber))
                continue;
            // 未落地、正在跳跃或暂时离图都不算击退。眩晕和定身也不解除威胁。
            if (landed) return false;
            active = true;
        }
        return landed && !active;
    }

    public override void QuestPartTick()
    {
        if (!started || settled) return;
        var map = Home;
        if (map == null) { Finish(false); return; }
        if (Repelled(map)) { Finish(true); return; }
        if (!reminded && TicksLeft > 0 && TicksLeft <= VolunteerMissionPool.Day)
        {
            reminded = true;
            Messages.Message("Volun.Home.Reminder".Translate(map.Parent.LabelCap.Named("BASE")),
                map.Parent, MessageTypeDefOf.CautionInput, true);
        }
        base.QuestPartTick();
    }

    protected override void DelayFinished() => Finish(false);

    private void Finish(bool success)
    {
        if (settled || !started || quest.State != QuestState.Ongoing) return;
        settled = true;
        var system = VolunteerSystemComponent.GetOrCreate();
        system.MissionPool.RecordMissionResult(Mission, success, GenTicks.TicksGame);
        if (success && reward > 0) system.EarnPoints(reward);
        var home = Home?.Parent;
        quest.End(success ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        var title = (success ? "LetterQuestCompletedLabel" : "LetterQuestFailedLabel").Translate();
        string text = success ? "Volun.Home.Won".Translate(raidPoints.ToString("0.##").Named("POINTS"),
            reward.Named("REWARD")) : "Volun.Home.Lost".Translate();
        Find.LetterStack.ReceiveLetter(title + " · " + quest.name.CapitalizeFirst(), text,
            success ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, home, quest: quest);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        // 不移除或驱散在场袭击者。未到场的运输舱仍由原版接管。
        raiders.Clear();
        exited.Clear();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref Mission, "mission");
        Scribe_Values.Look(ref Tag, "raidTag");
        Scribe_Values.Look(ref mapId, "mapId");
        Scribe_Values.Look(ref offerId, "offerId");
        Scribe_Values.Look(ref raidPoints, "raidPoints");
        Scribe_Values.Look(ref reward, "reward");
        Scribe_Values.Look(ref started, "started");
        Scribe_Values.Look(ref settled, "settled");
        Scribe_Values.Look(ref landed, "landed");
        Scribe_Values.Look(ref reminded, "reminded");
        Scribe_Collections.Look(ref raiders, "raiders", LookMode.Reference);
        Scribe_Collections.Look(ref exited, "exited", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            raiders ??= new();
            exited ??= new();
        }
    }
}
