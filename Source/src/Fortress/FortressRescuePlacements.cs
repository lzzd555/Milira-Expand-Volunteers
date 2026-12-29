using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>未安置的获救者在这里深存，关闭指挥部或读档都不需要重生一批同名角色。</summary>
public sealed class FortressRescuePlacements : GameComponent
{
    private List<Pawn> survivors = new();
    internal bool Pending => survivors.Count != 0;
    public FortressRescuePlacements(Game game) { }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref survivors, "fortressSurvivors", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            survivors ??= new();
            survivors.RemoveAll(p => p == null || p.Dead || p.Destroyed || p.Discarded || p.Spawned);
        }
    }

    internal void Accept(Pawn pawn)
    {
        if (!survivors.Contains(pawn)) survivors.Add(pawn);
    }

    internal void Show(Map destination)
    {
        if (Pending && !Find.WindowStack.IsOpen<PlacementWindow>())
            Find.WindowStack.Add(new PlacementWindow(this, destination));
    }

    private bool Settle(Pawn chosen, Map map)
    {
        if (!Pending || Current.Game.GetComponent<FortressRescuePlacements>() != this) return false;
        if (chosen != null)
        {
            if (!survivors.Contains(chosen) || chosen.Dead || chosen.Destroyed || chosen.Discarded ||
                chosen.Spawned || chosen.ParentHolder != null || chosen.IsWorldPawn()) return false;
            Thing hq = map?.IsPlayerHome == true && Find.Maps.Contains(map)
                ? map.listerThings.ThingsOfDef(VolunDefOf.Volun_Headquarters).Find(QuestPart_VolunSupply.ValidHQ) : null;
            // 伤员保留伤势，在指挥部旁交接，避免无法行动的人被独自丢在地图边缘。
            if (hq == null || !CellFinder.TryFindRandomCellNear(hq.Position, map, 12,
                c => c.Standable(map) && !c.Fogged(map) && c.GetFirstPawn(map) == null
                    && map.reachability.CanReach(c, hq, PathEndMode.Touch, TraverseMode.PassDoors, Danger.Some),
                out var cell))
            {
                Messages.Message("Volun.Q3.Rescue.NoSpace".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }
            GenSpawn.Spawn(chosen, cell, map);
            if (!chosen.Spawned) return false;
            chosen.SetFaction(Faction.OfPlayer);
            Messages.Message("Volun.Q3.Rescue.Joined".Translate(chosen.LabelShortCap.Named("NAME")),
                chosen, MessageTypeDefOf.PositiveEvent, false);
        }
        foreach (var pawn in survivors)
            if (pawn != chosen && !pawn.Spawned && !pawn.IsWorldPawn() && !pawn.Discarded)
                Find.WorldPawns.PassToWorld(pawn);
        survivors.Clear();
        return true;
    }

    private sealed class PlacementWindow : Window
    {
        private readonly FortressRescuePlacements roster;
        private readonly Map destination;
        public override Vector2 InitialSize => new(610f, 502f);

        internal PlacementWindow(FortressRescuePlacements roster, Map destination)
        {
            this.roster = roster;
            this.destination = destination;
            forcePause = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
        }

        private void Confirm(Pawn chosen)
        {
            string prompt = chosen == null ? "Volun.Q3.Rescue.ConfirmAll".Translate()
                : "Volun.Q3.Rescue.ConfirmOne".Translate(chosen.LabelShortCap.Named("NAME"));
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(prompt, () =>
            {
                if (roster.Settle(chosen, destination)) Close();
            }));
        }

        public override void DoWindowContents(Rect rect)
        {
            float w = rect.width;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0, 0, w - 35f, 36f), "Volun.Q3.Rescue.Title".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0, 40f, w, 62f), "Volun.Q3.Rescue.Hint".Translate());
            float y = 106f;
            foreach (Pawn pawn in roster.survivors)
            {
                VolunUI.DrawPanel(new Rect(0, y, w, 68f), VolunUI.CardBg, VolunUI.BorderMuted);
                Widgets.ThingIcon(new Rect(6f, y + 4f, 60f, 60f), pawn);
                Widgets.Label(new Rect(78f, y + 7f, w - 302f, 26f), pawn.LabelShortCap.ToString().Truncate(w - 304f));
                string bio = pawn.story.Adulthood?.TitleCapFor(pawn.gender) + " · " +
                    (pawn.Downed ? "Volun.Q3.Rescue.Carry" : "Volun.Q3.Rescue.Walk").Translate();
                Widgets.Label(new Rect(78f, y + 34f, w - 302f, 26f), bio.Truncate(w - 304f));
                if (Widgets.ButtonText(new Rect(w - 214f, y + 16f, 94f, 36f), "Volunteers.Recruits.View".Translate()))
                {
                    var info = new Dialog_InfoCard(pawn);
                    info.SetTab(Dialog_InfoCard.InfoCardTab.Character);
                    Find.WindowStack.Add(info);
                }
                if (Widgets.ButtonText(new Rect(w - 112f, y + 16f, 102f, 36f), "Volun.Q3.Rescue.Invite".Translate()))
                    Confirm(pawn);
                y += 76f;
            }
            if (Widgets.ButtonText(new Rect(0, rect.height - 40f, w * 0.64f, 36f), "Volun.Q3.Rescue.SendAll".Translate()))
                Confirm(null);
            if (Widgets.ButtonText(new Rect(w * 0.64f + 8f, rect.height - 40f, w * 0.36f - 8f, 36f),
                    "Volun.Q3.Rescue.Later".Translate())) Close();
        }
    }
}
