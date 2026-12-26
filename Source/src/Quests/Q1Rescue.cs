using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 启动器（PLAN §2.1）：由 VolunteerSystemComponent 落地定时器触发（满 1 天）。
/// 生成自动接受任务（QuestScriptDef.autoAccept），名字/描述用 Keyed 覆盖以支持双语。
/// </summary>
public static class Q1Rescue
{
    public static void Start()
    {
        VolunteersStoryComponent story = VolunteersStoryComponent.GetOrCreate();
        var system = VolunteerSystemComponent.GetOrCreate();
        if (story == null || system == null || VolunteersStoryComponent.HostileMilira == null) return;
        if (story.GetFlag(StoryFlags.Q1Stage) > 0)
        {
            system.q1LetterSent = true;
            return; // 已启动（存读档防重）
        }

        // 根节点选址失败也可能返回空任务。确认营地和求救信已生成，再入列并消耗触发机会。
        Quest quest = QuestGen.Generate(VolunDefOf.Volun_Q1_Rescue, new Slate());
        if (quest?.GetFirstPartOfType<QuestPart_VolunQ1>()?.site == null) return;
        quest.name = "Volunteers.Q1.QuestName".Translate();
        quest.description = "Volunteers.Q1.QuestDesc".Translate();
        Find.QuestManager.Add(quest);
        system.q1LetterSent = true;
    }

    internal static QuestPart_VolunQ1 ActivePart()
    {
        foreach (Quest quest in Find.QuestManager.ActiveQuestsListForReading)
            if (quest.State == QuestState.Ongoing && quest.root == VolunDefOf.Volun_Q1_Rescue)
                return quest.GetFirstPartOfType<QuestPart_VolunQ1>();
        return null;
    }

    internal static bool CanSpeak(Pawn pawn) => pawn is { Dead: false, Destroyed: false }
        && pawn.health.capacities.CanBeAwake && !pawn.InMentalState;

    internal static bool IsContactTarget(Pawn target)
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        return target?.Spawned == true && story != null && story.GetFlag(StoryFlags.Q1Stage) == 2
            && story.GetFlag(StoryFlags.Q1Contacted) == 0
            && story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var otto)
            && otto == target && ActivePart()?.site == target.Map.Parent;
    }

    internal static Pawn Speaker(VolunteersStoryComponent story)
    {
        int id = story.GetFlag(StoryFlags.Q1SpeakerId);
        return id == 0 ? null : PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists
            .Find(p => p.thingIDNumber == id && !p.Destroyed);
    }

    // 旧版进入营地就已入队。只在缺少新标记的进行中存档里推断一次。
    internal static void RestoreContact()
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || story.GetFlag(StoryFlags.Q1Stage) != 2 || story.GetFlag(StoryFlags.Q1Contacted, -1) >= 0) return;
        bool recruited = (story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var otto) && otto.Faction == Faction.OfPlayer)
            || (story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out var vera) && vera.Faction == Faction.OfPlayer);
        story.SetFlag(StoryFlags.Q1Contacted, recruited ? 1 : 0);
    }

    internal static void Tick()
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || story.GetFlag(StoryFlags.Q1Closed) != 0) return;
        int stage = story.GetFlag(StoryFlags.Q1Stage);
        if (stage == 3)
        {
            Q1Finale.TryShow(story);
            return;
        }
        if (stage != 2) return;
        var part = ActivePart();
        if (part == null) return;
        part.CheckAssault(story);
        if (story.GetFlag(StoryFlags.Q1Stage) != 2) return;
        if (story.GetFlag(StoryFlags.Q1Contacted) == 0)
        {
            if (story.GetFlag(StoryFlags.Q1SpeakerId) != 0 || story.GetFlag(StoryFlags.Q1Cleared) != 0)
                part.CheckContact(story);
            return;
        }

        // 被背负者随搬运者加入远行队，未必单独发出 LeftMap。待离图流程结束后检查实际归属。
        if (story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out var gunner) && Evacuated(gunner)
            && story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var researcher) && Evacuated(researcher))
            part.FinishRescue(story, RescueOutcome.Evacuated);
    }

    private static bool Evacuated(Pawn pawn)
    {
        if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.IsFreeColonist)
        {
            return false;
        }
        // 分批撤离时，先走的人可能已抵达家园。仅离开地面（被背起、装舱）不能算撤出。
        if (pawn.MapHeld is Map map)
        {
            // 重力船登陆的临时地点也可能被视为家园，不能把仍在遇袭营地的人算作已撤离。
            return map.Parent is not Site && map.IsPlayerHome;
        }
        return pawn.GetCaravan()?.Faction?.IsPlayer == true
            || ThingOwnerUtility.GetAnyParent<TravellingTransporters>(pawn)?.Faction?.IsPlayer == true;
    }
}

/// <summary>剧情进度 flag 键（storyFlags；PLAN §3.1：对话不落存档，进度一律走 flag）。</summary>
public static class StoryFlags
{
    /// <summary>Q1 阶段：0=未触发 1=信已发+营地已建 2=救援中 3=击退或撤离后收尾。</summary>
    public const string Q1Stage = "Q1_Stage";

    public const string Q1Contacted = "Q1_Contacted";
    public const string Q1Cleared = "Q1_Cleared";
    public const string Q1SpeakerId = "Q1_SpeakerId";
    public const string Q1Outcome = "Q1_Outcome";

    /// <summary>答谢和任命已结束，或双亡中断。</summary>
    public const string Q1Closed = "Q1_Closed";

    /// <summary>选定的义勇军将军 pawn（thingIDNumber）。</summary>
    public const string LeaderPawnId = "LeaderPawnId";
}
