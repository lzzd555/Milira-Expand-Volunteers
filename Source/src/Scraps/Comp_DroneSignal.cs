using RimWorld;
using Verse;

namespace MiliraVolunteers;

// 计时保存在无人机自身，携带者换装不会把干扰转移给新装备。
public sealed class Comp_DroneSignal : ThingComp
{
    private int disruptedUntil;
    private int immuneUntil;

    public bool CanDisrupt => Find.TickManager.TicksGame >= immuneUntil;
    public bool Disrupted => Find.TickManager.TicksGame < disruptedUntil;

    public void Disrupt(Pawn caster, int durationTicks, int immunityTicks)
    {
        if (!CanDisrupt)
        {
            return;
        }

        disruptedUntil = Find.TickManager.TicksGame + durationTicks;
        immuneUntil = disruptedUntil + immunityTicks;
        if (parent is Pawn unit)
        {
            unit.stances.stunner.StunFor(durationTicks, caster, addBattleLog: false);
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref disruptedUntil, "volunDisruptedUntil", 0);
        Scribe_Values.Look(ref immuneUntil, "volunImmuneUntil", 0);
    }

    public override string CompInspectStringExtra()
    {
        if (CanDisrupt)
        {
            return null;
        }
        int ticks = (Disrupted ? disruptedUntil : immuneUntil) - Find.TickManager.TicksGame;
        string key = Disrupted ? "Volunteers.Scrap.SignalDisrupted" : "Volunteers.Scrap.SignalImmune";
        return key.Translate(ticks.ToStringSecondsFromTicks("F1"));
    }
}
