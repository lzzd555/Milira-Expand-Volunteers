using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

public sealed class QuestNode_Root_VolunHome : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<VolunteerOffer>("volunOffer")?.mission?.IsHome == true && slate.Get<Map>("map") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_VolunHome>();
        part.Initialize(slate.Get<Map>("map"), slate.Get<VolunteerOffer>("volunOffer"),
            QuestGen.GenerateNewTargetQuestTag("volunteerRaid"));
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.delayTicks = VolunteerMissionPool.Deadline;
        part.isBad = true;
        part.expiryInfoPart = "Volun.Home.Time".Translate();
        part.expiryInfoPartTip = "Volun.Home.Due".Translate();
    }
}

internal static class HomeDefense
{
    private static IncidentDef Raid => DefDatabase<IncidentDef>.GetNamedSilentFail("Milira_Raid");

    internal static bool CanOffer
    {
        get
        {
            if (Availability(out var raid, out _) != null) return false;
            foreach (var map in Find.Maps)
                if (map.IsPlayerHome && !raid.Worker.FiredTooRecently(map)) return true;
            return false;
        }
    }

    private static string Availability(out IncidentDef raid, out Faction faction)
    {
        raid = Raid;
        faction = VolunteersStoryComponent.HostileMilira;
        if (Find.Storyteller?.difficulty is not { allowViolentQuests: true, allowBigThreats: true })
            return "Volun.Home.Difficulty";
        if (faction == null || faction.deactivated) return "Volun.Home.Diplomacy";
        if (raid?.Worker is not IncidentWorker_RaidEnemy) return "Volun.Home.Unavailable";
        if (GenDate.DaysPassedSinceSettle < raid.earliestDay || GenDate.DaysPassedSinceSettle < faction.def.earliestRaidDays)
            return "Volun.Home.Early";
        return null;
    }

    internal static int Reward(float points) => float.IsFinite(points) && points > 0f ? (int)Math.Floor(points / 20d) : 0;

    private static string Prepare(Thing hq, out IncidentDef raid, out IncidentParms parms)
    {
        parms = null;
        string error = Availability(out raid, out var faction);
        if (error != null) return error;
        if (!QuestPart_VolunSupply.ValidHQ(hq) || !hq.Map.Tile.Valid || hq.Map.IsPocketMap)
            return "Volun.Home.InvalidMap";
        var map = hq.Map;
        if (raid.requireColonistsPresent && map.mapPawns.FreeColonistsSpawnedCount == 0)
            return "Volun.Home.InvalidMap";
        if (raid.Worker.FiredTooRecently(map)) return "Volun.Home.Cooldown";

        float threat = StorytellerUtility.DefaultThreatPointsNow(map);
        if (!float.IsFinite(threat) || threat <= 0f) return "Volun.Home.Unavailable";
        var group = PawnGroupKindDefOf.Combat;
        parms = new IncidentParms
        {
            target = map, faction = faction, pawnGroupKind = group,
            points = Math.Max(threat, faction.def.MinPointsToGeneratePawnGroup(group)),
            canTimeoutOrFlee = map.CanEverExit
        };
        var worker = (IncidentWorker_RaidEnemy)raid.Worker;
        if (!worker.CanFireNow(parms) || !worker.FactionCanBeGroupSource(faction, parms))
            return "Volun.Home.Unavailable";
        return null;
    }

    internal static bool TryEstimate(Thing hq, out float points, out string reason)
    {
        points = 0f;
        reason = null;
        // 预览只按常规边缘步入估算。地图、难度、米莉拉倍率沿用原版已打补丁的计算。
        Rand.PushState();
        try
        {
            string error = Prepare(hq, out _, out var parms);
            if (error != null)
            {
                reason = error.Translate();
                return false;
            }
            points = IncidentWorker_Raid.AdjustedRaidPoints(parms.points, PawnsArrivalModeDefOf.EdgeWalkIn,
                RaidStrategyDefOf.ImmediateAttack, parms.faction, PawnGroupKindDefOf.Combat, parms.target);
            if (float.IsFinite(points) && points > 0f) return true;
            points = 0f;
            reason = "Volun.Home.Unavailable".Translate();
            return false;
        }
        finally
        {
            Rand.PopState();
        }
    }

    internal static bool TryStart(Thing hq, VolunteerOffer offer)
    {
        if (offer?.mission?.IsHome != true || VolunteerSystemComponent.GetOrCreate()?.Q2Completed != true
            || QuestPart_VolunHome.Active != null || Prepare(hq, out var raid, out var parms) != null) return false;

        Quest q = null;
        QuestPart_VolunHome part = null;
        Map map = hq.Map;
        try
        {
            var slate = new Slate();
            slate.Set("map", map);
            slate.Set("volunOffer", offer);
            slate.Set<string>("resolvedQuestName", offer.mission.LabelCap);
            slate.Set<string>("resolvedQuestDescription", "Volun.Home.Description".Translate(
                map.Parent.LabelCap.Named("BASE")));
            q = QuestGen.Generate(VolunDefOf.Volun_HomeDefense, slate);
            part = q?.GetFirstPartOfType<QuestPart_VolunHome>();
            if (part?.Mission != offer.mission || !q.initiallyAccepted) return false;
            Find.QuestManager.Add(q);
            if (part.State != QuestPartState.Enabled) return false;

            // 在玩家确认时只发起一次正常事件。没有强制发起、改派系、替换地图或读档重放。
            parms.quest = q;
            parms.questTag = part.Tag;
            Find.Storyteller.TryFire(new FiringIncident(raid, null, parms) { sourceQuestPart = part });
        }
        catch (Exception e)
        {
            // 常规信件、战利品或其他补丁出错时，已生成的敌军仍归原任务，不能再接一次。
            Log.Error($"[MiliraVolunteers] Home defense {offer.id} could not run normally: {e}");
        }
        finally
        {
            if (q != null && Find.QuestManager.Contains(q))
            {
                if (part != null && parms.quest == q) part.BindGroups(map, parms);
                if (part?.Started != true) Find.QuestManager.Remove(q);
            }
        }
        return part?.Started == true;
    }
}

// 1.7 在生成名单后才创建各个 Lord。只记录由当前委托发起的真实袭击，绝不修改原版参数或名单。
[HarmonyPatch(typeof(IncidentWorker_Raid), nameof(IncidentWorker_Raid.TryGenerateRaidInfo))]
internal static class Patch_VolunHomeRaid
{
    // 原版在投放后设置 pawnCount，再分配战利品。后一步异常也要保留已发起的任务。
    // void Finalizer 不吞异常。外层 TryStart 将记录异常并按实际出兵结果决定是否消耗卡片。
    private static void Finalizer(IncidentParms parms, List<Pawn> pawns, bool debugTest,
        bool __result, Exception __exception)
    {
        if (debugTest || parms?.quest == null || parms.quest.root != VolunDefOf.Volun_HomeDefense)
            return;
        if (__result || (__exception != null && parms.pawnCount > 0))
            parms.quest.GetFirstPartOfType<QuestPart_VolunHome>()?.Capture(parms, pawns);
    }
}
