using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>地表防守与地下救援可并行。完成条件分别持久化，舱本身由原版持有角色。</summary>
public sealed class QuestPart_VolunQ2 : QuestPartActivable
{
    public Site Site;
    private Q2Surface surface;
    private int survivors = -1;
    // -1 尚未结算，0 撤离未获奖，正数为实际入账额。历史任务沿用当时的结算。
    private int defenseReward = -1;
    private MapPortal entrance;
    private Map shelter;
    private IntVec3 casketCell = IntVec3.Invalid;
    private Building_CryptosleepCasket casket;
    private Pawn sister;
    private bool discovered;
    private bool readScore;
    private bool dossiersPlaced;
    private bool joined;
    private bool warned;

    public static QuestPart_VolunQ2 For(Map map)
    {
        if (map == null) return null;
        var parent = (map.Parent as PocketMapParent)?.sourceMap ?? map;
        if (parent.Parent is not Site site) return null;
        foreach (Quest q in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (q?.State != QuestState.Ongoing || q.root != VolunDefOf.Volun_Q2_Ruins) continue;
            var part = q.GetFirstPartOfType<QuestPart_VolunQ2>();
            if (part?.Site == site) return part;
        }
        return null;
    }

    public void StartSurface(Map map, IntVec3 origin)
    {
        if (surface != null) return;
        surface = new Q2Surface();
        surface.Start(map, origin);
    }

    public void RevealEntrance(MapPortal portal) => entrance = portal;

    public void ReadScore()
    {
        // 开舱动作与任务轮询可能相差一帧。已出舱时不能补记。
        if (!joined && casket != null && IsSleeperCasket(casket)) readScore = true;
    }

