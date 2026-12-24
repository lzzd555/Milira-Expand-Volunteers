using HarmonyLib;
using RimWorld;
using Verse;

namespace MiliraVolunteers.Patches;

// Hediff_Mechlink.PostAdd 会在补齐机械师组件后立即寄信。限定本次调用、本人和这一封信。
[HarmonyPatch(typeof(LetterStack), nameof(LetterStack.ReceiveLetter),
    new[] { typeof(Letter), typeof(string), typeof(int), typeof(bool) })]
internal static class Patch_Q1MechlinkLetter
{
    private static bool Prefix(Letter let)
    {
        var pawn = Q1Guard.RestoringMechlink;
        if (pawn == null || let.def != LetterDefOf.PositiveEvent || let.lookTargets?.PrimaryTarget.Thing != pawn)
            return true;
        TaggedString label = "LetterLabelMechlinkInstalled".Translate() + ": " + pawn.LabelShortCap;
        return let.Label.RawText != label.CapitalizeFirst().RawText;
    }
}
