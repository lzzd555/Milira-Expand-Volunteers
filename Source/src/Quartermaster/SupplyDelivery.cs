using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>军团和军需共用的实物发放。全部舱位和货物准备好后才投放。</summary>
internal static class SupplyDelivery
{
    private const int StacksPerPod = 12;

    internal static bool TryDrop(Thing hq, IReadOnlyDictionary<ThingDef, int> goods)
    {
        if (!QuestPart_VolunSupply.ValidHQ(hq) || goods == null || goods.Count == 0) return false;
        Map map = hq.Map;
        long stacks = 0;
        foreach (var (def, amount) in goods)
        {
            if (def == null || def.category != ThingCategory.Item || amount <= 0 || def.stackLimit <= 0)
                return Failed(hq);
            stacks += 1L + (amount - 1) / def.stackLimit;
        }
        long needed = (stacks + StacksPerPod - 1) / StacksPerPod;
        var cells = new List<IntVec3>();
        foreach (var c in GenRadial.RadialCellsAround(hq.Position, 45f, false))
        {
            if (!DropCellFinder.IsGoodDropSpot(c, map, false, false, false)
                || c.Roofed(map) || c.GetFirstPawn(map) != null || c.ContainsStaticFire(map)
                || !map.reachability.CanReach(c, hq, PathEndMode.Touch, TraverseMode.PassDoors, Danger.Deadly))
                continue;
            cells.Add(c);
            if (cells.Count == needed) break;
        }
        if (cells.Count != needed) return Failed(hq);

        var pods = new List<Skyfaller>(cells.Count);
        try
        {
            ActiveTransporterInfo cargo = null;
            foreach (var (def, amount) in goods)
            {
                var stuff = GenStuff.DefaultStuffFor(def);
                if (def.MadeFromStuff && stuff == null)
                    throw new InvalidOperationException($"Missing material for {def.defName}");
                int left = amount;
                while (left > 0)
                {
                    if (cargo == null || cargo.innerContainer.Count >= StacksPerPod)
                    {
                        cargo = new ActiveTransporterInfo { leaveSlag = false, openDelay = 110 };
                        var pod = (ActiveTransporter)ThingMaker.MakeThing(ThingDefOf.ActiveDropPod);
                        pod.Contents = cargo;
                        pods.Add(SkyfallerMaker.MakeSkyfaller(ThingDefOf.DropPodIncoming, pod));
                    }
                    var item = ThingMaker.MakeThing(def, stuff);
                    item.stackCount = Math.Min(left, def.stackLimit);
                    left -= item.stackCount;
                    if (!cargo.innerContainer.TryAdd(item, canMergeWithExistingStacks: false))
                        throw new InvalidOperationException($"Cannot load {def.defName}");
                }
            }
            for (int i = 0; i < pods.Count; i++)
            {
                GenSpawn.Spawn(pods[i], cells[i], map);
                if (!pods[i].Spawned) throw new InvalidOperationException("Drop pod not spawned");
            }
        }
        catch (Exception ex)
        {
            foreach (var pod in pods)
                if (!pod.Destroyed) pod.Destroy();
            Log.Error($"[MiliraVolunteers] Failed to deliver supplies: {ex}");
            return Failed(hq);
        }

        Messages.Message("Volun.Store.Incoming".Translate(pods.Count.Named("COUNT")),
            new TargetInfo(cells[0], map), MessageTypeDefOf.PositiveEvent, false);
        return true;
    }

    private static bool Failed(Thing hq)
    {
        Messages.Message("Volun.Store.NoDrop".Translate(), hq, MessageTypeDefOf.RejectInput, false);
        return false;
    }
}
