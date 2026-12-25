using System.Text;
using Verse;

namespace MiliraVolunteers;

/// <summary>卡片、接取确认和任务栏使用同一份已保存的远征报价。本土防御另按本基地估价。</summary>
internal static class FieldBriefing
{
    internal static string Brief(VolunteerOffer offer)
    {
        if (!offer.ValidExpedition) return "Volun.Field.Unavailable".Translate();
        var def = offer.mission;
        if (def.IsRescue) return FieldRescue.Brief(offer.rescue);
        if (def.IsManifest) return FieldManifest.Brief(offer.manifest);
        if (def.IsTransmission) return Transmission(offer.transmission);
        return Blackout(offer.blackout);
    }

    internal static string Detail(VolunteerOffer offer)
    {
        var def = offer.mission;
        if (def.IsRescue) return FieldRescue.Detail(offer.rescue);
        if (def.IsManifest) return FieldManifest.Detail(offer.manifest);
        if (def.IsTransmission) return TransmissionDetails(offer.transmission);
        return BlackoutDetails(offer.blackout);
    }

    internal static string Price(VolunteerOffer offer)
    {
        if (!offer.ValidExpedition) return "—";
        if (offer.mission.IsRescue) return $"100–{offer.rescue.Reward(4)}";
        if (offer.mission.IsManifest) return FieldManifest.Price(offer.manifest);
        if (offer.mission.IsTransmission) return $"{offer.transmission.Waves[0].Reward}–{offer.transmission.Reward}";
        return $"{offer.blackout.Reward(false)}–{offer.blackout.Reward(true)}";
    }

    internal static string Tip(VolunteerOffer offer)
    {
        if (!offer.ValidExpedition) return "Volun.Field.Unavailable".Translate();
        var def = offer.mission;
        (float wealth, float budget, int power) = def.IsRescue
            ? (offer.rescue.Wealth, offer.rescue.Budget, offer.rescue.Power)
            : def.IsManifest ? (offer.manifest.Wealth, offer.manifest.Budget, offer.manifest.Power)
            : def.IsTransmission ? (offer.transmission.Wealth, offer.transmission.Budget, offer.transmission.Power)
            : (offer.blackout.Wealth, offer.blackout.Budget, offer.blackout.Power);
        return "Volun.Rescue.Budget".Translate(wealth.ToString("N0").Named("WEALTH"),
            budget.ToString("0.##").Named("BUDGET"), power.Named("POWER")) + "\n" + Detail(offer);
    }

    internal static string Transmission(TransmissionPlan plan) =>
        "Volun.Field.RadioBrief".Translate(plan.Waves.Count.Named("WAVES"), plan.Count.Named("COUNT"),
            plan.Power.Named("POWER"), plan.Reward.Named("PAY"));

    internal static string TransmissionDetails(TransmissionPlan plan)
    {
        var text = new StringBuilder();
        foreach (var wave in plan.Waves)
        {
            text.AppendLine("Volun.Field.Wave".Translate(wave.Number.Named("N"),
                (wave.Duration / 60).Named("SECONDS"), wave.Power.Named("POWER"), wave.Reward.Named("PAY")));
            for (int i = 0; i < wave.GroupCount; ++i)
            {
                if (wave.Number == 4) text.Append("Volun.Field.Offset".Translate((wave.At(i) / 60).Named("SECONDS")));
                text.AppendLine(FieldExpedition.Roster(wave.Group(i)));
            }
        }
        return text.Append("Volun.Field.RadioRules".Translate()).ToString();
    }

    internal static string Blackout(BlackoutPlan plan) =>
        "Volun.Field.BlackoutBrief".Translate(plan.Count.Named("COUNT"),
            (2 * (plan.Light + plan.Heavy)).Named("TURRETS"), plan.Power.Named("POWER"),
            plan.Reward(false).Named("PAY"));

    internal static string BlackoutDetails(BlackoutPlan plan) =>
        "Volun.Field.BlackoutDetails".Translate(plan.Light.Named("LIGHT"), plan.Heavy.Named("HEAVY"),
            FieldExpedition.Roster(plan.Wing).Named("WING"), FieldExpedition.Roster(plan.Center).Named("CENTER"),
            plan.Reward(true).Named("TOTAL"));
}
