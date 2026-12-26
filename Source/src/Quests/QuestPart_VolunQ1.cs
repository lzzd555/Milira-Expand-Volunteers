using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace MiliraVolunteers;

/// <summary>接头与清敌各只记一次，先清敌也要等救援队走到扳手身边。</summary>
public class QuestPart_VolunQ1 : QuestPart
{
    public string inSignal;
    public Site site;
    private bool finished;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site?.Spawned == true) yield return site;
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag != inSignal || finished || quest.State != QuestState.Ongoing) return;
        var story = VolunteersStoryComponent.GetOrCreate();
        if (story == null || story.GetFlag(StoryFlags.Q1Stage) != 2) return;
        bool first = story.GetFlag(StoryFlags.Q1Cleared) == 0;
        story.SetFlag(StoryFlags.Q1Cleared, 1);
        if (story.GetFlag(StoryFlags.Q1Contacted) != 0)
            FinishRescue(story, RescueOutcome.Held);
        else if (first && story.GetFlag(StoryFlags.Q1SpeakerId) == 0
            && story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var otto)
            && Q1Rescue.CanSpeak(otto) && otto.Map == site?.Map)
            Messages.Message("Volunteers.Q1.AwaitContact".Translate(), otto, MessageTypeDefOf.NeutralEvent);
    }

    internal void Contact(Pawn actor)
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        if (finished || quest.State != QuestState.Ongoing || site?.Map == null || actor == null || actor.Map != site.Map
            || story == null || story.GetFlag(StoryFlags.Q1Contacted) != 0)
        {
            if (Prefs.DevMode)
                Log.Warning($"[MiliraVolunteers] Q1 Contact ignored: finished={finished}, state={quest?.State}, "
                    + $"sameMap={actor?.Map == site?.Map}, contacted={story?.GetFlag(StoryFlags.Q1Contacted)}");
            return;
        }
        story.SetFlag(StoryFlags.Q1SpeakerId, actor.thingIDNumber);
        CheckContact(story, actor);
    }

    internal void CheckContact(VolunteersStoryComponent story, Pawn directActor = null)
    {
        if (finished || quest.State != QuestState.Ongoing || site?.Map == null) return;
        int speakerId = story.GetFlag(StoryFlags.Q1SpeakerId);
        bool cleared = story.GetFlag(StoryFlags.Q1Cleared) != 0;
        if (!cleared && speakerId == 0) return;
        story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out var vera);
        story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var otto);
        // 目标被带离营地、阵亡或失去意识时沿用电台简报。仍在地图上被背负的伤员可先放下交谈。
        if (cleared && (!Q1Rescue.CanSpeak(otto) || otto.MapHeld != site.Map))
        {
            Join(story, vera, otto, cleared: true);
            return;
        }
        bool blocked = directActor != null ? Dialog_VolunteerDialogue.AnyDialogueOpen : Dialog_VolunteerDialogue.Busy;
        if (speakerId == 0 || blocked)
        {
            if (directActor != null && Prefs.DevMode)
                Log.Warning($"[MiliraVolunteers] Q1 CheckContact blocked: speakerId={speakerId}, anyDialogueOpen={Dialog_VolunteerDialogue.AnyDialogueOpen}, busy={Dialog_VolunteerDialogue.Busy}");
            return;
        }

        var actor = directActor ?? Q1Rescue.Speaker(story);
        bool close = actor != null && otto != null && (actor.CanReachImmediate(otto, PathEndMode.Touch)
            || actor.Position.InHorDistOf(otto.Position, 2.5f));
        if (actor?.Spawned != true || actor.Map != site.Map || !actor.IsColonistPlayerControlled
            || otto?.Spawned != true || otto.Map != site.Map || !Q1Rescue.CanSpeak(otto) || !close)
        {
            if (directActor != null && Prefs.DevMode)
                Log.Warning($"[MiliraVolunteers] Q1 CheckContact invalid actor/otto: actor={actor?.LabelShortCap}, otto={otto?.LabelShortCap}, close={close}");
            story.SetFlag(StoryFlags.Q1SpeakerId, 0);
            return;
        }

        // 原版 Site 按间隔发清敌信号。最后一枪到信号之间接头也要走清场开头。
        if (cleared || !GenHostility.AnyHostileActiveThreatToPlayer(site.Map, countDormantPawnsAsHostile: true, canBeFogged: true))
        {
            story.SetFlag(StoryFlags.Q1Cleared, 1);
            Join(story, vera, otto, cleared: true);
            return;
        }

        bool escort = story.TryGetRegisteredNpc(Q1Guard.ScrapTag, out var mech)
            && !mech.Dead && mech.MapHeld == site.Map;
        var first = VolunteerConversations.Contact(Q1Rescue.CanSpeak(vera) && vera.MapHeld == site.Map, escort);
        Find.WindowStack.Add(new Dialog_VolunteerDialogue("Volunteers.Q1.ContactTitle".Translate(), first,
            voice => voice switch { DialogueVoice.Player => actor, DialogueVoice.Vera => vera, _ => otto },
            window =>
            {
                window.Close();
                Join(story, vera, otto, cleared: false);
            }));
    }

    private void Join(VolunteersStoryComponent story, Pawn vera, Pawn otto, bool cleared)
    {
        if (finished || quest.State != QuestState.Ongoing || story.GetFlag(StoryFlags.Q1Contacted) != 0) return;
        if (vera is { Dead: false } || otto is { Dead: false })
            Q1Guard.Recruit(story, vera, otto);
        story.SetFlag(StoryFlags.Q1Contacted, 1);
        if (cleared)
            FinishRescue(story, RescueOutcome.ClearedBeforeContact);
        // 一帧中开始交谈后，Site 仍可能刚好发出唯一一次清敌信号。
        else if (story.GetFlag(StoryFlags.Q1Cleared) != 0)
            FinishRescue(story, RescueOutcome.Held);
        else
            Messages.Message((vera == null || vera.Dead ? "Volunteers.Q1.JoinedSolo" : "Volunteers.Q1.Joined").Translate(),
                otto, MessageTypeDefOf.PositiveEvent);
    }

    internal void FinishRescue(VolunteersStoryComponent story, RescueOutcome outcome)
    {
        if (finished || quest.State != QuestState.Ongoing || story.GetFlag(StoryFlags.Q1Contacted) == 0) return;
        finished = true;
        story.SetFlag(StoryFlags.Q1Stage, 3);
        story.SetFlag(StoryFlags.Q1Outcome, (int)outcome);
        var camp = site;
        bool survived = (story.TryGetRegisteredNpc(NpcIdentity.ResearcherTag, out var otto) && !otto.Dead)
            || (story.TryGetRegisteredNpc(NpcIdentity.GunnerTag, out var vera) && !vera.Dead);
        quest.End(survived ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
        // 最后一个队员离图后才会组成远行队，营地可能已卸图。
        if (camp?.Spawned == true && !camp.HasMap) camp.Destroy();
        Q1Finale.TryShow(story);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        site = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_References.Look(ref site, "site");
        Scribe_Values.Look(ref finished, "finished");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && quest?.State == QuestState.Ongoing)
            quest.description = "Volunteers.Q1.QuestDesc".Translate();
    }
}
