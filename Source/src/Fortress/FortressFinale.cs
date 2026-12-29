using System.Linq;
using RimWorld;
using Verse;
using static MiliraVolunteers.DialogueVoice;

namespace MiliraVolunteers;

/// <summary>战果先行。要塞战斗结束或己方全部撤出后统一完成治愈与尾声对话，永远只使用已登记的角色。</summary>
internal sealed class FortressFinale : IExposable
{
    private bool pending;
    private int siteMapId = -1;
    private int savedCount = 4;

    public void ExposeData()
    {
        Scribe_Values.Look(ref pending, "pending");
        Scribe_Values.Look(ref siteMapId, "siteMapId", -1);
        Scribe_Values.Look(ref savedCount, "savedCount", 4);
    }

    internal void Begin(Map map, int saved)
    {
        pending = true;
        siteMapId = map.uniqueID;
        savedCount = saved;
        VolunteersStoryComponent.GetOrCreate().SetFlag("Q3_FamilyProtected", 1);
    }

    private bool BattlefieldCleared()
    {
        Map map = Find.Maps?.FirstOrDefault(m => m.uniqueID == siteMapId);
        return map == null || AllEvacuated(map) || CombatEnded(map);
    }

    private static bool AllEvacuated(Map map)
    {
        foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
            if (pawn.MapHeld == map) return false;
        foreach (var flyer in map.listerThings.GetThingsOfType<PawnFlyer>())
            if (flyer.FlyingPawn is { Dead: false, IsColonist: true }) return false;
        return true;
    }

    private static bool CombatEnded(Map map)
    {
        if (GenHostility.AnyHostileActiveThreatToPlayer(map, countDormantPawnsAsHostile: true, canBeFogged: true))
            return false;
        // 暂时的电磁眩晕或断电不代表炮塔已被摧毁。
        foreach (var building in map.listerBuildings.allBuildingsNonColonist)
            if (building is Building_Turret turret && turret.HostileTo(Faction.OfPlayer) && turret.IsEverThreat)
                return false;
        // 跃击离图的敌军在落地前暂不在原版威胁列表里。
        foreach (var flyer in map.listerThings.GetThingsOfType<PawnFlyer>())
            if (flyer.FlyingPawn is { Dead: false, Downed: false } pawn && pawn.HostileTo(Faction.OfPlayer))
                return false;
        return true;
    }

    private static Pawn ResolveSpeaker(Pawn vera, Pawn otto, Pawn sister)
    {
        bool Eligible(Pawn p) => p != null && p != vera && p != otto && p != sister
            && p.IsFreeColonist && !p.Dead && !p.Destroyed && !p.IsQuestLodger();

        var general = VolunteerSystemComponent.GetOrCreate()?.Command.General;
        if (Eligible(general)) return general;

        if (Find.Maps != null)
        {
            foreach (var map in Find.Maps)
            {
                if (!map.IsPlayerHome) continue;
                var local = map.mapPawns.FreeColonistsSpawned.FirstOrDefault(Eligible);
                if (local != null) return local;
            }
        }
        return PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.FirstOrDefault(Eligible);
    }

    internal void TryShow()
    {
        if (!pending || Dialog_VolunteerDialogue.Busy) return;
        var story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || story.GetFlag(Q2Dialogue.Pending) != 0) return;
        if (!BattlefieldCleared()) return;
        Pawn sister = Registered(NpcIdentity.SisterTag);
        if (sister != null)
        {
            if (!Ready(sister)) return;
            if (story.GetFlag("SisterHealed") == 0)
            {
                var past = sister.health.hediffSet.GetFirstHediffOfDef(VolunDefOf.Volun_UnforgettablePast);
                if (past != null) sister.health.RemoveHediff(past);
                if (!sister.health.hediffSet.HasHediff(VolunDefOf.Volun_BrightFuture))
                    sister.health.AddHediff(VolunDefOf.Volun_BrightFuture);
                story.SetFlag("SisterHealed", 1);
                Find.LetterStack.ReceiveLetter("Volunteers.Q3.Healed".Translate(),
                    "Volunteers.Q3.Testimony".Translate(), LetterDefOf.PositiveEvent, sister);
            }
        }
        Pawn vera = Registered(NpcIdentity.GunnerTag), otto = Registered(NpcIdentity.ResearcherTag);
        Pawn speaker = ResolveSpeaker(vera, otto, sister);
        var lines = VolunteerConversations.FortressEpilogue(Ready(vera), Ready(otto), sister != null, savedCount);
        Find.WindowStack.Add(new Dialog_VolunteerDialogue("Volunteers.Q3.Epilogue".Translate(), lines,
            voice => voice switch { Vera => vera, Otto => otto, Matins => sister, Player => speaker, _ => null },
            window =>
            {
                pending = false;
                window.Close();
            }));

        Pawn Registered(string tag) =>
            story.TryGetRegisteredNpc(tag, out var pawn) && !pawn.Dead && !story.IsStoryNpcMarkedDead(tag)
                ? pawn : null;
    }

    private static bool Ready(Pawn pawn) => pawn?.Spawned == true && pawn.IsFreeColonist && !pawn.Downed &&
        !pawn.InMentalState && pawn.health.capacities.CanBeAwake;
}
