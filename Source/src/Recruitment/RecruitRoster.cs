using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>全殖民地共用一批候选人。待选 Pawn 仅由名单深存，避免世界池随机复用、老化或清理。</summary>
public sealed class RecruitRoster : IExposable
{
    private const int Cycle = 5 * GenDate.TicksPerDay;

    private enum Role { Soldier, Veteran, Medic, Engineer, Exile, Elite }

    private sealed class Offer : IExposable
    {
        public Role role;
        public Pawn pawn;
        public int Chapter => role switch { Role.Soldier => 1, Role.Exile or Role.Elite => 3, _ => 2 };
        public int Cost => role switch { Role.Soldier => 100, Role.Exile => 250, Role.Elite => 450, _ => 200 };
        public string Title => ("Volunteers.Recruits." + role).Translate();

        public void ExposeData()
        {
            Scribe_Values.Look(ref role, "role");
            Scribe_Deep.Look(ref pawn, "pawn");
        }
    }

    private List<Offer> offers = new();
    private int nextRefresh = -1;
    private int rolledChapter;

    public void ExposeData()
    {
        Scribe_Values.Look(ref nextRefresh, "nextRefresh", -1);
        Scribe_Values.Look(ref rolledChapter, "rolledChapter");
        Scribe_Collections.Look(ref offers, "offers", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            offers ??= new List<Offer>();
            offers.RemoveAll(o => o?.pawn == null || o.pawn.Destroyed || o.pawn.Spawned);
        }
    }

    public void Tick(int now, int chapter)
    {
        if (nextRefresh < 0) return;
        if (now >= nextRefresh)
        {
            nextRefresh += ((now - nextRefresh) / Cycle + 1) * Cycle;
            rolledChapter = 0;
            foreach (var offer in offers) Release(offer.pawn);
            offers.Clear();
        }
    }

    private static void Release(Pawn pawn)
    {
        if (pawn != null && !pawn.Discarded && !pawn.Spawned && !pawn.IsWorldPawn())
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
    }

