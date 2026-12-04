using HarmonyLib;
using Verse;

namespace MiliraVolunteers;

public class MiliraVolunteersMod : Mod
{
    public const string HarmonyId = "lzzd.miliravolunteers";

    public MiliraVolunteersMod(ModContentPack content) : base(content)
    {
        new Harmony(HarmonyId).PatchAll(typeof(MiliraVolunteersMod).Assembly);
        Log.Message("[MiliraVolunteers] loaded (RimWorld 1.7)");
    }
}
