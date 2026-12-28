using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

internal enum SupplyGroup { Cores, Kits, Parts, Field, Milira, Upgrades }
internal enum MilitaryUpgrade { None, Logistics, Medicine, Weapons, Armor, Response, Orbital, Elite }

internal sealed class MilitaryUpgrades : IExposable
{
    private List<MilitaryUpgrade> purchased = new();

    public MilitaryUpgrades() { }

    public void ExposeData()
    {
        Scribe_Collections.Look(ref purchased, "purchased", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit) purchased ??= new();
    }

    internal bool Has(MilitaryUpgrade upgrade) => purchased.Contains(upgrade);

    internal void Apply(MilitaryUpgrade upgrade, CorpsCommand corps)
    {
        if (upgrade == MilitaryUpgrade.None || Has(upgrade)) return;
        if (upgrade == MilitaryUpgrade.Logistics) corps.SetLogistics(GenTicks.TicksGame);
        purchased.Add(upgrade);
    }
}

internal sealed class SupplyOffer
{
    internal readonly SupplyGroup Group;
    internal readonly int Price;
    internal readonly int Chapter;
    internal readonly ResearchProjectDef Research;
    internal readonly MilitaryUpgrade Upgrade;
    internal readonly ThingDef[] Items;
    internal readonly int Units;
    internal readonly PawnKindDef Model;
    internal bool Permanent => Upgrade != MilitaryUpgrade.None;
    internal bool Available => Permanent || (Items.Length > 0 && Array.TrueForAll(Items, def => def != null));
    internal string Title => Permanent ? ("Volun.Store." + Upgrade).Translate().ToString()
        : Model != null ? "Volun.Store.Kit".Translate(Model.LabelCap.Named("NAME")).ToString()
        : (Items[0]?.LabelCap.ToString() ?? "?") + (Units > 1 ? " ×" + Units : "");

    internal SupplyOffer(SupplyGroup group, int price, int chapter, ResearchProjectDef research,
        ThingDef[] items, int units = 1, PawnKindDef model = null, MilitaryUpgrade upgrade = MilitaryUpgrade.None)
    {
        Group = group;
        Price = price;
        Chapter = chapter;
        Research = research;
        Upgrade = upgrade;
        Items = items;
        Model = model;
        Units = units;
    }

    internal bool Unlocked(VolunteerSystemComponent system) =>
        Available && system.MissionChapter >= Chapter && (Research == null || Research.IsFinished)
        && (Upgrade != MilitaryUpgrade.Orbital || system.OrbitalSupportUnlocked)
        && (!Permanent || !system.Upgrades.Has(Upgrade));

    internal bool TryOrder(VolunteerSystemComponent system, Thing hq, int quantity)
    {
        // 确认窗口打开后余额、购买记录或所在地图都可能变化。
        if (system == null || !QuestPart_VolunSupply.ValidHQ(hq) || !Unlocked(system)
            || quantity < 1 || quantity > system.Points / Price || (Permanent && quantity != 1))
            return false;

        int cost = Price * quantity;
        if (Permanent)
        {
            if (!system.TrySpendPoints(cost)) return false;
            system.Upgrades.Apply(Upgrade, system.Corps);
            Messages.Message("Volun.Store.Installed".Translate(Title.Named("NAME")), hq,
                MessageTypeDefOf.PositiveEvent, false);
            return true;
        }

        var goods = new Dictionary<ThingDef, int>();
        foreach (var def in Items) goods.Add(def, checked(Units * quantity));
        if (!SupplyDelivery.TryDrop(hq, goods)) return false;
        return system.TrySpendPoints(cost);
    }
}

internal static class SupplyCatalog
{
    private static readonly (string def, int price)[] MiliraGear =
    {
        ("Milira_HandRailGun", 150), ("Milira_MagneticRailRifle", 300),
        ("Milira_ValkyrHelmet", 200), ("Milira_ValkyrArmor", 400),
        ("Milira_ArtemisHelmet", 250), ("Milira_ArtemisArmor", 400)
    };

    internal static ThingDef RandomMiliraGear() =>
        DefDatabase<ThingDef>.GetNamed(MiliraGear.RandomElement().def);

