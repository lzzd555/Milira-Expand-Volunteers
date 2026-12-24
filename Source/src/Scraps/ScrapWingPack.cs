using System.Collections.Generic;
using HarmonyLib;
using Milira;
using RimWorld;
using RimWorld.Utility;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

public sealed class Verb_ScrapWingJump : Verb_CastMiliraFly
{
    public override float EffectiveRange => verbProps.range;

    protected override bool TryCastShot()
    {
        Pawn wearer = CasterPawn;
        if (wearer == null || !wearer.Spawned || ReloadableCompSource is not CompScrapWingPack pack ||
            !pack.CanBeUsed(out _) || !CanHitTarget(currentTarget) ||
            !MiliraFlyUtility.ValidJumpTarget(wearer.Map, currentTarget.Cell))
        {
            return false;
        }

        if (!MiliraFlyUtility.DoJump(wearer, currentTarget, null, verbProps,
                target: currentTarget, pawnFlyerOverride: JumpFlyerDef))
        {
            return false;
        }

        pack.UsedOnce();
        return true;
    }
}

public sealed class CompScrapWingPack : CompApparelReloadable
{
    public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
    {
        Pawn wearer = Wearer;
        if (wearer == null || !wearer.IsColonyMechPlayerControlled || !MilianUtility.IsMilian(wearer))
        {
            yield break;
        }

        if (!wearer.Spawned)
        {
            yield break;
        }

        if (wearer.Drafted)
        {
            // Vanilla's apparel command only enables casting for player-controlled colonists.
            foreach (Verb verb in AllVerbs)
            {
                if (!verb.verbProps.hasStandardCommand)
                {
                    continue;
                }

                var jump = new Command_VerbOwner(this)
                {
                    defaultLabel = verb.verbProps.label,
                    defaultDesc = parent.def.description,
                    icon = parent.def.uiIcon,
                    hotKey = Props.hotKey,
                    verb = verb
                };
                if (!CanBeUsed(out string reason))
                {
                    jump.Disable(reason);
                }
                yield return jump;
            }
        }

        // 废品机兵直接用装备栏的卸下图标，其他米莉安保留原有翼架命令。
        if (ScrapMilianUtility.IsScrapMilian(wearer)) yield break;
        var remove = new Command_Action
        {
            defaultLabel = "Volun_RemoveWingPack".Translate(),
            icon = parent.def.uiIcon,
            action = () => wearer.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.RemoveApparel, parent), JobTag.Misc)
        };
        if (wearer.apparel.IsLocked((Apparel)parent))
        {
            remove.Disable("Volun_WingPackLocked".Translate());
        }
        yield return remove;
    }
}

[HarmonyPatch]
public static class Patch_ScrapWingPackCanEquip
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(ApparelUtility), nameof(ApparelUtility.HasPartsToWear))]
    public static void HasPartsPostfix(Pawn p, ThingDef apparel, ref bool __result)
    {
        if (__result && apparel == VolunDefOf.Volun_ScrapWingPack && !MilianUtility.IsMilian(p))
        {
            __result = false;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(EquipmentUtility), nameof(EquipmentUtility.CanEquip),
        new[] { typeof(Thing), typeof(Pawn), typeof(string), typeof(bool) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal })]
    public static void CanEquipPostfix(Thing thing, Pawn pawn, ref string cantReason, ref bool __result)
    {
        if (__result && thing.def == VolunDefOf.Volun_ScrapWingPack && !MilianUtility.IsMilian(pawn))
        {
            cantReason = "Volun_WingPackMilianOnly".Translate();
            __result = false;
        }
    }
}

public sealed class FloatMenuOptionProvider_ScrapWingPack : FloatMenuOptionProvider
{
    private static readonly FloatMenuOptionProvider_Wear WearOptions = new();

    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    protected override bool MechanoidCanDo => true;
    protected override bool RequiresManipulation => true;

    protected override bool AppliesInt(FloatMenuContext context) =>
        context.FirstSelectedPawn.IsColonyMechPlayerControlled &&
        MilianUtility.IsMilian(context.FirstSelectedPawn) &&
        context.FirstSelectedPawn.apparel != null;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing.def == VolunDefOf.Volun_ScrapWingPack)
        {
            return WearOptions.GetOptionsFor(clickedThing, context);
        }

        return clickedThing.def == ThingDefOf.Chemfuel
            ? ReloadOptions(clickedThing, context.FirstSelectedPawn)
            : System.Array.Empty<FloatMenuOption>();
    }

    private static IEnumerable<FloatMenuOption> ReloadOptions(Thing fuel, Pawn wearer)
    {
        foreach (Apparel item in wearer.apparel.WornApparel)
        {
            if (item.TryGetComp<CompScrapWingPack>() is not { } pack)
            {
                continue;
            }

            string label = "Reload".Translate(item.Named("GEAR"), pack.AmmoDef.Named("AMMO")) + " (" + pack.LabelRemaining + ")";
            if (!pack.NeedsReload(allowForcedReload: true))
            {
                yield return new FloatMenuOption(label + ": " + "ReloadFull".Translate(), null);
            }
            else if (!wearer.CanReach(fuel, PathEndMode.ClosestTouch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }
            else if (wearer.carryTracker.AvailableStackSpace(pack.AmmoDef) < pack.MinAmmoNeeded(allowForcedReload: true))
            {
                yield return new FloatMenuOption(label + ": " + "ReloadCannotCarryEnough".Translate(pack.AmmoDef.Named("AMMO")), null);
            }
            else if (ReloadableUtility.FindEnoughAmmo(wearer, fuel.Position, pack, forceReload: true) is not { } supplies)
            {
                yield return new FloatMenuOption(label + ": " + "ReloadNotEnough".Translate(), null);
            }
            else
            {
                yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
                    wearer.jobs.TryTakeOrderedJob(JobGiver_Reload.MakeReloadJob(pack, supplies), JobTag.Misc)), wearer, fuel);
            }
        }
    }
}
