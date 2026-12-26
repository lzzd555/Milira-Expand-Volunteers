using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>用于已完整部署、持有原始敌军名单的战斗。只检查本次任务的成员。</summary>
internal static class MissionEnemy
{
    internal static bool IsActive(Pawn pawn)
    {
        if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.Downed || pawn.IsPrisoner
            || pawn.Faction == Faction.OfPlayer) return false;

        // 跃击会暂时离开地图上的 Pawn 列表。真正离场时世界层才接管，不能凭 DeSpawn 判胜。
        if (!pawn.Spawned) return pawn.MapHeld != null || !pawn.IsWorldPawn();
        return pawn.HostileTo(Faction.OfPlayer);
    }
}
