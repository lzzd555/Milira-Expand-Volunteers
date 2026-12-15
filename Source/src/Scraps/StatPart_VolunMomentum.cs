using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 甲胄骑兵移速加成 StatPart：将当前动能线性映射至 MoveSpeed（满动能 +5.0）。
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
        if (comp == null || comp.CurrentMoveSpeedBonus <= 0.01f)
        {
            return null;
        }
        return "Volunteers.Scrap.MomentumStatPart".Translate(comp.CurrentMoveSpeedBonus.ToString("+0.00;-0.00;0"));
    }
}
