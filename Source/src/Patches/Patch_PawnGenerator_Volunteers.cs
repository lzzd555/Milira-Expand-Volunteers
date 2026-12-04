using HarmonyLib;
using Verse;

namespace MiliraVolunteers.Patches;

/// <summary>
/// 生成器身份锁（双保险）：任何来源（Dev 模式、其它模组、剧情之外的意外调用）
/// 生成到三关键 NPC 的 kind 时，Postfix 幂等地把身份校正为同一张面孔。
/// 我们的 GetOrCreateNpc 内部生成也会经过这里——Apply 幂等，无害。
/// </summary>
[HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) })]
public static class Patch_PawnGenerator_Volunteers
{
    private static void Postfix(Pawn __result)
    {
        if (__result == null || __result.kindDef == null)
        {
            return;
        }
        string tag = NpcIdentity.TagForKind(__result.kindDef);
        if (tag != null)
        {
            NpcIdentity.Apply(__result, tag);
        }
    }
}
