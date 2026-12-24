using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

// Building_Casket.Open 的信号只带舱本身。最后一个瞬时 Toil 才能同时拿到操作者和实际目标。
[HarmonyPatch(typeof(Toils_General), nameof(Toils_General.Open), new[] { typeof(TargetIndex) })]
internal static class Patch_Q2CasketOpener
{
    private static void Postfix(TargetIndex openableInd, Toil __result)
    {
        __result.AddPreInitAction(() =>
        {
            Pawn actor = __result.actor;
            if (actor?.CurJob?.GetTarget(openableInd).Thing is not Building_CryptosleepCasket target
                || target.Map?.Parent is not PocketMapParent || target.ContainedThing is not Pawn sleeper
                || QuestPart_VolunQ2.For(target.Map)?.IsSleeperCasket(target) != true) return;

            // 被打断、空舱或原版投放失败都不能写入开舱人。仅保存编号，不注册为剧情 NPC。
            __result.AddFinishAction(() =>
            {
                if (sleeper.Spawned && sleeper.Map == target.Map && !sleeper.Dead)
                    VolunteersStoryComponent.GetOrCreate()?.SetFlag(Q2Dialogue.OpenerId, actor.thingIDNumber);
            });
        });
    }
}
