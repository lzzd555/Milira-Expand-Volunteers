using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>只登记真实的离场。每次先结清四个目标，再检查最后一批己方人员。</summary>
public sealed class RescueEvacuation : IExposable
{
    private List<Pawn> participants = new();
    private HashSet<int> returned = new();
    private HashSet<int> rescued = new();
    private bool entered;

    internal bool Entered => entered;
    internal bool Withdrawn { get; private set; }
    internal bool Wiped { get; private set; }

    public void ExposeData()
    {
        Scribe_Values.Look(ref entered, "entered");
        Scribe_Collections.Look(ref participants, "participants", LookMode.Reference);
        Scribe_Collections.Look(ref returned, "returned", LookMode.Value);
        Scribe_Collections.Look(ref rescued, "rescued", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            participants ??= new();
            participants.RemoveAll(p => p == null);
            returned ??= new();
            rescued ??= new();
        }
    }

    private static bool Alive(Pawn p) => p != null && !p.Dead && !p.Destroyed;

    private void Register(Pawn p, List<Pawn> targets)
    {
        if (!Alive(p) || p.Faction != Faction.OfPlayer || targets.Contains(p)) return;
        if (p.IsColonist && !p.IsQuestLodger()) entered = true;
        else if (!p.IsColonyMechPlayerControlled) return;
        if (!participants.Contains(p)) participants.Add(p);
        returned.Remove(p.thingIDNumber);
    }

    private static Map HeldMap(Pawn p) => p.SpawnedParentOrMe?.Map ?? p.MapHeld;

    // 装舱、跳跃和背起时仍在本地图。只有世界层已接管的队伍/运输，或另一个家园能证明撤出。
    private static bool Evacuated(Pawn p, Map source)
    {
        if (HeldMap(p) is Map held) return held != source && held.IsPlayerHome && held.Parent is not Site;
        return p.GetCaravan() is { Spawned: true, IsPlayerControlled: true }
            || ThingOwnerUtility.GetAnyParent<TravellingTransporters>(p) is { Spawned: true, IsPlayerControlled: true };
    }

    internal void Observe(Map map, List<Pawn> targets)
    {
        foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            Register(pawn, targets);
        if (!entered) return;

        foreach (Pawn p in targets)
        {
            if (!Alive(p)) continue;
            if (HeldMap(p) == map)
            {
                rescued.Remove(p.thingIDNumber);
                continue;
            }
            if (!rescued.Contains(p.thingIDNumber) && !p.IsPrisoner && Evacuated(p, map))
                rescued.Add(p.thingIDNumber);
            // 原版交接完成后，友军离开玩家队伍回到义勇军，不占用远行队口粮或人口。
            if (rescued.Contains(p.thingIDNumber) && p.IsWorldPawn() &&
                p.GetCaravan() is { IsPlayerControlled: true } party && party.ContainsPawn(p))
            {
                party.RemovePawn(p);
                if (p.HostFaction == Faction.OfPlayer) p.guest.SetGuestStatus(null);
            }
        }

        bool livingColonist = false;
        bool allOut = true;
        foreach (Pawn p in participants)
        {
            if (!Alive(p)) continue;
            if (p.RaceProps.Humanlike) livingColonist = true;
            if (HeldMap(p) == map) returned.Remove(p.thingIDNumber);
            else if (Evacuated(p, map)) returned.Add(p.thingIDNumber);
            if (!returned.Contains(p.thingIDNumber)) allOut = false;
        }
        // 最后一批走时再查容器，防止漏过与其同时进场、尚未落地的后援。
        if (!livingColonist || allOut)
        {
            foreach (Pawn p in map.mapPawns.AllPawnsUnspawned)
            {
                if (HeldMap(p) != map || !Alive(p) || !p.IsColonist || p.IsQuestLodger() || targets.Contains(p)) continue;
                Register(p, targets);
                livingColonist = true;
                allOut = false;
            }
        }
        Wiped = !livingColonist;
        Withdrawn = livingColonist && allOut;
    }

    internal int SafeCount(List<Pawn> targets)
    {
        int count = 0;
        foreach (var p in targets)
            if (p != null && rescued.Contains(p.thingIDNumber)) count++;
        return count;
    }

    internal bool AllSurvivorsSafe(List<Pawn> targets) =>
        !targets.Exists(p => Alive(p) && !rescued.Contains(p.thingIDNumber));

    internal int Survivors(Map map, List<Pawn> targets)
    {
        int count = 0;
        foreach (Pawn p in targets)
            if (p != null && (rescued.Contains(p.thingIDNumber) || (Alive(p) && HeldMap(p) == map))) count++;
        return count;
    }

    // 自行跑出边缘的义勇军没有玩家远行队。使用原版 ExitMap 的前后状态确认，不能用 DeSpawn 替代。
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    private static class ExitAtEdge
    {
        private static void Prefix(Pawn __instance, out RescueEvacuation __state)
        {
            __state = null;
            Map map = __instance.Map;
            if (__instance.teleporting || QuestPart_VolunFieldRescue.For(map) is not { } part) return;
            var evac = part.Evacuation;
            if (!part.Targets.Contains(__instance))
            {
                evac.Register(__instance, part.Targets);
                return;
            }
            if (!__instance.IsPrisoner && (__instance.Position.OnEdge(map) || map.exitMapGrid.IsExitCell(__instance.Position)))
                __state = evac;
        }

        private static void Postfix(Pawn __instance, RescueEvacuation __state)
        {
            if (__state != null && Alive(__instance) && !__instance.Spawned && __instance.IsWorldPawn())
                __state.rescued.Add(__instance.thingIDNumber);
        }
    }

    // 原版先从背负者手上取下伤员，再分别调用两次 ShouldAutoCapture。
    // 此时两者已无 MapHeld，只对活动任务的四个原始引用豁免自动俘虏。
    [HarmonyPatch(typeof(Caravan), "ShouldAutoCapture")]
    private static class PreserveVolunteer
    {
        private static void Postfix(Caravan __instance, Pawn p, ref bool __result)
        {
            if (!__result || !__instance.IsPlayerControlled || p.Faction?.def != VolunDefOf.Volun_Faction) return;
            if (QuestPart_VolunFieldRescue.Active?.Targets.Contains(p) == true) __result = false;
        }
    }

    // 保留原版的到边缘工作、预留与寻路检查，修正其默认的“并俘虏”提示。
    [HarmonyPatch(typeof(FloatMenuOptionProvider_CarryPawnToExit), "GetSingleOptionFor", typeof(Pawn), typeof(FloatMenuContext))]
    private static class CarryLabel
    {
        private static void Postfix(Pawn clickedPawn, FloatMenuOption __result)
        {
            if (__result is { Disabled: false } && QuestPart_VolunFieldRescue.For(clickedPawn.Map)?.Targets.Contains(clickedPawn) == true)
                __result.Label = "CarryToExit".Translate(clickedPawn.Label, clickedPawn);
        }
    }

    // 撤离信标使用原版许可穿梭机。只对本地点倒地的原始目标开放“搬上穿梭机”。
    [HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.IsAllowed))]
    private static class ShuttleAdmission
    {
        private static void Postfix(CompShuttle __instance, Thing t, ref bool __result)
        {
            if (!__result && __instance.permitShuttle && t is Pawn { Downed: true, Dead: false } p &&
                HeldMap(p) == __instance.parent.Map && QuestPart_VolunFieldRescue.For(__instance.parent.Map)?.Targets.Contains(p) == true)
                __result = true;
        }
    }
}