    // 名单在 Def 加载和语言注入之后按窗口创建，与军团战利品共用原模组装备池。
    internal static List<SupplyOffer> Build()
    {
        var list = new List<SupplyOffer>();
        var parts = new HashSet<ThingDef>();
        var tech1 = VolunDefOf.Volun_Tech_Scrap1;
        var tech2 = VolunDefOf.Volun_Tech_Scrap2;
        var tech3 = VolunDefOf.Volun_Tech_Scrap3;
        void Item(SupplyGroup group, string name, int price, int chapter = 1, int units = 1,
            ResearchProjectDef tech = null) => list.Add(new SupplyOffer(group, price, chapter, tech,
                new[] { DefDatabase<ThingDef>.GetNamed(name) }, units));

        void Kit(string model, ResearchProjectDef research, int price, string weapon, int weaponPrice,
            params int[] armorPrices)
        {
            var kind = DefDatabase<PawnKindDef>.GetNamed("Volun_Scrap_" + model);
            var gun = DefDatabase<ThingDef>.GetNamed("Volun_Weapon_Scrap" + weapon);
            // 仅收录本模组的固定护具，避免其他模组为机型附加的物品被意外售出。
            var kit = new List<ThingDef> { gun };
            kit.AddRange(kind.apparelRequired.Where(a => a.defName.StartsWith("Volun_Scrap_", StringComparison.Ordinal)));
            list.Add(new SupplyOffer(SupplyGroup.Kits, price, 1, research, kit.ToArray(), model: kind));
            for (int i = 0; i < kit.Count; i++)
            {
                ThingDef def = kit[i];
                if (!parts.Add(def)) continue;
                int cost = i == 0 ? weaponPrice : armorPrices[Math.Min(i, armorPrices.Length) - 1];
                list.Add(new SupplyOffer(SupplyGroup.Parts, cost, 1, research, new[] { def }));
            }
        }

        Item(SupplyGroup.Cores, "Volun_Transcore_Basic", 15, tech: tech1);
        Item(SupplyGroup.Cores, "Volun_Transcore_Standard", 35, tech: tech2);
        Item(SupplyGroup.Cores, "Volun_Transcore_High", 75, tech: tech3);
        Kit("I", tech1, 30, "Rifle", 20, 15);
        Kit("II", tech1, 50, "ArcCarbine", 25, 20, 10);
        Kit("Grappler", tech2, 75, "HarpoonGun", 35, 30, 15);
        Kit("Netcaster", tech2, 75, "HarpoonGun", 35, 30, 15);
        Kit("Bodyguard", tech3, 90, "GuardBaton", 25, 30, 15, 30);
        Kit("Deathstroke", tech3, 120, "DeathBlade", 55, 50, 25);
        Kit("Sapper", VolunDefOf.Volun_Tech_Scrap4, 120, "GrenadeLauncher", 55, 50, 25);
        Kit("Cuirassier", VolunDefOf.Volun_Tech_Scrap5, 150, "ChargeLance", 70, 60, 30);
        Item(SupplyGroup.Parts, "Volun_ScrapWingPack", 50, tech: tech1);
        Item(SupplyGroup.Field, "Volun_FieldFirstAid", 30);
        Item(SupplyGroup.Field, "Volun_FieldRepair", 50);
        Item(SupplyGroup.Field, "Volun_FieldCover", 50);
        Item(SupplyGroup.Field, "Volun_FieldTurret", 80, 2);
        Item(SupplyGroup.Field, "Volun_FieldEMP", 80, 2);
        Item(SupplyGroup.Field, "Volun_FieldEvacuation", 150, 2);
        Item(SupplyGroup.Field, "Volun_FieldBarrage", 200, 2);
        Item(SupplyGroup.Milira, "Milira_SolarCrystal", 80, 3, 20);
        Item(SupplyGroup.Milira, "Milira_SunPlateSteel", 80, 3, 30);
        foreach (var (def, price) in MiliraGear) Item(SupplyGroup.Milira, def, price, 3);
        Item(SupplyGroup.Milira, "Milira_ArtificialWing", 300, 3);
        Item(SupplyGroup.Milira, "Milira_BionicWing", 600, 3);
        Item(SupplyGroup.Milira, "Milira_StarshipBattery", 500, 3);
        Item(SupplyGroup.Milira, "Milira_FurnaceCoreModel", 1000, 3);

        void Upgrade(MilitaryUpgrade upgrade, int price, int chapter) => list.Add(
            new SupplyOffer(SupplyGroup.Upgrades, price, chapter, null, Array.Empty<ThingDef>(), upgrade: upgrade));
        Upgrade(MilitaryUpgrade.Logistics, 500, 1);
        Upgrade(MilitaryUpgrade.Medicine, 500, 1);
        Upgrade(MilitaryUpgrade.Weapons, 800, 2);
        Upgrade(MilitaryUpgrade.Armor, 1000, 2);
        Upgrade(MilitaryUpgrade.Response, 1000, 2);
        Upgrade(MilitaryUpgrade.Orbital, 1500, 1);
        Upgrade(MilitaryUpgrade.Elite, 2000, 3);
        return list;
    }
}
