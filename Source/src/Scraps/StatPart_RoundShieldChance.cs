using RimWorld;
using Verse;

namespace MiliraVolunteers;

// Ancot 默认按品质放大格挡率。圆盾固定判定区间，面板和实战都读取同一份基础值。
public sealed class StatPart_RoundShieldChance : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req.Def?.defName == "Volun_Scrap_RoundShield")
        {
            val = req.StatBases.GetStatValueFromList(parentStat, val);
        }
    }

    public override string ExplanationPart(StatRequest req)
    {
        return req.Def?.defName == "Volun_Scrap_RoundShield"
            ? "Volunteers.Scrap.FixedBlockChance".Translate().ToString()
            : null;
    }
}
