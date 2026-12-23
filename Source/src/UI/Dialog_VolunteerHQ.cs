using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军指挥部四页窗口：任务 / 招募 / 据点 / 科技。
/// 布局参照 Ratkin Underground+ 电台三段式控制台（左状态栏 + 右主视口 + 底指令栏），不含好感度与人物头像。
/// </summary>
public class Dialog_VolunteerHQ : Window
{
    private enum Tab { Missions, Recruit, Outposts, Tech }

    private readonly struct BlueprintEntry
    {
        public readonly string TitleKey;
        public readonly string DescKey;
        public readonly int Cost;
        public readonly int IconTier; // 1=Basic, 2=Standard, 3=High
        public readonly System.Func<ResearchProjectDef> ProjectGetter;
        public readonly System.Func<ResearchProjectDef> PrereqGetter;

        public BlueprintEntry(
            string titleKey,
            string descKey,
            int cost,
            int iconTier,
            System.Func<ResearchProjectDef> projectGetter,
            System.Func<ResearchProjectDef> prereqGetter)
        {
            TitleKey = titleKey;
            DescKey = descKey;
            Cost = cost;
            IconTier = iconTier;
            ProjectGetter = projectGetter;
            PrereqGetter = prereqGetter;
        }
    }

    private static readonly BlueprintEntry[] BlueprintCatalog =
    {
        new BlueprintEntry(
            "Volunteers.HQ.Tech.Scrap1Title",
            "Volunteers.HQ.Tech.Scrap1Desc",
            100,
            1,
            () => VolunDefOf.Volun_Tech_Scrap1,
            () => VolunDefOf.Volun_Tech_Base),
        new BlueprintEntry(
            "Volunteers.HQ.Tech.Scrap2Title",
            "Volunteers.HQ.Tech.Scrap2Desc",
            250,
            2,
            () => VolunDefOf.Volun_Tech_Scrap2,
            () => VolunDefOf.Volun_Tech_Scrap1),
        new BlueprintEntry(
            "Volunteers.HQ.Tech.Scrap3Title",
            "Volunteers.HQ.Tech.Scrap3Desc",
            400,
            3,
            () => VolunDefOf.Volun_Tech_Scrap3,
            () => VolunDefOf.Volun_Tech_Scrap2),
        new BlueprintEntry(
            "Volunteers.HQ.Tech.Scrap4Title",
            "Volunteers.HQ.Tech.Scrap4Desc",
            400,
            3,
            () => VolunDefOf.Volun_Tech_Scrap4,
            () => VolunDefOf.Volun_Tech_Scrap2),
        new BlueprintEntry(
            "Volunteers.HQ.Tech.Scrap5Title",
            "Volunteers.HQ.Tech.Scrap5Desc",
            450,
            3,
            () => VolunDefOf.Volun_Tech_Scrap5,
            () => VolunDefOf.Volun_Tech_Scrap2),
    };

    private const float HeaderHeight = 38f;
    private const float LeftPanelWidth = 204f;
    private const float ColumnGap = 12f;
    private const float DeckHeight = 56f;

    private static readonly Tab[] TabOrder = { Tab.Missions, Tab.Recruit, Tab.Outposts, Tab.Tech };

    private readonly Thing hqBuilding;
    private Tab currentTab = Tab.Missions;
    private Vector2 scrollPosition;
    private float scrollContentHeight;
    private string cachedGeneralName;

    public override Vector2 InitialSize => new Vector2(840f, 580f);

    public Dialog_VolunteerHQ(Thing hqBuilding = null)
    {
        this.hqBuilding = hqBuilding;
        doCloseX = true;
        doCloseButton = false;
        closeOnClickedOutside = false;
        absorbInputAroundWindow = true;
    }

    public override void PreOpen()
    {
        base.PreOpen();
        cachedGeneralName = ResolveGeneralName();
        var system = VolunteerSystemComponent.GetOrCreate();
        system?.MissionPool.Open(Find.TickManager.TicksGame, system.MissionChapter);
    }

    public override void DoWindowContents(Rect inRect)
    {
        VolunteerSystemComponent system = VolunteerSystemComponent.GetOrCreate();

        DrawTopBar(inRect);

        float bodyTop = HeaderHeight + 8f;
        float bodyHeight = inRect.height - bodyTop - DeckHeight - 10f;

        Rect leftRect = new Rect(0f, bodyTop, LeftPanelWidth, bodyHeight);
        Rect viewportRect = new Rect(LeftPanelWidth + ColumnGap, bodyTop, inRect.width - LeftPanelWidth - ColumnGap, bodyHeight);
        Rect deckRect = new Rect(0f, inRect.height - DeckHeight, inRect.width, DeckHeight);

        DrawLeftStatusPanel(leftRect, system);
        DrawMainViewport(viewportRect, system);
        DrawBottomDeck(deckRect, system);
    }

