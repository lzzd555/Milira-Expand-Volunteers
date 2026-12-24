using System;
using System.Collections.Generic;
using static MiliraVolunteers.DialogueVoice;

namespace MiliraVolunteers;

internal enum DialogueVoice { Narrator, Radio, Vera, Otto, Matins, Player }
internal enum RescueOutcome { Held = 0, Evacuated = 1, ClearedBeforeContact = 2 }

// 连续台词沿 Next 前进，选项只在玩家点击时生效。无后继的回复或末句由任务收尾。
internal sealed record DialogueReply(string Key, DialogueLine Next = null, Action OnSelect = null);
internal sealed record DialogueLine(DialogueVoice Voice, string Key, params DialogueReply[] Replies)
{
    internal DialogueLine Next { get; }

    internal DialogueLine(DialogueVoice voice, string key, DialogueLine next)
        : this(voice, key, Array.Empty<DialogueReply>()) => Next = next;
}

internal static class VolunteerConversations
{
    private sealed record Topic(string Label, string Question, DialogueVoice Speaker, string Answer);

    // 每个话题可问一次，任意顺序或直接推进。只在打开窗口时构造，回看不会重放动作。
    private static DialogueLine Topics(DialogueVoice speaker, string text, DialogueReply proceed,
        Topic first = null, Topic second = null)
    {
        var replies = new List<DialogueReply>(3);
        if (first != null) Add(first, second);
        if (second != null) Add(second, first);
        replies.Add(proceed);
        return new DialogueLine(speaker, text, replies.ToArray());

        void Add(Topic topic, Topic remaining)
        {
            var answer = Topics(topic.Speaker, topic.Answer, proceed, remaining);
            replies.Add(new DialogueReply(topic.Label, new DialogueLine(Player, topic.Question, answer)));
        }
    }

    internal static DialogueLine Contact(bool canAskVera, bool hasEscort)
    {
        bool fullTeam = canAskVera && hasEscort;
        var order = new DialogueLine(Player, fullTeam ? "Order" : "OrderAlone",
            new DialogueLine(Otto, fullTeam ? "Agree" : "AgreeAlone", new DialogueReply("Join")));
        return Topics(Otto, canAskVera ? "Hail" : "HailBrief", new DialogueReply("TakeCommand", order),
            canAskVera ? new Topic("CheckWound", "Injury", Vera, "AnswerWound") : null,
            hasEscort ? new Topic("AskMech", "Mech", Otto, "AnswerMech") : null);
    }

    internal static DialogueLine Rescue(RescueOutcome outcome, bool radio, bool plansTaken, Action deliver,
        bool hasEscort = true)
    {
        var appoint = new DialogueReply("ChooseGeneral");
        var command = radio ? new DialogueLine(Radio, "RadioCommand", appoint)
            : Topics(Vera, "Command", appoint, new Topic("AskTrust", "Trust", Vera, "Reason"),
                new Topic("AskDuties", "Duties", Otto, "Explain"));
        if (plansTaken) return command;

        var take = new DialogueReply("TakePlans", radio ? command : new DialogueLine(Player, "Accept", command), deliver);
        if (radio) return new DialogueLine(Radio, "RadioThanks", new DialogueLine(Radio, "RadioPlans", take));

        var offer = Topics(Otto, "Offer", take, new Topic("AskBook", "Book", Otto, "Source"),
            new Topic("AskPursuit", "Pursuit", Vera, "Letter"));
        var common = new DialogueLine(Otto, "Problem", offer);
        return outcome switch
        {
            RescueOutcome.ClearedBeforeContact => new DialogueLine(Otto, hasEscort ? "Early" : "EarlyAlone",
                new DialogueLine(Player, "EarlyAnswer", common)),
            RescueOutcome.Evacuated => new DialogueLine(Vera, "Evac", new DialogueLine(Player, "EvacAnswer", common)),
            _ => new DialogueLine(Vera, "Held", new DialogueLine(Player, "HeldAnswer", common))
        };
    }

    internal static DialogueLine Awakening(bool readScore)
    {
        var rest = new DialogueReply("Rest", new DialogueLine(Player, "Relax"));
        var hand = new DialogueReply("OfferHand", new DialogueLine(Player, "GiveHand",
            new DialogueLine(Matins, "Hand", rest)));
        var church = new DialogueReply("AskChurch", new DialogueLine(Player, "Church",
            new DialogueLine(Narrator, "Sleeve", new DialogueLine(Matins, "Silence",
                new DialogueReply("NoRush", new DialogueLine(Player, "Reassure")), hand))));
        var intro = readScore
            ? new DialogueLine(Matins, "Introduction",
                new DialogueReply("ShowScore", new DialogueLine(Player, "Song",
                    new DialogueLine(Matins, "Lullaby", hand, church, rest))), hand, church, rest)
            : new DialogueLine(Matins, "Introduction", hand, church, rest);
        return new DialogueLine(Narrator, "MedicineBag", new DialogueLine(Matins, "Injured", intro));
    }
}
