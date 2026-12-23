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
        if (story == null)
        {
            return;
        }
        if (story.GetFlag(StoryFlags.Q1Stage) > 0)
        {
            return; // 已启动（存读档防重）
        }

        Slate slate = new Slate();
        // GenerateQuestAndMakeAvailable = QuestGen.Generate + QuestManager.Add（autoAccept 分支内 SetInitiallyAccepted）
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(VolunDefOf.Volun_Q1_Rescue, slate);
        if (quest == null)
        {
            Log.Error("[MiliraVolunteers] Q1 quest generation returned null");
            return;
        }
        // autoAccept=true 的 quest 在 Generate 内已 Accept 并入列；
        // 名字/描述此时已 resolve，直接覆盖为翻译键结果
        quest.name = "Volunteers.Q1.QuestName".Translate();
        quest.description = "Volunteers.Q1.QuestDesc".Translate();
    }

    // 被背负者随搬运者加入远行队，未必单独发出 LeftMap。待离图流程结束后检查实际归属。
    public static void CheckEvacuation()
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || story.GetFlag(StoryFlags.Q1Stage) != 2
            || story.GetFlag(StoryFlags.Q1Closed) != 0
            || !story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out Pawn gunner)
            || !Evacuated(gunner)
            || !story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out Pawn researcher)
            || !Evacuated(researcher))
        {
            return;
        }

        foreach (Quest active in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (active?.State != QuestState.Ongoing) continue;
            foreach (QuestPart part in active.PartsListForReading)
            {
                if (part is QuestPart_VolunQ1 rescue)
                {
                    rescue.FinishRescue(evacuated: true);
                    return;
                }
            }
        }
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

    /// <summary>Q1 全链收尾完成（答谢+选领袖+研究图交付+二人入队）。</summary>
    public const string Q1Closed = "Q1_Closed";

    /// <summary>选定的义勇军将军 pawn（thingIDNumber）。</summary>
    public const string LeaderPawnId = "LeaderPawnId";
}
