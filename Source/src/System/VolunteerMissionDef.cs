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
    public bool Playable => kind == VolunteerMissionKind.Supply;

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

    public string Requirements()
    {
        if (kind == VolunteerMissionKind.Dispatch)
            return "Volunteers.Mission.Work".Translate(skill.LabelCap.Named("SKILL"), hours.Named("HOURS"));
        if (kind == VolunteerMissionKind.Combat) return description;
        return string.Join(" / ", supplies.ConvertAll(OptionLabel));
    }

    public static string OptionLabel(ThingDefCountClass option) => $"{option.thingDef.LabelCap} ×{option.count}";
}

public class VolunteerOffer : IExposable
{
    public int id;
    public VolunteerMissionDef mission;
    public int createdAt;
    public int expiresAt;

    public void ExposeData()
    {
        Scribe_Values.Look(ref id, "id");
        Scribe_Defs.Look(ref mission, "mission");
        Scribe_Values.Look(ref createdAt, "createdAt");
        Scribe_Values.Look(ref expiresAt, "expiresAt");
    }
}
