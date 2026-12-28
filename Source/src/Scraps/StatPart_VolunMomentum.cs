using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 甲胄骑兵的动能加速。冲锋甲本身的移速修正由原版装备属性结算。
/// 通过 Patches/Core/Patch_MoveSpeedMomentum.xml 注入 StatDef(MoveSpeed).parts。
/// </summary>
public class StatPart_VolunMomentum : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req.Thing is not Pawn pawn)
        {
            return;
        }
        Comp_VolunMomentum comp = pawn.TryGetComp<Comp_VolunMomentum>();
        if (comp != null)
        {
            val += comp.CurrentMoveSpeedBonus;
        }
    }

    public override string ExplanationPart(StatRequest req)
    {
        if (req.Thing is not Pawn pawn)
        {
            return null;
        }
        Comp_VolunMomentum comp = pawn.TryGetComp<Comp_VolunMomentum>();
        float offset = comp?.CurrentMoveSpeedBonus ?? 0f;
        if (System.Math.Abs(offset) < 0.005f)
        {
            return null;
        }
        return "Volunteers.Scrap.MomentumStatPart".Translate(offset.ToString("+0.00;-0.00;0"));
    }
}

// 沿用 HediffWithComps，旧存档已有的动能状态也能加载新的显示组件。
public sealed class HediffComp_VolunMomentum : HediffComp
{
    public override string CompLabelInBracketsExtra =>
        Pawn.TryGetComp<Comp_VolunMomentum>() is { } drive
            ? "Volunteers.Scrap.MomentumLabel".Translate(drive.MomentumPercent,
                Pawn.GetStatValue(StatDefOf.MoveSpeed, cacheStaleAfterTicks: 0).ToString("0.00"))
            : null;

    public override string CompTipStringExtra
    {
        get
        {
            var drive = Pawn.TryGetComp<Comp_VolunMomentum>();
            if (drive == null) return null;
            float armor = drive.RequiredArmorDef.equippedStatOffsets.GetStatOffsetFromList(StatDefOf.MoveSpeed);
            return "Volunteers.Scrap.MomentumDetails".Translate(armor.ToString("+0.00;-0.00;0.00"),
                drive.CurrentMoveSpeedBonus.ToString("+0.00;-0.00;0.00"),
                Pawn.GetStatValue(StatDefOf.StaggerDurationFactor).ToStringPercent());
        }
    }
}

public sealed class Comp_CuirassierArmorStatus : ThingComp
{
    public override void Notify_Equipped(Pawn pawn) => pawn.TryGetComp<Comp_VolunMomentum>()?.SyncMomentumHediff(pawn);
    public override void Notify_Unequipped(Pawn pawn) => pawn.TryGetComp<Comp_VolunMomentum>()?.ConsumeAllMomentum(pawn);
}