    internal bool IsSleeperCasket(Building_CryptosleepCasket target) =>
        !joined && target == casket && target.Map == shelter && sister != null && target.ContainedThing == sister;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Site?.Spawned == true) yield return Site;
            if (!joined && discovered && casket?.Spawned == true) yield return casket;
            else if (entrance?.Spawned == true) yield return entrance;
        }
    }

    public override string DescriptionPart
    {
        get
        {
            if (quest?.State == QuestState.EndedFailed) return "Volunteers.Q2.Lost".Translate();
            string ground = defenseReward >= 0 ? ResultText() : surface?.Status;
            string objective = joined ? "Joined" : discovered ? "Open" : shelter != null ? "Explore"
                : entrance != null ? "Enter" : survivors >= 0 ? "Search" : "Defend";
            string text = (ground.NullOrEmpty() ? "" : ground + "\n") + ("Volunteers.Q2." + objective).Translate();
            if (shelter != null && !joined) text += "\n" + "Volunteers.Q2.Shelter.DossierHint".Translate();
            return text;
        }
    }

    public void PlaceCasket(Map map, IntVec3 cell)
    {
        shelter = map;
        casketCell = cell;
        InstallSleeper();
        EnsureDossiers();
    }

    private void EnsureDossiers()
    {
        if (dossiersPlaced || shelter == null) return;
        GenStep_Q2Shelter.PlaceDossiers(shelter);
        dossiersPlaced = true;
    }

    private void InstallSleeper()
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        sister ??= story?.GetOrCreateNpc(NpcIdentity.SisterTag);
        if (sister == null || sister.Dead || sister.Destroyed || sister.Spawned || joined) return;

        if (casket?.Spawned != true)
        {
            // 原版可建造型，保持无主，使用原版「打开」工作。不生成远古舱的随机内容。
            var def = DefDatabase<ThingDef>.GetNamed("CryptosleepCasket");
            casket = (Building_CryptosleepCasket)GenSpawn.Spawn(def, casketCell, shelter, Rot4.North);
        }
        if (casket.ContainedThing == sister) return;
        if (sister.IsWorldPawn()) Find.WorldPawns.RemovePawn(sister);
        if (sister.ParentHolder == null && !casket.HasAnyContents &&
            casket.TryAcceptThing(sister, allowSpecialEffects: false) && casket.ContainedThing == sister)
        {
            warned = false;
            return;
        }

        // 未被容器接管时还给世界层，不能创建第二个剧情角色。
        story.RegisterStoryNpc(NpcIdentity.SisterTag, sister);
        if (!warned)
        {
            warned = true;
            Log.Error("[MiliraVolunteers] Q2 could not put the registered sister in her cryptosleep casket.");
        }
    }

    public override void QuestPartTick()
    {
        var map = Site?.Map;
        if (map == null || surface == null) return;
        if (defenseReward < 0)
        {
            surface.Tick(map);
            if (surface.Cleared) SettleDefense(map);
        }
        // 升级前已生成的地下地图只补放一次，之后搬走或毁坏不会刷新。
        if (!dossiersPlaced && shelter != null) EnsureDossiers();
        if (!joined && shelter != null) CheckCasket();
        if (!joined || defenseReward < 0) return;
        var system = VolunteerSystemComponent.GetOrCreate();
        if (system == null) return;
        system.MarkQ2Completed();
        quest.End(QuestEndOutcome.Success);
    }

    private static bool HasRescuers(Map map)
    {
        if (map == null) return false;
        foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
            if (!p.Dead && !p.Downed) return true;
        return false;
    }

    private void SettleDefense(Map map)
    {
        var system = VolunteerSystemComponent.GetOrCreate();
        if (system == null || defenseReward >= 0) return;
        // 撤空后仍保留遗址和子图。若余敌被友军自行消灭，不在下次重返时补发守备奖励。
        survivors = surface.Survivors;
        defenseReward = HasRescuers(map) || HasRescuers(shelter) ? Reward(survivors) : 0;
        if (defenseReward > 0) system.EarnPoints(defenseReward);
        string text = ResultText();
        if (entrance == null) text += "\n\n" + "Volunteers.Q2.Search".Translate();
        Find.LetterStack.ReceiveLetter("Volunteers.Q2.Secured".Translate(), text,
            LetterDefOf.NeutralEvent, Site, quest: quest);
    }

    internal static int Reward(int count) => 100 + 50 * count;

    private string ResultText() => defenseReward == 0
        ? "Volunteers.Q2.Abandoned".Translate(survivors.Named("COUNT"))
        : "Volunteers.Q2.Results".Translate(survivors.Named("COUNT"),
        (defenseReward - 100).Named("BONUS"), defenseReward.Named("TOTAL"));

    private void CheckCasket()
    {
        if (sister == null || sister.Destroyed || sister.Dead)
        {
            if (sister != null || VolunteersStoryComponent.GetOrCreate().IsStoryNpcMarkedDead(NpcIdentity.SisterTag))
            {
                var story = VolunteersStoryComponent.GetOrCreate();
                story.MarkStoryNpcDead(NpcIdentity.SisterTag);
                Q2Dialogue.Clear(story);
                Messages.Message("Volunteers.Q2.Lost".Translate(), MessageTypeDefOf.NegativeEvent);
                quest.End(QuestEndOutcome.Fail);
            }
            else if (Find.TickManager.TicksGame % 250 == 0) InstallSleeper();
            return;
        }
        // 正常开舱、弹出和拆毁并非都会发送 openedSignal，统一核对原来的 Pawn。
        if (sister.Spawned && sister.Map == shelter)
        {
            Q1Finale.RecruitToPlayer(sister);
            joined = true;
            var story = VolunteersStoryComponent.GetOrCreate();
            story.SetFlag(Q2Dialogue.Pending, readScore ? 2 : 1);
            Find.LetterStack.ReceiveLetter("Volunteers.Q2.Welcome".Translate(),
                "Volunteers.Q2.Joined".Translate(), LetterDefOf.PositiveEvent, sister, quest: quest);
            return;
        }
        if (casket?.Spawned != true || casket.ContainedThing != sister)
        {
            if (Find.TickManager.TicksGame % 250 == 0) InstallSleeper();
            return;
        }
        if (discovered || casket.Position.Fogged(shelter)) return;
        discovered = true;
        Messages.Message("Volunteers.Q2.Open".Translate(), casket, MessageTypeDefOf.NeutralEvent);
    }

    public override void Cleanup()
    {
        // 旧任务只保留结算数据，避免在销图后的历史记录中继续引用 NPC、建筑和地图。
        base.Cleanup();
        Site = null;
        surface = null;
        entrance = null;
        shelter = null;
        casket = null;
        sister = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref Site, "church");
        Scribe_Deep.Look(ref surface, "defense");
        Scribe_Values.Look(ref survivors, "survivors", -1);
        Scribe_Values.Look(ref defenseReward, "defenseReward", -1);
        if (Scribe.mode == LoadSaveMode.LoadingVars && defenseReward < 0 && survivors >= 0)
        {
            bool abandoned = false;
            Scribe_Values.Look(ref abandoned, "abandoned");
            defenseReward = abandoned ? 0 : Reward(survivors);
        }
        Scribe_References.Look(ref entrance, "entrance");
        Scribe_References.Look(ref shelter, "shelter");
        Scribe_Values.Look(ref casketCell, "casketCell", IntVec3.Invalid);
        Scribe_References.Look(ref casket, "cryptosleepCasket");
        Scribe_References.Look(ref sister, "sister");
        Scribe_Values.Look(ref discovered, "discovered");
        Scribe_Values.Look(ref readScore, "readScore");
        Scribe_Values.Look(ref dossiersPlaced, "dossiersPlaced");
        Scribe_Values.Look(ref joined, "joined");
        Scribe_Values.Look(ref warned, "warned");
        // 原版按文字保存任务说明。读档时更新未进场的说明，旧战场则只提示击退现有敌军。
        if (Scribe.mode == LoadSaveMode.PostLoadInit && Site != null && quest?.State == QuestState.Ongoing)
            quest.description = (surface?.LegacyBattle == true
                ? "Volunteers.Q2.LegacyDescription" : "Volunteers.Q2.Description").Translate();
    }
}

internal static class Q2Dialogue
{
    internal const string Pending = "Q2_WelcomePending";
    internal const string OpenerId = "Q2_OpenerId";

    internal static void Clear(VolunteersStoryComponent story)
    {
        story.SetFlag(Pending, 0);
        story.SetFlag(OpenerId, -1);
    }

    internal static void TryShow()
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        int mode = story?.GetFlag(Pending) ?? 0;
        if (mode == 0 || Dialog_VolunteerDialogue.Busy) return;
        if (!story.TryGetRegisteredNpc(NpcIdentity.SisterTag, out var sister) || sister.Dead)
        {
            Clear(story);
            return;
        }
        if (sister.Downed || !sister.health.capacities.CanBeAwake || sister.InMentalState) return;

        // 开舱后任务可能已结算，操作者也可能已离图。只在开窗时按 ID 查找一次。
        // 拆舱、旧档或操作者失效时留空，由窗口使用玩家称呼，不让其他殖民者代替。
        int id = story.GetFlag(OpenerId, -1);
        Pawn opener = id < 0 ? null : PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists
            .Find(p => p.thingIDNumber == id && !p.Destroyed);
        Find.WindowStack.Add(new Dialog_VolunteerDialogue("Volunteers.Dialogue.Awakening".Translate(),
            VolunteerConversations.Awakening(mode == 2),
            voice => voice == DialogueVoice.Player ? opener : sister,
            window =>
            {
                Clear(story);
                window.Close();
            }));
    }
}