    // 首次查看才生成，升章只补本期新解锁的岗位。招募后本期不会重抽同一席位。
    private void EnsureOffers(int now, int chapter, Map map)
    {
        Tick(now, chapter);
        if (rolledChapter >= chapter) return;
        Faction faction = Find.FactionManager.FirstFactionOfDef(VolunDefOf.Volun_Faction);
        if (faction == null) return;
        if (nextRefresh < 0) nextRefresh = now + Cycle;
        if (rolledChapter < 1)
        {
            Add(Role.Soldier);
            Add(Role.Soldier);
        }
        if (rolledChapter < 2 && chapter >= 2)
        {
            Add(Role.Veteran);
            Add(Role.Medic);
            Add(Role.Engineer);
        }
        if (rolledChapter < 3 && chapter >= 3)
        {
            Add(Role.Exile);
            Add(Role.Elite);
        }
        rolledChapter = chapter;

        void Add(Role role)
        {
            bool exile = role is Role.Exile or Role.Elite;
            PawnKindDef kind = exile ? VolunDefOf.Volun_ExiledMilira : VolunDefOf.Volun_Soldier;
            var request = new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, forceRecruitable: true,
                mustBeCapableOfViolence: role is Role.Soldier or Role.Veteran or Role.Elite,
                validatorPreGear: p => Qualified(p, role), forbidAnyTitle: true, onlyUseForcedBackstories: exile);
            Pawn pawn = null;
            try
            {
                pawn = PawnGenerator.GeneratePawn(request);
                if (pawn == null || !Qualified(pawn, role))
                {
                    Release(pawn);
                    return;
                }
                Train(pawn, role);
                offers.Add(new Offer { role = role, pawn = pawn });
            }
            catch (Exception ex)
            {
                Release(pawn);
                Log.Error($"[MiliraVolunteers] Could not generate recruit {role}: {ex}");
            }
        }
    }

    private static bool Qualified(Pawn pawn, Role role)
    {
        bool Can(SkillDef skill) => !pawn.skills.GetSkill(skill).TotallyDisabled;
        return role switch
        {
            Role.Medic => Can(SkillDefOf.Medicine),
            Role.Engineer => Can(SkillDefOf.Construction) && Can(SkillDefOf.Crafting),
            Role.Exile => true,
            _ => Can(SkillDefOf.Shooting) && Can(SkillDefOf.Melee)
        };
    }

    private static void Train(Pawn pawn, Role role)
    {
        switch (role)
        {
            case Role.Soldier: Floor(SkillDefOf.Shooting, 6); break;
            case Role.Veteran: Floor(SkillDefOf.Shooting, 12); Floor(SkillDefOf.Melee, 8); break;
            case Role.Medic: Floor(SkillDefOf.Medicine, 11); break;
            case Role.Engineer: Floor(SkillDefOf.Construction, 11); Floor(SkillDefOf.Crafting, 8); break;
            case Role.Elite: Floor(SkillDefOf.Shooting, 13); Floor(SkillDefOf.Melee, 9); break;
        }
        void Floor(SkillDef def, int min)
        {
            SkillRecord skill = pawn.skills.GetSkill(def);
            if (skill.Level < min) skill.Level = min - skill.Aptitude;
        }
    }

    private void Hire(Offer offer, VolunteerSystemComponent system, Thing hq, Map destination)
    {
        Pawn pawn = offer.pawn;
        if (system != VolunteerSystemComponent.GetOrCreate() || GenTicks.TicksGame >= nextRefresh
            || !offers.Contains(offer) || system.MissionChapter < offer.Chapter || system.Points < offer.Cost
            || pawn == null || pawn.Destroyed || pawn.Dead || pawn.Spawned || pawn.Discarded
            || !QuestPart_VolunSupply.ValidHQ(hq) || hq.Map != destination)
        {
            Messages.Message("Volunteers.Recruits.Changed".Translate(), MessageTypeDefOf.RejectInput, false);
            return;
        }

        // 沿用原版流浪者的入场方式，确认边缘可到达当前指挥部。没有入口时保留候选与余额。
        if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(destination)
            && !c.Fogged(destination) && c.GetFirstPawn(destination) == null
            && destination.reachability.CanReach(c, hq, PathEndMode.Touch, TraverseMode.PassDoors, Danger.Some),
            destination, CellFinder.EdgeRoadChance_Neutral, out var entry))
        {
            Messages.Message("Volunteers.Recruits.Blocked".Translate(), hq, MessageTypeDefOf.RejectInput, false);
            return;
        }

        GenSpawn.Spawn(pawn, entry, destination);
        if (!pawn.Spawned) return;
        offers.Remove(offer);
        pawn.SetFaction(Faction.OfPlayer);
        system.TrySpendPoints(offer.Cost);
        Messages.Message("Volunteers.Recruits.Joined".Translate(pawn.LabelShortCap.Named("NAME")),
            pawn, MessageTypeDefOf.PositiveEvent, false);
    }

    public float Draw(float width, VolunteerSystemComponent system, Thing hq, float y = 0f)
    {
        if (system == null || !QuestPart_VolunSupply.ValidHQ(hq))
        {
            Widgets.Label(new Rect(0, y, width, 28f), "Volunteers.Recruits.NeedsHQ".Translate());
            return y + 32f;
        }
        Map destination = hq.Map;
        int now = GenTicks.TicksGame;
        EnsureOffers(now, system.MissionChapter, destination);
        if (nextRefresh < 0)
        {
            Widgets.Label(new Rect(0, y, width, 28f), "Volunteers.Recruits.NoFaction".Translate());
            return y + 32f;
        }

        var oldFont = Text.Font;
        var oldAnchor = Text.Anchor;
        var oldColor = GUI.color;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = VolunUI.TextSecondary;
        Widgets.Label(new Rect(0, y, width, 26f), "Volunteers.Recruits.Next".Translate(
            (nextRefresh - now).ToStringTicksToPeriod().Named("TIME")));
        y += 32f;
        bool any = false;
        foreach (var offer in offers)
        {
            if (offer.Chapter > system.MissionChapter) continue;
            any = true;
            var pawn = offer.pawn;
            Rect panel = new Rect(0f, y, width, 92f);
            VolunUI.DrawPanel(panel, VolunUI.CardBg, VolunUI.BorderMuted);
            GUI.color = Color.white;
            Widgets.ThingIcon(new Rect(8f, y + 10f, 72f, 72f), pawn);
            float textWidth = width - 210f;
            string name = pawn.LabelShortCap;
            string title = offer.Title + "  ·  " + name;
            Text.Font = GameFont.Small;
            GUI.color = VolunUI.AccentCyan;
            Widgets.Label(new Rect(86f, y + 5f, textWidth, 25f), title.Truncate(textWidth));
            GUI.color = VolunUI.TextSecondary;
            string bio = "Volunteers.Recruits.Age".Translate(pawn.ageTracker.AgeBiologicalYears.Named("AGE"),
                pawn.gender.GetLabel().Named("GENDER")) + "  ·  " + pawn.story.Adulthood?.TitleCapFor(pawn.gender);
            Widgets.Label(new Rect(86f, y + 32f, textWidth, 22f), bio.Truncate(textWidth));
            Text.Font = GameFont.Tiny;
            GUI.color = VolunUI.TextPrimary;
            string skill = Focus(pawn, offer.role);
            Widgets.Label(new Rect(86f, y + 58f, textWidth, 22f), skill.Truncate(textWidth));
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            if (Widgets.ButtonText(new Rect(width - 116f, y + 9f, 106f, 31f), "Volunteers.Recruits.View".Translate()))
            {
                var info = new Dialog_InfoCard(pawn);
                info.SetTab(Dialog_InfoCard.InfoCardTab.Character);
                Find.WindowStack.Add(info);
            }
            if (Widgets.ButtonText(new Rect(width - 116f, y + 48f, 106f, 34f),
                "Volunteers.Recruits.Hire".Translate(offer.Cost.Named("COST")), active: system.Points >= offer.Cost))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "Volunteers.Recruits.Confirm".Translate(name.Named("NAME"), offer.Cost.Named("COST")),
                    () => Hire(offer, system, hq, destination)));
            }
            y += panel.height + 8f;
        }
        if (!any)
        {
            Widgets.Label(new Rect(0, y, width, 30f), "Volunteers.Recruits.Empty".Translate());
            y += 36f;
        }
        Text.Font = oldFont;
        Text.Anchor = oldAnchor;
        GUI.color = oldColor;
        return y;
    }

    private static string Focus(Pawn pawn, Role role)
    {
        string Skill(SkillDef def) => $"{def.LabelCap} {pawn.skills.GetSkill(def).Level}";
        return role switch
        {
            Role.Medic => Skill(SkillDefOf.Medicine),
            Role.Engineer => Skill(SkillDefOf.Construction) + "   " + Skill(SkillDefOf.Crafting),
            Role.Exile => Skill(SkillDefOf.Intellectual) + "   " + Skill(SkillDefOf.Crafting) + "   " + Skill(SkillDefOf.Social),
            _ => Skill(SkillDefOf.Shooting) + "   " + Skill(SkillDefOf.Melee)
        };
    }
}
