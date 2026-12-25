using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

internal static class DispatchText
{
    private static string Key(VolunteerMissionDef mission) => "Volun.Report." + mission.defName;

    internal static string Place(VolunteerMissionDef mission) => (Key(mission) + ".Place").Translate();

    internal static int Grade(int level) => level switch
    {
        < 3 => 0,
        < 8 => 1,
        < 12 => 2,
        < 18 => 3,
        _ => 4
    };

    internal static string Rating(int level) => ("Volun.Report.Grade" + Grade(level)).Translate();
    internal static string Comment(VolunteerMissionDef mission, int level) =>
        (Key(mission) + ".Grade" + Grade(level)).Translate();
}

/// <summary>结算随工作完成，报告只负责显示结果和选择后续行程。多份同时完工的报告逐份处理。</summary>
public sealed class DispatchResults : IExposable
{
    private List<Report> pending = new();

    private sealed class Report : IExposable
    {
        public VolunteerMissionDef mission;
        public int workerId, mapId, level, hours, points, standard, meals, balance, total;
        public string name;
        public float experience;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref mission, "mission");
            Scribe_Values.Look(ref workerId, "workerId");
            Scribe_Values.Look(ref mapId, "mapId");
            Scribe_Values.Look(ref level, "level");
            Scribe_Values.Look(ref hours, "hours");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref standard, "standard");
            Scribe_Values.Look(ref meals, "meals");
            Scribe_Values.Look(ref balance, "balance");
            Scribe_Values.Look(ref total, "total");
            Scribe_Values.Look(ref name, "name");
            Scribe_Values.Look(ref experience, "experience");
        }

        // 分队、合队或读档后只向实际载有工作人员的远行队下令。
        public Caravan CurrentParty()
        {
            foreach (var party in Find.WorldObjects.Caravans)
                if (party.Spawned && party.IsPlayerControlled &&
                    party.PawnsListForReading.Exists(p => p.thingIDNumber == workerId))
                    return party;
            return null;
        }

        public string Body()
        {
            string reply = "Volun.Report.Reply".Translate(DispatchText.Place(mission).Named("PLACE"),
                DispatchText.Comment(mission, level).Named("COMMENT"));
            string work = "Volun.Report.Work".Translate(name.Named("NAME"), mission.skill.LabelCap.Named("SKILL"),
                level.Named("LEVEL"), hours.Named("HOURS"));
            string pay = "Volun.Report.Pay".Translate(points.Named("POINTS"), standard.Named("BASE"),
                (points - standard).ToString("+0;-0;0").Named("BONUS"));
            string goods = "Volun.Report.Goods".Translate(mission.skill.LabelCap.Named("SKILL"),
                experience.ToString("0.##").Named("XP"), meals.Named("COUNT"));
            string progress = "Volun.Report.Balance".Translate(balance.Named("BALANCE"), total.Named("TOTAL"));
            // 收益保留结算快照，延后查看时按当前章节给出下一步。
            var system = VolunteerSystemComponent.GetOrCreate();
            if (system != null) progress = system.WithStoryGuidance(progress);
            return reply + "\n\n" + work + "\n\n" + pay + "\n" + goods + "\n\n" + progress;
        }
    }

    public void ExposeData()
    {
        Scribe_Collections.Look(ref pending, "reports", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            pending ??= new List<Report>();
            pending.RemoveAll(r => r?.mission == null);
        }
    }

    internal static float FoodMass(int level) =>
        ThingDefOf.MealSurvivalPack.GetStatValueAbstract(StatDefOf.Mass) * VolunteerQuote.Rations(level);

    internal void Complete(VolunteerSystemComponent system, VolunteerMissionDef mission, VolunteerQuote quote,
        int level, Pawn worker, Caravan caravan, int mapId)
    {
        var result = new Report
        {
            mission = mission, workerId = worker.thingIDNumber, name = worker.LabelShortCap,
            mapId = mapId, level = level, hours = quote.Hours, standard = quote.DispatchPoints(8),
            points = quote.DispatchPoints(level), meals = VolunteerQuote.Rations(level)
        };

        // 1.7 XpTotalEarned 只含整级经验。累加当前级进度后求差，可处理升级、学习倍率和满级截断。
        SkillRecord skill = worker.skills.GetSkill(mission.skill);
        float before = skill.XpTotalEarned + skill.xpSinceLastLevel;
        worker.skills.Learn(mission.skill, quote.Experience);
        result.experience = Math.Max(0f, skill.XpTotalEarned + skill.xpSinceLastLevel - before);

        var food = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
        food.stackCount = result.meals;
        CaravanInventoryUtility.GiveThing(caravan, food);
        system.EarnPoints(result.points);
        result.balance = system.Points;
        result.total = system.TotalPointsEarned;
        pending.Add(result);
    }

    public void TryShow()
    {
        if (pending.Count == 0 || Find.WindowStack == null || Find.WindowStack.NonImmediateDialogWindowOpen) return;
        var report = pending[0];
        string title = report.mission.LabelCap + " · " + DispatchText.Rating(report.level);
        string body = report.Body();
        var party = report.CurrentParty();
        if (party != null && party.MassUsage > party.MassCapacity)
            body += "\n\n" + "Volun.Report.Overweight".Translate();

        // 弹窗本身不存档。玩家作出选择之前保留记录，读档只恢复未答复的弹窗。
        if (party == null)
            Find.WindowStack.Add(new Dialog_MessageBox(body, "OK".Translate(), Continue, title: title,
                acceptAction: Continue, cancelAction: Continue));
        else
            Find.WindowStack.Add(new Dialog_MessageBox(body, "Volun.Report.Return".Translate(), Return,
                "Volun.Report.Continue".Translate(), Continue, title, acceptAction: Return, cancelAction: Continue));

        void Continue() => pending.Remove(report);
        void Return()
        {
            if (!pending.Remove(report)) return;
            var current = report.CurrentParty();
            if (current == null || DispatchWorld.ReturnHome(current, report.mapId)) return;
            CameraJumper.TryJumpAndSelect(current);
            Messages.Message("Volun.Report.Reroute".Translate(), current, MessageTypeDefOf.CautionInput, false);
        }
    }
}
