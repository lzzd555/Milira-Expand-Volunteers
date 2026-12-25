using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>保留原件引用。掉落、拾取或更换携带者均不会创建新件。</summary>
internal sealed class TransitDocument : IExposable
{
    private enum State { Pending, Delivered, Escaped, Destroyed }
    private State state;
    private Pawn carrier;
    private Thing item;
    private string tag;
    private bool onGround;

    public TransitDocument() { }

    internal TransitDocument(Pawn carrier, Thing item, string tag)
    {
        this.carrier = carrier;
        this.item = item;
        this.tag = tag;
        QuestUtility.AddQuestTag(carrier, tag);
        QuestUtility.AddQuestTag(item, tag);
    }

    internal bool Delivered => state == State.Delivered;
    internal bool Lost => state is State.Escaped or State.Destroyed;
    internal bool Escaped => state == State.Escaped;
    internal bool Reserved(Pawn p) => state == State.Pending && p == carrier;
    internal Thing Target => state == State.Pending ? item?.SpawnedParentOrMe : null;

    internal string Status
    {
        get
        {
            if (state != State.Pending) return ("Volun.Manifest." + state).Translate();
            if (item?.ParentHolder is Pawn_InventoryTracker holder)
                return "Volun.Manifest.Held".Translate(holder.pawn.LabelShortCap.Named("HOLDER"));
            return (item?.Spawned == true ? "Volun.Manifest.Dropped" : "Volun.Manifest.Transferring").Translate();
        }
    }

    internal void Signal(string signal)
    {
        if (state != State.Pending) return;
        // 同一 tick 内拾取再倒地时，两次轮询看到的都可能是地面物品。
        if (signal == tag + ".Spawned" && item?.Spawned == true)
            onGround = false;
        else if (signal == tag + ".Destroyed" && item?.Destroyed == true)
            state = State.Destroyed;
        else if (signal == tag + ".LeftMap" && carrier != null && !carrier.teleporting
            && carrier.IsWorldPawn() && !carrier.Dead && carrier.Faction != Faction.OfPlayer
            && item?.ParentHolder is Pawn_InventoryTracker owner && owner.pawn == carrier
            && item.GetCaravan()?.IsPlayerControlled != true)
            state = State.Escaped;
    }

    internal void Observe(Map map)
    {
        if (state != State.Pending || item == null) return;
        if (item.Destroyed)
        {
            state = State.Destroyed;
            return;
        }
        // 重组队伍会先搬动物品、再创建远行队、最后销图。只认队伍已接管的原件。
        if (item.SpawnedParentOrMe == null && item.MapHeld == null && item.GetCaravan() is { Spawned: true, IsPlayerControlled: true })
        {
            state = State.Delivered;
            item.Destroy(DestroyMode.QuestLogic);
            item = null;
            return;
        }
        // 原版优先处理掉落。若角色在床上或死亡后物品仍留在遗体里，释放同一件物品。
        if (item.ParentHolder is Pawn_InventoryTracker holder && (holder.pawn.Downed || holder.pawn.Dead)
            && holder.pawn.MapHeld == map && holder.pawn.PositionHeld.InBounds(map))
            holder.innerContainer.TryDrop(item, holder.pawn.PositionHeld, map, ThingPlaceMode.Near, out _);
        if (item.Spawned && !onGround) item.SetForbidden(false, warnOnFail: false);
        onGround = item.Spawned;
    }

    internal void Release()
    {
        // 保留历史任务的交付结果，任务关闭不清除仍在战场上的物品和参战者。
        carrier = null;
        item = null;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref state, "state");
        Scribe_Values.Look(ref tag, "tag");
        Scribe_Values.Look(ref onGround, "onGround");
        Scribe_References.Look(ref carrier, "carrier");
        Scribe_References.Look(ref item, "document");
    }
}
