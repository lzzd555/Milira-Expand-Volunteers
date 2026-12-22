using RimWorld;
using Verse;

namespace MiliraVolunteers;

public class CompProperties_AbilityRequireWeapon : CompProperties_AbilityEffect
{
    public ThingDef requiredWeapon;

    public CompProperties_AbilityRequireWeapon()
    {
        compClass = typeof(CompAbilityEffect_RequireWeapon);
    }
}

/// <summary>
/// 武器门控技能组件：仅当施法者主武器为指定 ThingDef 时允许施放，否则在 Gizmo 栏置灰并提示所需武器。
/// </summary>
public class CompAbilityEffect_RequireWeapon : CompAbilityEffect
{
    public new CompProperties_AbilityRequireWeapon Props => (CompProperties_AbilityRequireWeapon)props;

    private bool HasRequiredWeapon => ScrapMilianUtility.HasEquippedWeapon(parent?.pawn, Props.requiredWeapon);

    public override bool CanCast => base.CanCast && HasRequiredWeapon;

    public override bool GizmoDisabled(out string reason)
    {
        if (!HasRequiredWeapon && Props.requiredWeapon != null)
        {
            reason = "Volunteers.Scrap.NeedWeapon".Translate(Props.requiredWeapon.LabelCap);
            return true;
        }
        return base.GizmoDisabled(out reason);
    }

    public override bool AICanTargetNow(LocalTargetInfo target)
    {
        return HasRequiredWeapon && base.AICanTargetNow(target);
    }

    public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
    {
        if (!HasRequiredWeapon)
        {
            if (throwMessages && Props.requiredWeapon != null)
            {
                Messages.Message(
                    "Volunteers.Scrap.NeedWeapon".Translate(Props.requiredWeapon.LabelCap),
                    parent?.pawn,
                    MessageTypeDefOf.RejectInput,
                    historical: false);
            }
            return false;
        }
        return base.Valid(target, throwMessages);
    }

    public override string ExtraTooltipPart()
    {
        if (Props.requiredWeapon == null)
        {
            return null;
        }
        return "Volunteers.Scrap.RequireWeaponTooltip".Translate(Props.requiredWeapon.LabelCap);
    }
}