    private static string ResolveGeneralName()
    {
        if (VolunDefOf.Volun_GeneralRank == null)
        {
            return null;
        }
        List<Pawn> colonists = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists;
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn pawn = colonists[i];
            if (pawn?.health?.hediffSet != null && pawn.health.hediffSet.HasHediff(VolunDefOf.Volun_GeneralRank))
            {
                return pawn.LabelShortCap;
            }
        }
        return null;
    }

    private static void DrawTopBar(Rect inRect)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        Texture2D headerTex = VolunTextures.OpenHQ ?? VolunTextures.HQBuilding;
        if (headerTex != null)
        {
            Rect iconRect = new Rect(2f, 4f, 28f, 28f);
            Widgets.DrawTextureFitted(iconRect, headerTex, 1f);
        }

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(36f, 0f, inRect.width - 250f, 36f), "Volunteers.HQ.Title".Translate());

        // 右侧链路在线状态，留出 >=38px 避让窗口右上角 doCloseX
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        string onlineText = "Volunteers.HQ.ChannelOnline".Translate();
        float rightEdge = inRect.xMax - 40f;
        float textW = Text.CalcSize(onlineText).x + 4f;
        GUI.color = VolunUI.AccentGreen;
        Widgets.Label(new Rect(rightEdge - textW - 14f, 6f, 14f, 24f), "●");
        GUI.color = VolunUI.TextSecondary;
        Widgets.Label(new Rect(rightEdge - textW, 6f, textW, 24f), onlineText);

        VolunUI.DrawDivider(0f, HeaderHeight - 1f, inRect.width, VolunUI.BorderMuted);
        Widgets.DrawBoxSolid(new Rect(0f, HeaderHeight - 2f, 128f, 2f), VolunUI.AccentGold);

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
    }

    private void DrawLeftStatusPanel(Rect rect, VolunteerSystemComponent system)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        VolunUI.DrawPanel(rect, VolunUI.PanelBg, VolunUI.BorderMuted, 1);
        Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 2f), VolunUI.AccentGold);

        Rect inner = rect.ContractedBy(11f);
        float y = inner.y + 2f;

        // 区块 1：指挥部状态
        DrawSidebarHeader(inner.x, ref y, inner.width, "Volunteers.HQ.Panel.Status".Translate());

        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            VolunUI.AccentGreen,
            "Volunteers.HQ.Status.SignalLabel".Translate(),
            "Volunteers.HQ.Status.SignalOnline".Translate(),
            VolunUI.AccentGreen);
        y += 22f;

        bool hasGeneral = !string.IsNullOrEmpty(cachedGeneralName);
        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            hasGeneral ? VolunUI.AccentCyan : VolunUI.TextMuted,
            "Volunteers.HQ.Status.GeneralLabel".Translate(),
            hasGeneral ? cachedGeneralName : "Volunteers.HQ.Status.NoGeneral".Translate().ToString(),
            hasGeneral ? VolunUI.TextPrimary : VolunUI.TextMuted);
        y += 22f;

        string tileText = hqBuilding?.Map != null ? hqBuilding.Map.Tile.ToString() : "—";
        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            new Color(0.55f, 0.72f, 0.80f),
            "Volunteers.HQ.Status.TileLabel".Translate(),
            tileText,
            VolunUI.TextPrimary);
        y += 30f;

        // 区块 2：义勇军点数与档位
        DrawSidebarHeader(inner.x, ref y, inner.width, "Volunteers.HQ.Panel.Resources".Translate());

        int currentPts = system?.Points ?? 0;
        int totalPts = system?.TotalPointsEarned ?? 0;
        int tier = system?.GeneralAbilityTier ?? 0;

        Rect ptsBox = new Rect(inner.x, y, inner.width, 54f);
        VolunUI.DrawPanel(ptsBox, VolunUI.ViewportBg, VolunUI.BorderMuted, 1);
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = VolunUI.TextSecondary;
        Widgets.Label(new Rect(ptsBox.x + 8f, ptsBox.y + 5f, ptsBox.width - 16f, 18f), "Volunteers.HQ.Status.CurrentPoints".Translate());

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.LowerLeft;
        GUI.color = VolunUI.AccentGold;
        Widgets.Label(new Rect(ptsBox.x + 8f, ptsBox.y + 18f, ptsBox.width - 16f, 32f), currentPts.ToString());
        y += 62f;

        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            VolunUI.AccentGold,
            "Volunteers.HQ.Status.TotalPoints".Translate(),
            totalPts.ToString(),
            VolunUI.TextPrimary);
        y += 22f;

        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            VolunUI.AccentCyan,
            "Volunteers.HQ.Status.GeneralTier".Translate(),
            $"{tier} / 3",
            VolunUI.AccentCyan);
        y += 24f;

        float tierProgress;
        string tierProgressLabel;
        if (tier <= 0)
        {
            tierProgress = totalPts / (float)VolunteerSystemComponent.Tier1Points;
            tierProgressLabel = $"{totalPts} / {VolunteerSystemComponent.Tier1Points}";
        }
        else if (tier == 1)
        {
            tierProgress = (totalPts - VolunteerSystemComponent.Tier1Points) / (float)(VolunteerSystemComponent.Tier2Points - VolunteerSystemComponent.Tier1Points);
            tierProgressLabel = $"{totalPts} / {VolunteerSystemComponent.Tier2Points}";
        }
        else if (tier == 2)
        {
            tierProgress = (totalPts - VolunteerSystemComponent.Tier2Points) / (float)(VolunteerSystemComponent.Tier3Points - VolunteerSystemComponent.Tier2Points);
            tierProgressLabel = $"{totalPts} / {VolunteerSystemComponent.Tier3Points}";
        }
        else
        {
            tierProgress = 1f;
            tierProgressLabel = "Volunteers.HQ.Status.TierMax".Translate();
        }
        VolunUI.DrawProgressBar(new Rect(inner.x, y, inner.width, 18f), tierProgress, new Color(0.24f, 0.56f, 0.72f, 0.95f), tierProgressLabel);
        y += 30f;

        // 区块 3：战线概览
        DrawSidebarHeader(inner.x, ref y, inner.width, "Volunteers.HQ.Panel.Overview".Translate());

        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            VolunUI.TextSecondary,
            "Volunteers.HQ.Overview.Missions".Translate(),
            (system?.MissionPool.PlayableCount ?? 0).ToString(),
            VolunUI.TextPrimary);
        y += 22f;

        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            VolunUI.TextSecondary,
            "Volunteers.HQ.Overview.Outposts".Translate(),
            (system?.outposts?.Count ?? 0).ToString(),
            VolunUI.TextPrimary);
        y += 22f;

        int masteredBlueprints = CountMasteredScrapTechs();
        VolunUI.DrawStatusLine(
            new Rect(inner.x, y, inner.width, 20f),
            VolunUI.AccentGold,
            "Volunteers.HQ.Overview.Blueprints".Translate(),
            $"{masteredBlueprints} / 5",
            masteredBlueprints > 0 ? VolunUI.AccentGreen : VolunUI.AccentGold);

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
    }

    private static void DrawSidebarHeader(float x, ref float y, float width, string title)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = VolunUI.AccentGold;
        Widgets.Label(new Rect(x, y, width, 18f), title);
        y += 19f;
        VolunUI.DrawDivider(x, y, width, VolunUI.BorderMuted);
        y += 6f;
    }

    private void DrawMainViewport(Rect rect, VolunteerSystemComponent system)
    {
        Color prevColor = GUI.color;
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;

        VolunUI.DrawPanel(rect, VolunUI.ViewportBg, VolunUI.BorderMuted, 2);

        // 视口顶部标题条
        Rect headerRect = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, 34f);
        Widgets.DrawBoxSolid(headerRect, VolunUI.HeaderBg);
        VolunUI.DrawDivider(headerRect.x, headerRect.yMax, headerRect.width, VolunUI.BorderMuted);

        Color tabAccent = TabAccentColor(currentTab);
        Widgets.DrawBoxSolid(new Rect(headerRect.x, headerRect.y, 4f, headerRect.height), tabAccent);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(headerRect.x + 14f, headerRect.y, headerRect.width - 200f, headerRect.height), TabHeaderText(currentTab));

        string badgeText = TabHeaderBadge(currentTab, system);
        Text.Font = GameFont.Tiny;
        float badgeW = Mathf.Max(88f, Text.CalcSize(badgeText).x + 20f);
        Rect badgeRect = new Rect(headerRect.xMax - badgeW - 10f, headerRect.y + 6f, badgeW, 22f);
        VolunUI.DrawBadge(badgeRect, badgeText, new Color(0.10f, 0.12f, 0.145f, 0.95f), tabAccent, VolunUI.TextPrimary);

        // 滚动内容区
        Rect scrollOuter = new Rect(rect.x + 10f, headerRect.yMax + 8f, rect.width - 20f, rect.height - headerRect.height - 18f);
        float viewWidth = scrollOuter.width - 16f;
        Rect viewRect = new Rect(0f, 0f, viewWidth, Mathf.Max(scrollContentHeight, scrollOuter.height));

        Widgets.BeginScrollView(scrollOuter, ref scrollPosition, viewRect);
        switch (currentTab)
        {
            case Tab.Missions:
                scrollContentHeight = DrawMissions(viewWidth, system);
                break;
            case Tab.Recruit:
                scrollContentHeight = DrawRecruit(viewWidth, system);
                break;
            case Tab.Outposts:
                scrollContentHeight = DrawOutposts(viewWidth, system);
                break;
            case Tab.Tech:
                scrollContentHeight = DrawTech(viewWidth, system);
                break;
        }
        Widgets.EndScrollView();

        Text.Anchor = prevAnchor;
        Text.Font = prevFont;
        GUI.color = prevColor;
    }

    private void DrawBottomDeck(Rect rect, VolunteerSystemComponent system)
    {
        VolunUI.DrawPanel(rect, VolunUI.DeckBg, VolunUI.BorderMuted, 1);

        bool anyBlueprintReady = IsAnyBlueprintExchangeReady(system);
        float btnX = rect.x + 12f;
        float btnY = rect.y + 10f;
        float tabW = 148f;
        float btnH = 36f;
        float gap = 10f;

        for (int i = 0; i < TabOrder.Length; i++)
        {
            Tab tab = TabOrder[i];
            Rect tabRect = new Rect(btnX + i * (tabW + gap), btnY, tabW, btnH);
            bool showDot = tab == Tab.Tech && anyBlueprintReady;
            if (VolunUI.DrawDeckTabButton(tabRect, TabLabel(tab), currentTab == tab, showDot))
            {
                if (currentTab != tab)
                {
                    currentTab = tab;
                    scrollPosition = Vector2.zero;
                }
            }
        }

        Rect closeRect = new Rect(rect.xMax - 116f, btnY, 104f, btnH);
        if (VolunUI.DrawActionButton(
                closeRect,
                "Close".Translate(),
                new Color(0.18f, 0.16f, 0.16f, 0.95f),
                new Color(0.28f, 0.21f, 0.21f, 0.98f),
                VolunUI.BorderMuted,
                VolunUI.TextPrimary))
        {
            Close();
        }
    }

    private float DrawMissions(float width, VolunteerSystemComponent system)
    {
        if (system == null) return 0f;
        var pool = system.MissionPool;
        int now = Find.TickManager.TicksGame;
        bool valid = QuestPart_VolunSupply.ValidHQ(hqBuilding);
        float y = 4f;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Tiny;
        GUI.color = VolunUI.TextSecondary;
        string info = "Volunteers.Mission.Guide".Translate();
        float infoHeight = Text.CalcHeight(info, width);
        Widgets.Label(new Rect(0, y, width, infoHeight + 2f), info);
        y += infoHeight + 10f;

        if (pool.NextRefill > now)
            DrawNote("Volunteers.Mission.Refill".Translate(TimeLeft(pool.NextRefill, now).Named("TIME")));
        if (pool.SupplyReadyAt(false) > now)
            DrawNote("Volunteers.Mission.Small".Translate(TimeLeft(pool.SupplyReadyAt(false), now).Named("TIME")));
        if (pool.SupplyReadyAt(true) > now)
            DrawNote("Volunteers.Mission.Large".Translate(TimeLeft(pool.SupplyReadyAt(true), now).Named("TIME")));

        // 优先展示物资。点击接取会弹出确认框，确认时重新核验任务和地图。
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var offer in pool.Offers)
            {
                var def = offer.mission;
                if (def.Playable != (pass == 0)) continue;
                var accent = def.Playable ? VolunUI.AccentGreen : VolunUI.TextMuted;
                string requirements = def.Requirements();
                float innerWidth = width - 30f;
                Text.Font = GameFont.Small;
                float detailsHeight = Text.CalcHeight(requirements, innerWidth - 116f);
                float titleHeight = Text.CalcHeight(def.LabelCap, innerWidth - 204f);
                float height = Mathf.Max(86f, titleHeight + detailsHeight + 36f);
                Rect card = new Rect(0f, y, width, height);
                VolunUI.DrawPanel(card, def.Playable ? VolunUI.CardBg : VolunUI.CardBgMuted, VolunUI.BorderMuted);
                Widgets.DrawBoxSolid(new Rect(1f, y + 1f, 3f, height - 2f), accent);
                VolunUI.DrawBadge(new Rect(13f, y + 10f, 74f, 22f),
                    ("Volunteers.Mission." + def.kind).Translate(), VolunUI.ViewportBg, accent, accent);
                GUI.color = def.Playable ? VolunUI.TextPrimary : VolunUI.TextSecondary;
                Widgets.Label(new Rect(96f, y + 9f, innerWidth - 204f, titleHeight + 2f), def.LabelCap);
                float detailY = y + 14f + titleHeight;
                GUI.color = VolunUI.TextSecondary;
                Widgets.Label(new Rect(14f, detailY, innerWidth - 116f, detailsHeight + 2f), requirements);
                Text.Font = GameFont.Tiny;
                GUI.color = offer.expiresAt - now <= 15000 ? VolunUI.AccentWarn : VolunUI.TextMuted;
                Widgets.Label(new Rect(14f, y + height - 22f, innerWidth - 110f, 20f),
                    "Volunteers.Mission.Left".Translate(TimeLeft(offer.expiresAt, now).Named("TIME")));

                if (def.Playable)
                {
                    Text.Anchor = TextAnchor.MiddleCenter;
                    GUI.color = VolunUI.AccentGold;
                    Text.Font = GameFont.Small;
                    Widgets.Label(new Rect(width - 117f, y + 6f, 104f, 24f),
                        "Volunteers.Mission.Reward".Translate(def.reward.Named("POINTS")));
                    if (VolunUI.DrawActionButton(new Rect(width - 117f, y + height - 45f, 104f, 32f),
                        "Volunteers.Mission.Accept".Translate(), VolunUI.ViewportBg, VolunUI.HeaderBg,
                        accent, accent, valid && offer.expiresAt > now, "Volunteers.Supply.Unavailable".Translate()))
                    {
                        ConfirmSupply(system, offer);
                    }
                }
                else
                {
                    VolunUI.DrawBadge(new Rect(width - 117f, y + (height - 24f) / 2f, 104f, 24f),
                        "Volunteers.HQ.Badge.ComingSoon".Translate(), VolunUI.ViewportBg, VolunUI.BorderMuted, accent);
                }
                Text.Anchor = TextAnchor.UpperLeft;
                y += height + 7f;
            }
        }

        Text.Font = GameFont.Tiny;
        GUI.color = VolunUI.TextSecondary;
        if (pool.Offers.Count == 0)
            DrawNote("Volunteers.HQ.Missions.EmptyNotice".Translate());
        DrawNote("Volunteers.HQ.Missions.Milestones".Translate(
            VolunteerSystemComponent.Tier1Points.Named("RUINS"),
            VolunteerSystemComponent.Tier2Points.Named("FORTRESS")));
        GUI.color = Color.white;
        return y;

        void DrawNote(string text)
        {
            float h = Text.CalcHeight(text, width);
            Widgets.Label(new Rect(0f, y, width, h + 2f), text);
            y += h + 6f;
        }
    }

    private static string TimeLeft(int end, int now) =>
        Mathf.Max(0, end - now).ToStringTicksToPeriod(allowSeconds: true, shortForm: true, canUseDecimals: true);

    private void ConfirmSupply(VolunteerSystemComponent system, VolunteerOffer offer)
    {
        var map = hqBuilding.Map;
        var options = offer.mission.supplies.ConvertAll(option =>
            "Volunteers.Supply.Preview".Translate(VolunteerMissionDef.OptionLabel(option).Named("GOODS"),
                VolunteerStock.Count(map, option.thingDef).Named("HAVE")).ToString());
        string text = "Volunteers.Supply.Confirm".Translate(offer.mission.LabelCap.Named("NAME"),
            map.Parent.LabelCap.Named("BASE"), string.Join("\n", options).Named("GOODS"),
            offer.mission.reward.Named("POINTS"));
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, () =>
        {
            if (hqBuilding.Map != map || !system.MissionPool.TryAccept(offer, hqBuilding, Find.TickManager.TicksGame))
            {
                Messages.Message("Volunteers.Supply.Unavailable".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Messages.Message("Volunteers.Supply.Accepted".Translate(offer.mission.LabelCap.Named("NAME")),
                hqBuilding, MessageTypeDefOf.PositiveEvent, false);
            scrollPosition = Vector2.zero;
        }));
    }

    private static float DrawRecruit(float width, VolunteerSystemComponent system)
    {
        float y = 4f;
        int totalPts = system?.TotalPointsEarned ?? 0;

        // 卡片 1：义勇军士兵招募
        string recruitDesc = "Volunteers.HQ.Recruit.Placeholder".Translate();
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        float recruitTextH = Text.CalcHeight(recruitDesc, width - 32f);
        float recruitCardH = Mathf.Max(82f, 44f + recruitTextH);
        Rect recruitCard = new Rect(0f, y, width, recruitCardH);

        VolunUI.DrawPanel(recruitCard, VolunUI.CardBg, VolunUI.BorderMuted, 1);
        Widgets.DrawBoxSolid(new Rect(recruitCard.x + 1f, recruitCard.y + 1f, 4f, recruitCard.height - 2f), VolunUI.AccentGreen);

        Rect rInner = new Rect(recruitCard.x + 16f, recruitCard.y + 10f, recruitCard.width - 28f, recruitCard.height - 20f);
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(rInner.x, rInner.y, rInner.width - 110f, 24f), "Volunteers.HQ.Recruit.SoldierTitle".Translate());
        VolunUI.DrawBadge(
            new Rect(rInner.xMax - 96f, rInner.y, 96f, 22f),
            "Volunteers.HQ.Badge.ComingSoon".Translate(),
            VolunUI.ViewportBg,
            VolunUI.BorderMuted,
            VolunUI.TextSecondary);
        GUI.color = VolunUI.TextSecondary;
        Widgets.Label(new Rect(rInner.x, rInner.y + 28f, rInner.width, recruitTextH + 4f), recruitDesc);
        y += recruitCardH + 12f;

        // 卡片 2：流放米莉拉联络（含 Q3 里程碑进度条）
        string exiledDesc = "Volunteers.HQ.Recruit.ExiledState".Translate(totalPts.Named("TOTAL"));
        float exiledTextH = Text.CalcHeight(exiledDesc, width - 32f);
        float exiledCardH = Mathf.Max(114f, 76f + exiledTextH);
        Rect exiledCard = new Rect(0f, y, width, exiledCardH);

        VolunUI.DrawPanel(exiledCard, VolunUI.CardBg, VolunUI.BorderMuted, 1);
        Widgets.DrawBoxSolid(new Rect(exiledCard.x + 1f, exiledCard.y + 1f, 4f, exiledCard.height - 2f), VolunUI.AccentGold);

        Rect eInner = new Rect(exiledCard.x + 16f, exiledCard.y + 10f, exiledCard.width - 28f, exiledCard.height - 20f);
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(eInner.x, eInner.y, eInner.width - 110f, 24f), "Volunteers.HQ.Recruit.ExiledTitle".Translate());
        VolunUI.DrawBadge(
            new Rect(eInner.xMax - 96f, eInner.y, 96f, 22f),
            "Volunteers.HQ.Badge.ComingSoon".Translate(),
            VolunUI.ViewportBg,
            VolunUI.BorderMuted,
            VolunUI.TextSecondary);
        GUI.color = VolunUI.TextSecondary;
        Widgets.Label(new Rect(eInner.x, eInner.y + 28f, eInner.width, exiledTextH + 4f), exiledDesc);

        float barY = eInner.y + 34f + exiledTextH;
        string progressText = "Volunteers.HQ.Recruit.ExiledProgress".Translate(
            totalPts.Named("TOTAL"),
            VolunteerSystemComponent.Tier2Points.Named("TARGET"));
        VolunUI.DrawProgressBar(
            new Rect(eInner.x, barY, eInner.width, 20f),
            totalPts / (float)VolunteerSystemComponent.Tier2Points,
            new Color(0.76f, 0.58f, 0.22f, 0.95f),
            progressText);

        y += exiledCardH + 12f;
        GUI.color = Color.white;
        return y;
    }

    private static float DrawOutposts(float width, VolunteerSystemComponent system)
    {
        float y = 4f;
        int count = system?.outposts?.Count ?? 0;

        // 概览条
        Rect summaryRect = new Rect(0f, y, width, 46f);
        VolunUI.DrawPanel(summaryRect, VolunUI.CardBg, VolunUI.BorderMuted, 1);
        Widgets.DrawBoxSolid(new Rect(summaryRect.x + 1f, summaryRect.y + 1f, 4f, summaryRect.height - 2f), VolunUI.AccentCyan);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(summaryRect.x + 16f, summaryRect.y, summaryRect.width - 130f, summaryRect.height), "Volunteers.HQ.Outposts.State".Translate(count.Named("COUNT")));
        VolunUI.DrawBadge(
            new Rect(summaryRect.xMax - 108f, summaryRect.y + 12f, 96f, 22f),
            "Volunteers.HQ.Badge.ComingSoon".Translate(),
            VolunUI.ViewportBg,
            VolunUI.BorderMuted,
            VolunUI.TextSecondary);
        y += 58f;

        // 简报卡
        string desc = "Volunteers.HQ.Outposts.Placeholder".Translate();
        Text.Font = GameFont.Small;
        float textH = Text.CalcHeight(desc, width - 32f);
        float cardH = Mathf.Max(82f, 44f + textH);
        Rect cardRect = new Rect(0f, y, width, cardH);
        VolunUI.DrawPanel(cardRect, VolunUI.CardBgMuted, VolunUI.BorderMuted, 1);

        Rect inner = new Rect(cardRect.x + 16f, cardRect.y + 10f, cardRect.width - 28f, cardRect.height - 20f);
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = VolunUI.TextPrimary;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 24f), "Volunteers.HQ.Outposts.Header".Translate());
        GUI.color = VolunUI.TextSecondary;
        Widgets.Label(new Rect(inner.x, inner.y + 28f, inner.width, textH + 4f), desc);
        y += cardH + 12f;

        GUI.color = Color.white;
        return y;
    }

    private static float DrawTech(float width, VolunteerSystemComponent system)
    {
        float y = 4f;
        int currentPoints = system?.Points ?? 0;

        for (int i = 0; i < BlueprintCatalog.Length; i++)
        {
            BlueprintEntry entry = BlueprintCatalog[i];
            ResearchProjectDef project = entry.ProjectGetter();
            ResearchProjectDef prereq = entry.PrereqGetter();

            bool prereqDone = prereq == null || prereq.IsFinished;
            bool projectDone = project?.IsFinished == true;
            bool canExchange = !projectDone && prereqDone && currentPoints >= entry.Cost;

            string title = entry.TitleKey.Translate(entry.Cost.Named("COST"));
            string desc = entry.DescKey.Translate();
            float infoWidth = width - 16f - 68f - 168f;
            Text.Font = GameFont.Small;
            float descH = Text.CalcHeight(desc, infoWidth);
            float cardH = Mathf.Max(92f, 44f + descH);
            Rect cardRect = new Rect(0f, y, width, cardH);

            Color stripeColor = projectDone
                ? VolunUI.AccentGreen
                : (canExchange ? VolunUI.AccentGold : VolunUI.AccentWarn);
            VolunUI.DrawPanel(cardRect, projectDone ? VolunUI.CardBgMuted : VolunUI.CardBg, canExchange ? VolunUI.AccentGold : VolunUI.BorderMuted, 1);
            Widgets.DrawBoxSolid(new Rect(cardRect.x + 1f, cardRect.y + 1f, 4f, cardRect.height - 2f), stripeColor);

            // 左侧 56x56 图标框
            Rect iconBox = new Rect(cardRect.x + 14f, cardRect.y + (cardH - 56f) * 0.5f, 56f, 56f);
            VolunUI.DrawPanel(iconBox, VolunUI.ViewportBg, VolunUI.BorderMuted, 1);
            Texture2D iconTex = ResolveBlueprintIcon(entry.IconTier);
            if (iconTex != null)
            {
                Widgets.DrawTextureFitted(iconBox.ContractedBy(4f), iconTex, 1f);
            }

            // 中部标题、费用胶囊与自适应描述
            float infoX = iconBox.xMax + 12f;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = projectDone ? VolunUI.AccentGreen : VolunUI.TextPrimary;
            Widgets.Label(new Rect(infoX, cardRect.y + 10f, infoWidth - 88f, 24f), title);

            string statusBadgeText = projectDone
                ? "Volunteers.HQ.Tech.Mastered".Translate()
                : (canExchange ? "Volunteers.HQ.Badge.Ready".Translate() : "Volunteers.HQ.Badge.Cost".Translate(entry.Cost.Named("COST")));
            Color statusBadgeBorder = projectDone ? VolunUI.AccentGreen : (canExchange ? VolunUI.AccentGold : VolunUI.BorderMuted);
            Color statusBadgeTextCol = projectDone ? VolunUI.AccentGreen : (canExchange ? VolunUI.AccentGold : VolunUI.TextSecondary);
            VolunUI.DrawBadge(
                new Rect(infoX + infoWidth - 82f, cardRect.y + 10f, 82f, 22f),
                statusBadgeText,
                VolunUI.ViewportBg,
                statusBadgeBorder,
                statusBadgeTextCol);

            GUI.color = VolunUI.TextSecondary;
            Widgets.Label(new Rect(infoX, cardRect.y + 36f, infoWidth, descH + 4f), desc);

            // 右侧兑换操作按钮
            Rect btnRect = new Rect(cardRect.xMax - 162f, cardRect.y + (cardH - 38f) * 0.5f, 148f, 38f);
            if (projectDone)
            {
                VolunUI.DrawActionButton(
                    btnRect,
                    "Volunteers.HQ.Tech.Mastered".Translate(),
                    VolunUI.ViewportBg,
                    VolunUI.ViewportBg,
                    VolunUI.AccentGreen,
                    VolunUI.AccentGreen,
                    active: false);
            }
            else if (!prereqDone)
            {
                string prereqLabel = prereq.LabelCap.ToString();
                string btnLabel = prereq == VolunDefOf.Volun_Tech_Base
                    ? "Volunteers.HQ.Tech.NeedBase".Translate().ToString()
                    : "Volunteers.HQ.Tech.NeedPrereq".Translate(prereqLabel.Named("PREREQ")).ToString();
                string tip = prereq == VolunDefOf.Volun_Tech_Base
                    ? "Volunteers.HQ.Tech.TipNeedBase".Translate().ToString()
                    : "Volunteers.HQ.Tech.TipNeedPrereq".Translate(prereqLabel.Named("PREREQ")).ToString();

                VolunUI.DrawActionButton(
                    btnRect,
                    btnLabel,
                    VolunUI.ViewportBg,
                    VolunUI.ViewportBg,
                    VolunUI.BorderMuted,
                    VolunUI.TextMuted,
                    active: false,
                    disabledTooltip: tip);
            }
            else if (currentPoints < entry.Cost)
            {
                VolunUI.DrawActionButton(
                    btnRect,
                    "Volunteers.HQ.Tech.NeedPoints".Translate(entry.Cost.Named("COST")),
                    VolunUI.ViewportBg,
                    VolunUI.ViewportBg,
                    VolunUI.AccentWarn,
                    VolunUI.AccentWarn,
                    active: false,
                    disabledTooltip: "Volunteers.HQ.Tech.TipNeedPoints".Translate(
                        entry.Cost.Named("NEED"),
                        currentPoints.Named("CUR")));
            }
            else if (VolunUI.DrawActionButton(
                         btnRect,
                         "Volunteers.HQ.Tech.Exchange".Translate(entry.Cost.Named("COST")),
                         new Color(0.27f, 0.22f, 0.11f, 0.98f),
                         new Color(0.38f, 0.30f, 0.14f, 1f),
                         VolunUI.AccentGold,
                         new Color(1f, 0.95f, 0.80f, 1f),
                         active: true))
            {
                if (system != null && project != null && system.TrySpendPoints(entry.Cost))
                {
                    currentPoints = system.Points;
                    // 买蓝图 = 直接完成该研究（Scrap 系为天文成本，研究桌不可达，唯一完成途径）
                    Find.ResearchManager.FinishProject(project, doCompletionDialog: false, researcher: null, doCompletionLetter: false);
                    SoundDefOf.ResearchStart.PlayOneShotOnCamera();
                    Messages.Message("Volunteers.HQ.Tech.UnlockedMsg".Translate(project.LabelCap), MessageTypeDefOf.PositiveEvent, false);
                }
            }

            y += cardH + 10f;
        }

        y += 4f;
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = VolunUI.TextMuted;
        string footerNote = "Volunteers.HQ.Tech.TreeNote".Translate();
        float footerH = Text.CalcHeight(footerNote, width);
        Widgets.Label(new Rect(0f, y, width, footerH + 4f), footerNote);
        y += footerH + 10f;

        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        return y;
    }

    private static Texture2D ResolveBlueprintIcon(int iconTier)
    {
        return iconTier switch
        {
            2 => VolunTextures.TranscoreStandardIcon ?? VolunTextures.ScrapBlueprintIcon,
            3 => VolunTextures.TranscoreHighIcon ?? VolunTextures.TranscoreStandardIcon ?? VolunTextures.ScrapBlueprintIcon,
            _ => VolunTextures.ScrapBlueprintIcon,
        };
    }

    private static bool IsAnyBlueprintExchangeReady(VolunteerSystemComponent system)
    {
        int currentPoints = system?.Points ?? 0;
        for (int i = 0; i < BlueprintCatalog.Length; i++)
        {
            BlueprintEntry entry = BlueprintCatalog[i];
            ResearchProjectDef project = entry.ProjectGetter();
            ResearchProjectDef prereq = entry.PrereqGetter();
            if (project != null && !project.IsFinished && (prereq == null || prereq.IsFinished) && currentPoints >= entry.Cost)
            {
                return true;
            }
        }
        return false;
    }

    private static int CountMasteredScrapTechs()
    {
        int count = 0;
        if (VolunDefOf.Volun_Tech_Scrap1?.IsFinished == true) count++;
        if (VolunDefOf.Volun_Tech_Scrap2?.IsFinished == true) count++;
        if (VolunDefOf.Volun_Tech_Scrap3?.IsFinished == true) count++;
        if (VolunDefOf.Volun_Tech_Scrap4?.IsFinished == true) count++;
        if (VolunDefOf.Volun_Tech_Scrap5?.IsFinished == true) count++;
        return count;
    }

    private static string TabLabel(Tab tab)
    {
        return tab switch
        {
            Tab.Missions => "Volunteers.HQ.TabMissions".Translate(),
            Tab.Recruit => "Volunteers.HQ.TabRecruit".Translate(),
            Tab.Outposts => "Volunteers.HQ.TabOutposts".Translate(),
            Tab.Tech => "Volunteers.HQ.TabTech".Translate(),
            _ => "?",
        };
    }

    private static string TabHeaderText(Tab tab)
    {
        return tab switch
        {
            Tab.Missions => "Volunteers.HQ.Missions.Header".Translate(),
            Tab.Recruit => "Volunteers.HQ.Recruit.Header".Translate(),
            Tab.Outposts => "Volunteers.HQ.Outposts.Header".Translate(),
            Tab.Tech => "Volunteers.HQ.Tech.Header".Translate(),
            _ => "?",
        };
    }

    private static Color TabAccentColor(Tab tab)
    {
        return tab switch
        {
            Tab.Missions => VolunUI.AccentCyan,
            Tab.Recruit => VolunUI.AccentGreen,
            Tab.Outposts => VolunUI.AccentCyan,
            Tab.Tech => VolunUI.AccentGold,
            _ => VolunUI.AccentGold,
        };
    }

    private static string TabHeaderBadge(Tab tab, VolunteerSystemComponent system)
    {
        return tab switch
        {
            Tab.Missions => "Volunteers.HQ.Missions.PoolState".Translate(
                (system?.MissionPool.Offers.Count ?? 0).Named("COUNT"), (system?.MissionPool.Capacity ?? 0).Named("CAP")),
            Tab.Recruit => "Volunteers.HQ.Badge.ComingSoon".Translate(),
            Tab.Outposts => "Volunteers.HQ.Outposts.State".Translate((system?.outposts?.Count ?? 0).Named("COUNT")),
            Tab.Tech => "Volunteers.HQ.Tech.State".Translate(CountMasteredScrapTechs().Named("COUNT")),
            _ => "",
        };
    }
}
