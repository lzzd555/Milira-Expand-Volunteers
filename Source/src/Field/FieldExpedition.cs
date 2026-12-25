using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace MiliraVolunteers;

/// <summary>四种远征共用同一套选址、可用性和地点清理规则。</summary>
internal static class FieldExpedition
{
    internal static bool CanOffer => Find.Storyteller?.difficulty?.allowViolentQuests == true &&
        RescueBattle.Attackers(Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction)) != null;

    internal static bool Eligible(Map home, PlanetTile tile) =>
        home?.IsPlayerHome == true && tile.Valid && tile.Layer == home.Tile.Layer && tile.LayerDef.SurfaceTiles
        && tile.Tile.PrimaryBiome is { canExitMap: true, implemented: true, canBuildBase: true }
        && !tile.Tile.WaterCovered && !Find.World.Impassable(tile)
        && !Find.WorldObjects.AnyWorldObjectAt(tile) && (!ModsConfig.OdysseyActive || Find.World.landmarks[tile] == null)
        && Find.WorldReachability.CanReach(home.Tile, tile);

    // 只在打开确认框时选址。默认队速下优先保留至少一天给集结与作战。
    internal static bool TryDestination(Map home, out PlanetTile tile, out int travel)
    {
        tile = PlanetTile.Invalid;
        travel = 0;
        if (!CanOffer || home?.IsPlayerHome != true || !home.Tile.LayerDef.SurfaceTiles) return false;
        for (int i = 0; i < 5; i++)
        {
            if (!TileFinder.TryFindNewSiteTile(out var proposed, home.Tile, i < 3 ? 4 : 1, i < 3 ? 10 : 4,
                selectLandmarkChance: 0f, validator: t => Eligible(home, t))) continue;
            int ticks = DispatchWorld.EstimateTravel(home, proposed);
            if (ticks <= 0 || ticks >= VolunteerMissionPool.Deadline || tile.Valid && ticks >= travel) continue;
            tile = proposed;
            travel = ticks;
            if (travel <= 2 * GenDate.TicksPerDay) break;
        }
        return tile.Valid;
    }

    internal static string Roster(List<PawnKindDef> units) =>
        string.Join(" · ", units.GroupBy(k => k).Select(g => g.Key.LabelCap + " ×" + g.Count()));

    internal static bool TryCreate<T>(Thing hq, VolunteerOffer offer, PlanetTile tile,
        SitePartDef siteDef, QuestScriptDef script, string siteName, string description,
        string messageKey, Func<T, Site> getSite) where T : QuestPartActivable
    {
        Site site = null;
        Quest quest = null;
        try
        {
            site = SiteMaker.MakeSite(siteDef, tile, null, threatPoints: 0f);
            site.customLabel = siteName;
            var slate = new Slate();
            slate.Set("site", site);
            slate.Set("map", hq.Map);
            slate.Set("volunOffer", offer);
            slate.Set<string>("resolvedQuestName", offer.mission.LabelCap);
            slate.Set("resolvedQuestDescription", description);
            quest = QuestGen.Generate(script, slate);
            var part = quest?.GetFirstPartOfType<T>();
            if (part == null || getSite(part) != site || !quest.initiallyAccepted) throw new InvalidOperationException("Missing expedition part");
            Find.QuestManager.Add(quest);
            if (part.State != QuestPartState.Enabled) throw new InvalidOperationException("Expedition was not activated");
            Find.WorldObjects.Add(site);
        }
        catch (Exception ex)
        {
            if (quest != null && Find.QuestManager.Contains(quest)) Find.QuestManager.Remove(quest);
            if (site?.Spawned == true) Find.WorldObjects.Remove(site);
            Log.Error($"[MiliraVolunteers] Failed to create expedition {offer.id}: {ex}");
            return false;
        }
        Messages.Message(messageKey.Translate(site.Label.Named("SITE")), site, MessageTypeDefOf.PositiveEvent, false);
        return true;
    }

    internal static void RemoveUnvisited(Site site)
    {
        if (site?.Spawned != true || site.HasMap) return;
        foreach (var caravan in Find.WorldObjects.Caravans)
            if (caravan.pather.Destination == site.Tile && caravan.pather.ArrivalAction is CaravanArrivalAction_VisitSite)
                caravan.pather.StopDead();
        // 在途空投仍由原版处理落地与重组，不能删除舱或乘员。
        foreach (var pods in Find.WorldObjects.TravellingTransporters)
            if (pods.destinationTile == site.Tile && pods.arrivalAction is TransportersArrivalAction_VisitSite)
                pods.arrivalAction = null;
        site.Destroy();
    }
}
