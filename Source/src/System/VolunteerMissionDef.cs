using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

public enum VolunteerMissionKind { Supply, Dispatch, Combat }

/// <summary>供应选项是互斥的完整交付方案，不能混合折算。</summary>
public class VolunteerMissionDef : Def
{
    public VolunteerMissionKind kind;
    public int chapter = 1;
    public int openingOrder;
    public bool chapterDebut;
    public int reward;
    public List<ThingDefCountClass> supplies;
    public SkillDef skill;
    public int hours;

    public bool LargeSupply => reward == 30;
    public bool IsRescue => kind == VolunteerMissionKind.Combat && defName == "Volun_Mission_Rescue";
    public bool IsManifest => kind == VolunteerMissionKind.Combat && defName == "Volun_Mission_Manifest";
    public bool IsTransmission => kind == VolunteerMissionKind.Combat && defName == "Volun_Mission_Transmission";
    public bool IsHome => kind == VolunteerMissionKind.Combat && defName == "Volun_Mission_Home";
    public bool IsBlackout => kind == VolunteerMissionKind.Combat && defName == "Volun_Mission_Blackout";
    public bool IsExpedition => IsRescue || IsManifest || IsTransmission || IsBlackout;
    public bool Playable => kind is VolunteerMissionKind.Supply or VolunteerMissionKind.Dispatch || IsExpedition || IsHome;

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors()) yield return error;
        if (chapter < 1 || chapter > 3) yield return "chapter must be 1, 2 or 3";
        if (kind == VolunteerMissionKind.Supply)
        {
            if (reward != 15 && reward != 20 && reward != 30) yield return "invalid supply reward";
            if (supplies.NullOrEmpty() || supplies.Exists(x => x?.thingDef == null || x.count <= 0))
                yield return "missing or invalid supply option";
        }
        if (kind == VolunteerMissionKind.Dispatch && (skill == null || hours <= 0))
            yield return "dispatch requires skill and hours";
    }

    public string Requirements() => VolunteerQuote.Create(this, 0f).Requirements(this);

    public static string OptionLabel(ThingDefCountClass option) => $"{option.thingDef.LabelCap} ×{option.count}";
}

public class VolunteerOffer : IExposable
{
    public int id;
    public VolunteerMissionDef mission;
    public int createdAt;
    public int expiresAt;
    public VolunteerQuote quote;
    public RescuePlan rescue;
    public ManifestPlan manifest;
    public TransmissionPlan transmission;
    public BlackoutPlan blackout;

    internal bool ValidExpedition => mission.IsRescue ? rescue?.Valid == true
        : mission.IsManifest ? manifest?.Valid == true
        : mission.IsTransmission ? transmission?.Valid == true
        : mission.IsBlackout && blackout?.Valid == true;

    // 旧版卡片已承诺基准价，读旧档时不可根据新财富重定价。
    public VolunteerQuote Quote => quote ??= VolunteerQuote.Create(mission, 0f);

    public void ExposeData()
    {
        Scribe_Values.Look(ref id, "id");
        Scribe_Defs.Look(ref mission, "mission");
        Scribe_Values.Look(ref createdAt, "createdAt");
        Scribe_Values.Look(ref expiresAt, "expiresAt");
        Scribe_Deep.Look(ref quote, "quote");
        if (mission?.IsRescue == true) Scribe_Deep.Look(ref rescue, "rescue");
        if (mission?.IsManifest == true) Scribe_Deep.Look(ref manifest, "manifest");
        if (mission?.IsTransmission == true) Scribe_Deep.Look(ref transmission, "transmission");
        if (mission?.IsBlackout == true) Scribe_Deep.Look(ref blackout, "blackout");
    }
}
