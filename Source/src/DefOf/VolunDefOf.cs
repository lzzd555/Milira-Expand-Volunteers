using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

[DefOf]
public static class VolunDefOf
{
    public static FactionDef Volun_Faction;

    // PawnKinds
    public static PawnKindDef Volun_Gunner;
    public static PawnKindDef Volun_Researcher;
    public static PawnKindDef Volun_Sister;
    public static PawnKindDef Volun_Soldier;
    public static PawnKindDef Volun_ExiledMilira;
    public static PawnKindDef Volun_Scrap_I;
    public static PawnKindDef Volun_Scrap_II;
    public static PawnKindDef Volun_Scrap_Grappler;
    public static PawnKindDef Volun_Scrap_Netcaster;
    public static PawnKindDef Volun_Scrap_Bodyguard;
    public static PawnKindDef Volun_Scrap_Deathstroke;
    public static PawnKindDef Volun_Scrap_Sapper;
    public static PawnKindDef Volun_Scrap_Cuirassier;

    // Apparel & Scrap Items/Weapons
    public static ThingDef Volun_Apparel_GunnerCoat;
    public static ThingDef Volun_Apparel_MechanicCoat;
    public static ThingDef Volun_Transcore_Basic;
    public static ThingDef Volun_Transcore_Standard;
    public static ThingDef Volun_Transcore_High;
    public static ThingDef Volun_Scrap_LightArmor;
    public static ThingDef Volun_Scrap_PlateArmor;
    public static ThingDef Volun_Scrap_Goggle;
    public static ThingDef Volun_Scrap_HunterArmor;
    public static ThingDef Volun_Scrap_GuardArmor;
    public static ThingDef Volun_Scrap_DeathstrokeArmor;
    public static ThingDef Volun_Scrap_SapperArmor;
    public static ThingDef Volun_Scrap_CuirassierArmor;
    public static ThingDef Volun_Scrap_HunterVisor;
    public static ThingDef Volun_Scrap_GuardHelm;
    public static ThingDef Volun_Scrap_SapperHelm;
    public static ThingDef Volun_Scrap_CuirassierHelm;
    public static ThingDef Volun_ScrapWingPack;
    public static ThingDef Volun_Weapon_ScrapRifle;
    public static ThingDef Volun_Weapon_ScrapArcCarbine;
    public static ThingDef Volun_Weapon_ScrapHarpoonGun;
    public static ThingDef Volun_Weapon_ScrapGrenadeLauncher;
    public static ThingDef Volun_Weapon_ScrapGuardBaton;
    public static ThingDef Volun_Weapon_ScrapDeathBlade;
    public static ThingDef Volun_Weapon_ScrapChargeLance;

    // Scrap Ability Buildings / Flyers
    public static ThingDef Volun_ScrapRingWall;
    public static ThingDef Volun_ScrapClusterMine;
    public static ThingDef Volun_GrappleFlyer;
    public static ThingDef Volun_GrapplePullFlyer;
    public static ThingDef Volun_HijackFlyer;
    public static ThingDef Volun_LeapWallFlyer;
    public static ThingDef Volun_CuirassierChargeFlyer;
    public static ThingDef Volun_RamKnockbackFlyer;

    // Hediffs
    public static HediffDef Volun_Marker_Sister;
    public static HediffDef Volun_UnforgettablePast;
    public static HediffDef Volun_BrightFuture;
    public static HediffDef Volun_NetBound;
    public static HediffDef Volun_GeneralRank;
    public static HediffDef Volun_Momentum;
    public static HediffDef Volun_DeathstrokeDrive;

    // Abilities
    public static AbilityDef Volun_Ability_CallVolunteers4;
    public static AbilityDef Volun_Ability_CallVolunteers8;
    public static AbilityDef Volun_Ability_CallVolunteers12;
    public static AbilityDef Volun_Ability_VolunteerOrbitalStrike;
    public static AbilityDef Volun_Ability_CallMiliraVolunteers;
    public static AbilityDef Volun_Ability_SignalDisruption;
    public static AbilityDef Volun_Ability_Grapple;
    public static AbilityDef Volun_Ability_Netcast;
    public static AbilityDef Volun_Ability_HijackCharge;
    public static AbilityDef Volun_Ability_LeapWall;
    public static AbilityDef Volun_Ability_ClusterMines;
    public static AbilityDef Volun_Ability_CuirassierCharge;

    // MentalStates
    public static MentalStateDef Volun_PanicBreakdown;

    // Research
    public static ResearchProjectDef Volun_Tech_Locked;
    public static ResearchProjectDef Volun_Tech_Base;
    public static ResearchProjectDef Volun_Tech_Scrap1;
    public static ResearchProjectDef Volun_Tech_Scrap2;
    public static ResearchProjectDef Volun_Tech_Scrap3;
    public static ResearchProjectDef Volun_Tech_Scrap4;
    public static ResearchProjectDef Volun_Tech_Scrap5;

    // Quest / Site / Letter / Prefab
    public static ThingDef Volun_Headquarters;
    public static QuestScriptDef Volun_SupplyDelivery;
    public static QuestScriptDef Volun_Dispatch;
    public static QuestScriptDef Volun_FieldRescue;
    public static SitePartDef Volun_FieldRescueSite;
    public static QuestScriptDef Volun_FieldManifest;
    public static SitePartDef Volun_ManifestSite;
    public static ThingDef Volun_TransitManifest;
    public static ThingDef Volun_TransitOrders;
    public static QuestScriptDef Volun_FieldTransmission;
    public static SitePartDef Volun_TransmissionSite;
    public static QuestScriptDef Volun_HomeDefense;
    public static QuestScriptDef Volun_FieldBlackout;
    public static SitePartDef Volun_BlackoutSite;
    public static JobDef Volun_Q1Contact;
    public static JobDef Volun_ScrapTechTalk;
    public static JobDef Volun_SupportTalk;
    public static QuestScriptDef Volun_Q1_Rescue;
    public static SitePartDef Volun_RaidSite;
    public static QuestScriptDef Volun_Q2_Ruins;
    public static SitePartDef Volun_ChurchRuins;
    public static QuestScriptDef Volun_Q3_Fortress;
    public static SitePartDef Volun_PrisonFortress;
    public static LetterDef Volun_Q1Letter;
    public static PrefabDef Volun_RaidCamp;

    static VolunDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(VolunDefOf));
    }
}
