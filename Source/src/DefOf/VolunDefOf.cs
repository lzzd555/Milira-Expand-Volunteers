using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

[DefOf]
public static class VolunDefOf
{
    // PawnKinds
    public static PawnKindDef Volun_Gunner;
    public static PawnKindDef Volun_Researcher;
    public static PawnKindDef Volun_Sister;
    public static PawnKindDef Volun_Soldier;
    public static PawnKindDef Volun_ExiledMilira;
    public static PawnKindDef Volun_Scrap_I;
    public static PawnKindDef Volun_Scrap_II;

    // Apparel & Scrap Items/Weapons
    public static ThingDef Volun_Apparel_GunnerCoat;
    public static ThingDef Volun_Apparel_MechanicCoat;
    public static ThingDef Volun_Transcore_Basic;
    public static ThingDef Volun_Transcore_Standard;
    public static ThingDef Volun_Transcore_High;
    public static ThingDef Volun_Scrap_LightArmor;
    public static ThingDef Volun_Scrap_PlateArmor;
    public static ThingDef Volun_Scrap_Goggle;
    public static ThingDef Volun_Weapon_ScrapRifle;
    public static ThingDef Volun_Weapon_ScrapArcCarbine;

    // Hediffs
    public static HediffDef Volun_Marker_Sister;
    public static HediffDef Volun_UnforgettablePast;
    public static HediffDef Volun_BrightFuture;
    public static HediffDef Volun_NetBound;
    public static HediffDef Volun_GeneralRank;

    // MentalStates
    public static MentalStateDef Volun_PanicBreakdown;

    // Research
    public static ResearchProjectDef Volun_Tech_Base;
    public static ResearchProjectDef Volun_Tech_Scrap1;
    public static ResearchProjectDef Volun_Tech_Scrap2;
    public static ResearchProjectDef Volun_Tech_Scrap3;
    public static ResearchProjectDef Volun_Tech_Scrap4;
    public static ResearchProjectDef Volun_Tech_Scrap5;

    // Quest / Site / Letter / Prefab
    public static QuestScriptDef Volun_Q1_Rescue;
    public static SitePartDef Volun_RaidSite;
    public static LetterDef Volun_Q1Letter;
    public static PrefabDef Volun_RaidCamp;

    static VolunDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(VolunDefOf));
    }
}
