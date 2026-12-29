using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>复用正式剧情树和窗口。预览不调用任务入口，只拥有本次新生成的肖像角色。</summary>
internal static class DevDialoguePreview
{
    private enum Scene { Contact, Held, Evacuated, Early, Radio, Awakening, Score, Scrap1, Scrap2, Scrap3, Scrap4, Scrap5, VeraTier1, VeraTier2, VeraOrbital, Fortress }

    [DebugAction("MiliraVolunteers", "Dialogue preview (Q1, Q2, Q3, Tech, Support) · 对话预览")]
    private static List<DebugActionNode> PreviewMenu()
    {
        var actions = new List<DebugActionNode>();
        foreach (Scene scene in System.Enum.GetValues<Scene>())
        {
            string label = ("Volunteers.Preview." + scene).Translate();
            actions.Add(new DebugActionNode(label, action: () => Show(scene, label)));
        }
        return actions;
    }

    private static void Show(Scene scene, string label)
    {
        if (!Prefs.DevMode || Current.Game == null || Find.WindowStack == null) return;
        // 开发菜单也可以在真实剧情期间打开。不能让同类型的新窗口顶掉未确认的对话。
        if (Find.WindowStack.IsOpen<Dialog_VolunteerDialogue>() || Find.WindowStack.IsOpen<Dialog_ChooseLeader>())
        {
            Messages.Message("Volunteers.Preview.Busy".Translate(), MessageTypeDefOf.RejectInput, false);
            return;
        }

        var game = Current.Game;
        var temporary = new List<Pawn>();
        var story = VolunteersStoryComponent.GetOrCreate();
        Pawn vera = null, otto = null, matins = null;
        bool q2 = scene is Scene.Awakening or Scene.Score;
        bool isScrap = scene is Scene.Scrap1 or Scene.Scrap2 or Scene.Scrap3 or Scene.Scrap4 or Scene.Scrap5;
        bool isVeraSupport = scene is Scene.VeraTier1 or Scene.VeraTier2 or Scene.VeraOrbital;
        bool showCandidates = !q2 && !isScrap && !isVeraSupport && scene != Scene.Contact && scene != Scene.Fortress;
        try
        {
            if (q2) matins = Portrait(NpcIdentity.SisterTag);
            else if (isScrap) otto = Portrait(NpcIdentity.ResearcherTag);
            else if (isVeraSupport) vera = Portrait(NpcIdentity.GunnerTag);
            else if (scene != Scene.Radio)
            {
                if (scene == Scene.Fortress) matins = Portrait(NpcIdentity.SisterTag);
                vera = Portrait(NpcIdentity.GunnerTag);
                otto = Portrait(NpcIdentity.ResearcherTag);
            }

            bool Eligible(Pawn pawn) => pawn != null && pawn != vera && pawn != otto && pawn != matins
                && pawn.IsFreeColonist && !pawn.Dead && !pawn.Destroyed && !pawn.IsQuestLodger();
            var player = Find.Selector?.SingleSelectedThing as Pawn;
            if (!Eligible(player))
                player = Find.CurrentMap?.mapPawns.FreeColonistsSpawned.FirstOrDefault(Eligible)
                    ?? PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.FirstOrDefault(Eligible)
                    ?? Portrait(null);

            DialogueLine first = scene switch
            {
                Scene.Fortress => VolunteerConversations.FortressEpilogue(true, true, true, 4),
                Scene.Contact => VolunteerConversations.Contact(canAskVera: true, hasEscort: ModsConfig.BiotechActive),
                Scene.Awakening or Scene.Score => VolunteerConversations.Awakening(scene == Scene.Score),
                Scene.Scrap1 => VolunteerConversations.ScrapTech(ScrapTechTalkId.Scrap1),
                Scene.Scrap2 => VolunteerConversations.ScrapTech(ScrapTechTalkId.Scrap2),
                Scene.Scrap3 => VolunteerConversations.ScrapTech(ScrapTechTalkId.Scrap3),
                Scene.Scrap4 => VolunteerConversations.ScrapTech(ScrapTechTalkId.Scrap4),
                Scene.Scrap5 => VolunteerConversations.ScrapTech(ScrapTechTalkId.Scrap5),
                Scene.VeraTier1 => VolunteerConversations.SupportTalk(SupportTalkId.HumanTier1),
                Scene.VeraTier2 => VolunteerConversations.SupportTalk(SupportTalkId.HumanTier2),
                Scene.VeraOrbital => VolunteerConversations.SupportTalk(SupportTalkId.Orbital),
                _ => VolunteerConversations.Rescue(scene switch
                {
                    Scene.Early => RescueOutcome.ClearedBeforeContact,
                    Scene.Evacuated => RescueOutcome.Evacuated,
                    _ => RescueOutcome.Held
                }, radio: scene == Scene.Radio, plansTaken: false, deliver: null, hasEscort: ModsConfig.BiotechActive)
            };
            Pawn Actor(DialogueVoice voice) => voice switch
            {
                DialogueVoice.Player => player,
                DialogueVoice.Otto => otto,
                DialogueVoice.Vera => vera,
                DialogueVoice.Matins => matins,
                DialogueVoice.Narrator => q2 ? matins : isVeraSupport ? vera : isScrap ? otto : null,
                _ => null
            };

            string title = "Volunteers.Preview.Title".Translate(label.Named("SCENE"));
            Find.WindowStack.Add(new Dialog_VolunteerDialogue(title, first, Actor, Finish, Cleanup));
        }
        catch
        {
            Cleanup();
            throw;
        }

        Pawn Portrait(string tag)
        {
            if (tag != null && story != null && story.TryGetRegisteredNpc(tag, out var existing)
                && !existing.Dead && !existing.Discarded) return existing;

            // 既不注册为剧情人物也不落图，避免提前创建正式 NPC 或复活死者。
            Rand.PushState(GenText.StableStringHash(tag ?? "Volun_PreviewColonist"));
            try
            {
                var pawn = tag != null ? StoryNpcGenerator.GenerateNpc(tag)
                    : PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist,
                        forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowDead: false, allowDowned: false));
                if (pawn != null) temporary.Add(pawn);
                return pawn;
            }
            finally { Rand.PopState(); }
        }

        void Finish(Dialog_VolunteerDialogue window)
        {
            if (showCandidates)
            {
                var candidates = GeneralProgress.Candidates();
                if (candidates.Count > 0)
                {
                    Find.WindowStack.Add(new Dialog_ChooseLeader(candidates, _ => window.Close())
                    {
                        optionalTitle = "Volunteers.Preview.NoAppointment".Translate()
                    });
                    return;
                }
            }
            window.Close();
        }

        void Cleanup()
        {
            if (Current.Game != game) return;
            foreach (var pawn in temporary)
            {
                if (pawn.Discarded || pawn.Spawned || Find.WorldPawns == null) continue;
                if (Find.WorldPawns.Contains(pawn)) Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
                else Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
            }
            temporary.Clear();
        }
    }
}
