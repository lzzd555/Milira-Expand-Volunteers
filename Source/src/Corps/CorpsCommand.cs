using System.Collections.Generic;
using Verse;

namespace MiliraVolunteers;

// 在存档里只保存长期指令的稳定 ID。译名、每轮耗时和产物由同一张表提供。
internal sealed record CorpsOrder(string Id, int Chapter, int Days, string DefName, int Amount)
{
    internal static readonly CorpsOrder[] Orders =
    {
        new("Gather", 1, 3, "Steel", 100),
        new("Salvage", 1, 3, "ComponentIndustrial", 6),
        new("Provisions", 1, 3, "MealSurvivalPack", 20),
        new("Medicine", 1, 3, "MedicineIndustrial", 10),
        new("Manufacture", 2, 5, "ComponentSpacer", 2),
        new("Mining", 2, 5, "Plasteel", 40),
        new("Convoy", 3, 5, "Milira_SplendidSteel", 100),
        new("Depot", 3, 5, "Milira_SunPlateSteel", 20),
        new("Crystal", 3, 7, "Milira_SolarCrystal", 20),
        new("Armory", 3, 10, null, 1)
    };

    internal int Duration(bool logistics) => Days * (logistics ? 54000 : 60000);
    internal string Label => ("Volun.Corps." + Id).Translate();
    internal ThingDef Product => DefName == null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(DefName);
    internal string Reward => DefName == null ? "Volun.Corps.Gear".Translate().ToString()
        : (Product?.LabelCap.ToString() ?? DefName) + " ×" + Amount;
}

internal sealed class GuerrillaCorps : IExposable, IRenameable
{
    private int number;
    private string name;
    internal CorpsOrder Order;
    internal int Started;
    internal Dictionary<ThingDef, int> Stock = new();

    public GuerrillaCorps() { }
    internal GuerrillaCorps(int number, CorpsOrder order, int now)
    {
        this.number = number;
        Order = order;
        Started = now;
    }

    public string BaseLabel => "Volun.Corps.DefaultName".Translate(number.Named("NUMBER"));
    public string InspectLabel => RenamableLabel;
    public string RenamableLabel
    {
        get => name ?? BaseLabel;
        set => name = value.Trim();
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref number, "number");
        Scribe_Values.Look(ref name, "name");
        Scribe_Values.Look(ref Started, "started");
        string id = Order?.Id;
        Scribe_Values.Look(ref id, "order");
        Scribe_Collections.Look(ref Stock, "stock", LookMode.Def, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            Order = System.Array.Find(CorpsOrder.Orders, o => o.Id == id);
            Stock ??= new();
        }
    }

    internal void Accrue(int now, bool logistics)
    {
        if (Order == null) return;
        int period = Order.Duration(logistics);
        int cycles = (now - Started) / period;
        if (cycles <= 0) return;
        if (Order.DefName != null)
        {
            var def = Order.Product;
            if (def == null) return;
            Stock[def] = Stock.GetValueOrDefault(def) + cycles * Order.Amount;
            Started += cycles * period;
            return;
        }
        // 军械在每轮完成时抽取并保存，领取失败、改派或重载不会重抽。
        for (int i = 0; i < cycles; i++)
        {
            var gear = SupplyCatalog.RandomMiliraGear();
            if (gear == null) return;
            Stock[gear] = Stock.GetValueOrDefault(gear) + 1;
            Started += period;
        }
    }
}

public sealed partial class CorpsCommand : IExposable
{
    internal const int Cost = 200;
    private List<GuerrillaCorps> corps = new();
    private bool logistics;
    // 缓存下次最早交货时刻，读档后在首 tick 重算。
    private long nextSettlement;
    public int Count => corps.Count;

    public void ExposeData()
    {
        Scribe_Collections.Look(ref corps, "units", LookMode.Deep);
        Scribe_Values.Look(ref logistics, "logistics");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            corps ??= new();
            corps.RemoveAll(c => c == null);
        }
    }

    public void Tick(int now, int chapter)
    {
        // 章节控制新指令的可选范围，已接受的指令执行至玩家改派。
        if (now < nextSettlement) return;
        nextSettlement = long.MaxValue;
        foreach (var unit in corps)
        {
            unit.Accrue(now, logistics);
            Schedule(unit, now);
        }
    }

    private void Schedule(GuerrillaCorps unit, int now)
    {
        if (unit.Order == null) return;
        long due = (long)unit.Started + unit.Order.Duration(logistics);
        // 缺失产物时暂缓重试，避免每 tick 反复扫描。
        if (due <= now) due = now + 2500L;
        if (due < nextSettlement) nextSettlement = due;
    }

    public void SetLogistics(int now)
    {
        if (logistics) return;
        // 先结算旧周期，按已完成的比例换算当前进度，不追发历史物资。
        foreach (var unit in corps)
        {
            unit.Accrue(now, false);
            unit.Started = now - (int)((now - unit.Started) * 9L / 10);
        }
        logistics = true;
        nextSettlement = 0;
    }

    internal bool Assign(VolunteerSystemComponent system, CorpsOrder order, List<GuerrillaCorps> targets, int now)
    {
        if (order == null || order.Chapter > system.MissionChapter ||
            (order.DefName != null && order.Product == null)) return false;
        if (targets == null)
        {
            if (!system.TrySpendPoints(Cost)) return false;
            var unit = new GuerrillaCorps(Count + 1, order, now);
            corps.Add(unit);
            Schedule(unit, now);
            return true;
        }
        foreach (var unit in targets)
        {
            if (unit.Order == order) continue;
            unit.Accrue(now, logistics);
            unit.Order = order;
            unit.Started = now;
            Schedule(unit, now);
        }
        return true;
    }

    internal bool Collect(Thing hq, GuerrillaCorps single, int now)
    {
        if (single != null)
        {
            single.Accrue(now, logistics);
            if (!SupplyDelivery.TryDrop(hq, single.Stock)) return false;
            single.Stock.Clear();
            return true;
        }
        var goods = new Dictionary<ThingDef, int>();
        foreach (var unit in corps)
        {
            unit.Accrue(now, logistics);
            foreach (var (def, count) in unit.Stock)
            {
                int previous = goods.GetValueOrDefault(def);
                if (count > int.MaxValue - previous) return false;
                goods[def] = previous + count;
            }
        }
        if (!SupplyDelivery.TryDrop(hq, goods)) return false;
        foreach (var unit in corps) unit.Stock.Clear();
        return true;
    }
}
