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
    internal DialogueVoice? Portrait { get; init; }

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
        var orderKey = (canAskVera, hasEscort) switch
        {
            (true, true) => "Order",
            (true, false) => "OrderNoMech",
            (false, true) => "OrderBriefMech",
            (false, false) => "OrderBriefSolo"
        };
        var agree = new DialogueLine(Otto, hasEscort ? "Agree" : "AgreeAlone", new DialogueReply("Join"));
        var take = new DialogueReply("TakeCommand", new DialogueLine(Player, orderKey, agree));
        if (!canAskVera)
            return new DialogueLine(Otto, hasEscort ? "HailBriefMech" : "HailBrief", take);

        var ottoFollow = new DialogueLine(Otto, hasEscort ? "OttoEscort" : "OttoSolo", take);
        var vera = new DialogueLine(Vera, hasEscort ? "VeraWoundMech" : "VeraWoundSolo", ottoFollow);
        return new DialogueLine(Otto, "Hail", vera);
    }

    internal static DialogueLine Rescue(RescueOutcome outcome, bool radio, bool plansTaken, Action deliver,
        bool hasEscort = true)
    {
        var appoint = new DialogueReply("ChooseGeneral");
        var command = radio ? new DialogueLine(Radio, "RadioCommand", appoint)
            : Topics(Vera, "Command", appoint,
                new Topic("AskTrust", "Trust", Vera, "Reason"),
                new Topic("AskDuties", "Duties", Otto, "Explain"));
        if (plansTaken) return command;

        var take = new DialogueReply("TakePlans", radio ? command : new DialogueLine(Player, "Accept", command), deliver);
        if (radio) return new DialogueLine(Radio, "RadioThanks", new DialogueLine(Radio, "RadioPlans", take));

        var offer = Topics(Otto, "Offer", take,
            new Topic("AskBook", "Book", Otto, "Source"),
            new Topic("AskPursuit", "Pursuit", Vera, "Letter"));
        var common = new DialogueLine(Otto, "Problem", offer);
        return outcome switch
        {
            RescueOutcome.ClearedBeforeContact => new DialogueLine(Otto, "Early",
                new DialogueLine(Vera, hasEscort ? "EarlyVera" : "EarlyVeraAlone",
                    new DialogueLine(Player, "EarlyAnswer", common))),
            RescueOutcome.Evacuated => new DialogueLine(Vera, "Evac",
                new DialogueLine(Otto, "EvacOtto",
                    new DialogueLine(Vera, "EvacVera",
                        new DialogueLine(Player, "EvacAnswer", common)))),
            _ => new DialogueLine(Vera, "Held",
                new DialogueLine(Otto, "HeldOtto",
                    new DialogueLine(Vera, "HeldVera",
                        new DialogueLine(Player, "HeldAnswer", common))))
        };
    }

    internal static DialogueLine Awakening(bool readScore)
    {
        var restAfterHand = new DialogueReply("RestAfterHand", new DialogueLine(Player, "Relax"));
        var rest = new DialogueReply("Rest", new DialogueLine(Player, "RelaxDirect"));
        var hand = new DialogueReply("OfferHand", new DialogueLine(Player, "GiveHand",
            new DialogueLine(Matins, "Hand", restAfterHand)));
        var handFromPanic = new DialogueReply("OfferHandPanic", new DialogueLine(Player, "GiveHand",
            new DialogueLine(Matins, "Hand", restAfterHand)));
        var church = new DialogueReply("AskChurch", new DialogueLine(Player, "Church",
            new DialogueLine(Narrator, "Sleeve",
                new DialogueLine(Matins, "Silence",
                    new DialogueLine(Matins, "Silence2",
                        new DialogueReply("NoRush", new DialogueLine(Player, "Reassure")),
                        handFromPanic)))));
        var intro = readScore
            ? new DialogueLine(Matins, "Introduction",
                new DialogueReply("ShowScore", new DialogueLine(Player, "Song",
                    new DialogueLine(Matins, "Lullaby",
                        new DialogueLine(Matins, "LullabyFollow", hand, church, rest)))),
                hand, church, rest)
            : new DialogueLine(Matins, "Introduction", hand, church, rest);
        var notice = new DialogueLine(Narrator, "NoticeStrangers", intro);
        var wake = new DialogueLine(Matins, "Injured",
            new DialogueReply("CalmHer", new DialogueLine(Player, "SaySafe", notice)),
            new DialogueReply("CheckHer", new DialogueLine(Player, "SaySlow", notice)));
        return new DialogueLine(Narrator, "MedicineBag", wake);
    }

    internal static DialogueLine ScrapTech(ScrapTechTalkId id) => id switch
    {
        ScrapTechTalkId.Scrap1 => new DialogueLine(Otto, "Scrap1Intro",
            new DialogueReply("Scrap1AskCable", new DialogueLine(Player, "Scrap1CableQ",
                new DialogueLine(Otto, "Scrap1CableA1",
                    new DialogueLine(Otto, "Scrap1CableA2",
                        new DialogueReply("Scrap1ReplyPractical", new DialogueLine(Player, "Scrap1PracticalQ",
                            new DialogueLine(Otto, "Scrap1PracticalA"))),
                        new DialogueReply("Scrap1ReplyCare", new DialogueLine(Player, "Scrap1CareQ",
                            new DialogueLine(Otto, "Scrap1CareA")))))))),

        ScrapTechTalkId.Scrap2 => Topics(Otto, "Scrap2Intro",
            new DialogueReply("Scrap2Proceed", new DialogueLine(Player, "Scrap2DoneQ",
                new DialogueLine(Otto, "Scrap2DoneA"))),
            new Topic("Scrap2AskGrapple", "Scrap2GrappleQ", Otto, "Scrap2GrappleA"),
            new Topic("Scrap2AskNet", "Scrap2NetQ", Otto, "Scrap2NetA")),

        ScrapTechTalkId.Scrap3 => new DialogueLine(Otto, "Scrap3Intro1",
            new DialogueLine(Otto, "Scrap3Intro2",
                new DialogueReply("Scrap3AskDeathstroke", new DialogueLine(Player, "Scrap3DeathstrokeQ",
                    new DialogueLine(Otto, "Scrap3DeathstrokeA",
                        new DialogueReply("Scrap3ReplyNeeded", new DialogueLine(Player, "Scrap3NeededQ",
                            new DialogueLine(Otto, "Scrap3NeededA"))),
                        new DialogueReply("Scrap3ReplyHarsh", new DialogueLine(Player, "Scrap3HarshQ",
                            new DialogueLine(Otto, "Scrap3HarshA")))))))),

        ScrapTechTalkId.Scrap4 => new DialogueLine(Otto, "Scrap4Intro",
            new DialogueReply("Scrap4AskMines", new DialogueLine(Player, "Scrap4MinesQ",
                new DialogueLine(Otto, "Scrap4MinesA1",
                    new DialogueLine(Otto, "Scrap4MinesA2",
                        new DialogueReply("Scrap4ReplyWorth", new DialogueLine(Player, "Scrap4WorthQ",
                            new DialogueLine(Otto, "Scrap4WorthA"))),
                        new DialogueReply("Scrap4ReplyClever", new DialogueLine(Player, "Scrap4CleverQ",
                            new DialogueLine(Otto, "Scrap4CleverA")))))))),

        _ => Scrap5Dialogue()
    };

    private static DialogueLine Scrap5Dialogue()
    {
        var merge = new DialogueLine(Otto, "Scrap5Origin1",
            new DialogueLine(Otto, "Scrap5Origin2",
                new DialogueLine(Narrator, "Scrap5Look",
                    new DialogueLine(Otto, "Scrap5Church",
                        new DialogueLine(Otto, "Scrap5Tools",
                            new DialogueLine(Otto, "Scrap5Wish",
                                new DialogueReply("Scrap5EndAfter", new DialogueLine(Player, "Scrap5EndAfterQ",
                                    new DialogueLine(Otto, "Scrap5EndAfterA"))),
                                new DialogueReply("Scrap5EndNow", new DialogueLine(Player, "Scrap5EndNowQ",
                                    new DialogueLine(Otto, "Scrap5EndNowA")))))))));
        return new DialogueLine(Narrator, "Scrap5Scene",
            new DialogueLine(Otto, "Scrap5Intro1",
                new DialogueLine(Otto, "Scrap5Intro2",
                    new DialogueReply("Scrap5WarSurvive", new DialogueLine(Player, "Scrap5WarSurviveQ",
                        new DialogueLine(Otto, "Scrap5WarSurviveA", merge))),
                    new DialogueReply("Scrap5WarHurt", new DialogueLine(Player, "Scrap5WarHurtQ",
                        new DialogueLine(Otto, "Scrap5WarHurtA", merge))),
                    new DialogueReply("Scrap5WarPeace", new DialogueLine(Player, "Scrap5WarPeaceQ",
                        new DialogueLine(Otto, "Scrap5WarPeaceA", merge))))));
    }

    internal static DialogueLine SupportTalk(SupportTalkId id) => id switch
    {
        SupportTalkId.HumanTier1 => new DialogueLine(Narrator, "VeraTier1Scene",
            new DialogueLine(Vera, "VeraTier1Intro1",
                new DialogueLine(Vera, "VeraTier1Intro2",
                    new DialogueReply("VeraTier1AskPast", new DialogueLine(Player, "VeraTier1PastQ",
                        new DialogueLine(Vera, "VeraTier1PastA1",
                            new DialogueLine(Vera, "VeraTier1PastA2",
                                new DialogueReply("VeraTier1ReplyRearguard", new DialogueLine(Player, "VeraTier1RearguardQ",
                                    new DialogueLine(Vera, "VeraTier1RearguardA"))),
                                new DialogueReply("VeraTier1ReplyStart", new DialogueLine(Player, "VeraTier1StartQ",
                                    new DialogueLine(Vera, "VeraTier1StartA")))))))))),

        SupportTalkId.HumanTier2 => new DialogueLine(Vera, "VeraTier2Intro1",
            new DialogueLine(Vera, "VeraTier2Intro2",
                new DialogueLine(Narrator, "VeraTier2Letter",
                    new DialogueLine(Vera, "VeraTier2Personal",
                        new DialogueReply("VeraTier2AskPersonal", new DialogueLine(Player, "VeraTier2PersonalQ",
                            new DialogueLine(Vera, "VeraTier2PersonalA1",
                                new DialogueLine(Vera, "VeraTier2PersonalA2",
                                    new DialogueReply("VeraTier2ReplyChurch", new DialogueLine(Player, "VeraTier2ChurchQ",
                                        new DialogueLine(Vera, "VeraTier2ChurchA"))),
                                    new DialogueReply("VeraTier2ReplyProtect", new DialogueLine(Player, "VeraTier2ProtectQ",
                                        new DialogueLine(Vera, "VeraTier2ProtectA"))))))))))),

        _ => new DialogueLine(Narrator, "VeraOrbitalScene",
            new DialogueLine(Vera, "VeraOrbitalIntro",
                new DialogueReply("VeraOrbitalAskWorry", new DialogueLine(Player, "VeraOrbitalWorryQ",
                    new DialogueLine(Vera, "VeraOrbitalWorryA1",
                        new DialogueLine(Vera, "VeraOrbitalWorryA2",
                            new DialogueLine(Vera, "VeraOrbitalWorryA3",
                                new DialogueReply("VeraOrbitalReplyLine", new DialogueLine(Player, "VeraOrbitalLineQ",
                                    new DialogueLine(Vera, "VeraOrbitalLineA"))),
                                new DialogueReply("VeraOrbitalReplyBreak", new DialogueLine(Player, "VeraOrbitalBreakQ",
                                    new DialogueLine(Vera, "VeraOrbitalBreakA"))),
                                new DialogueReply("VeraOrbitalReplyGround", new DialogueLine(Player, "VeraOrbitalGroundQ",
                                    new DialogueLine(Vera, "VeraOrbitalGroundA"))))))))))
    };

    internal static DialogueLine FortressEpilogue(bool vera, bool otto, bool matins, int savedCount = 4)
    {
        // Act 3: 晨祷见证与接过电台（或缺席归档）
        DialogueLine act3;
        if (matins)
        {
            var radio = new DialogueLine(Matins, "Q3Radio",
                new DialogueReply("Q3EndWelcome", new DialogueLine(Player, "Q3EndWelcomeQ",
                    new DialogueLine(Matins, "Q3EndWelcomeA"))),
                new DialogueReply("Q3EndFight", new DialogueLine(Player, "Q3EndFightQ",
                    new DialogueLine(Matins, "Q3EndFightA"))),
                new DialogueReply("Q3EndNames", new DialogueLine(Player, "Q3EndNamesQ",
                    new DialogueLine(Matins, "Q3EndNamesA"))));

            DialogueLine afterRealize = otto
                ? new DialogueLine(Otto, "Q3OttoMatins", radio)
                : radio;
            if (vera)
                afterRealize = new DialogueLine(Vera, "Q3VeraMatins",
                    new DialogueLine(Matins, "Q3MatinsVera", afterRealize));

            var realize = new DialogueLine(Matins, "Q3Realize", afterRealize);
            var namesKey = savedCount > 1 ? "Q3Names" : "Q3NamesOne";
            act3 = new DialogueLine(Narrator, "Q3MatinsStep",
                new DialogueLine(Matins, "Q3Witness1",
                    new DialogueLine(Matins, "Q3Witness2",
                        new DialogueLine(Matins, "Q3Witness3",
                            new DialogueLine(Narrator, namesKey, realize) { Portrait = Matins }))))
            {
                Portrait = Matins
            };
        }
        else
        {
            DialogueLine closing = vera
                ? new DialogueLine(Vera, "Q3AbsentVera")
                : otto ? new DialogueLine(Otto, "Q3AbsentOtto") : null;
            var playerLine = closing != null
                ? new DialogueLine(Player, "Q3AbsentCloseQ", closing)
                : new DialogueLine(Player, "Q3AbsentCloseQ");
            act3 = new DialogueLine(Narrator, "Q3Absent",
                new DialogueReply("Q3AbsentClose", playerLine))
            {
                Portrait = vera ? Vera : otto ? Otto : null
            };
        }

        // Act 2: 扳手核对祖父手札与调令编号
        DialogueVoice? ledgerFocus = otto ? Otto : vera ? Vera : matins ? Matins : null;
        DialogueLine act2;
        if (otto)
        {
            var replies = new[]
            {
                new DialogueReply("Q3ReplyConspiracy", new DialogueLine(Player, "Q3ConspiracyQ",
                    new DialogueLine(Otto, "Q3ConspiracyA", act3))),
                new DialogueReply("Q3ReplyReckon", new DialogueLine(Player, "Q3ReckonQ",
                    new DialogueLine(Otto, "Q3ReckonA", act3)))
            };
            var choiceHost = vera
                ? new DialogueLine(Vera, "Q3VeraOtto",
                    new DialogueLine(Otto, "Q3OttoVera", replies))
                : null;
            var otto3 = choiceHost != null
                ? new DialogueLine(Otto, "Q3Otto3", choiceHost)
                : new DialogueLine(Otto, "Q3Otto3", replies);
            act2 = new DialogueLine(Narrator, "Q3Ledger",
                new DialogueLine(Otto, "Q3Otto1",
                    new DialogueLine(Otto, "Q3Otto2", otto3)))
            {
                Portrait = Otto
            };
        }
        else
        {
            act2 = new DialogueLine(Narrator, "Q3Ledger",
                new DialogueLine(Narrator, "Q3LedgerNoOtto", act3) { Portrait = ledgerFocus })
            {
                Portrait = ledgerFocus
            };
        }

        // Act 1: 灰雀拼合半封密信
        DialogueVoice? pageFocus = vera ? Vera : otto ? Otto : matins ? Matins : null;
        DialogueLine act1;
        if (vera)
        {
            act1 = new DialogueLine(Narrator, "Q3Page",
                new DialogueLine(Vera, "Q3Vera1",
                    new DialogueLine(Vera, "Q3Vera2",
                        new DialogueReply("Q3ReplyVeraClear", new DialogueLine(Player, "Q3VeraClearQ",
                            new DialogueLine(Vera, "Q3VeraClearA", act2))),
                        new DialogueReply("Q3ReplyVeraSign", new DialogueLine(Player, "Q3VeraSignQ",
                            new DialogueLine(Vera, "Q3VeraSignA", act2))))))
            {
                Portrait = Vera
            };
        }
        else
        {
            act1 = new DialogueLine(Narrator, "Q3Page", act2) { Portrait = pageFocus };
        }

        // Act 0: 开场
        return new DialogueLine(Narrator, "Q3Scene", act1) { Portrait = pageFocus };
    }
}
