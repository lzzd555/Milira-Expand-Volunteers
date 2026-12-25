using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 剧情层核心：三关键 NPC 的持久化容器（PLAN §3.1/§3.2 抗 GC 规范）。
/// - storyNpcs 用 LookMode.Reference 随档序列化 → 跨存读同一实例
/// - 注册即 PassToWorld(KeepForever) + ForcefullyKeptPawns 双保险
/// - 每 2500 tick 重申（快于原版 WorldPawnGC 的 15000 tick 周期）
/// - 死亡记 flag 永不复活
/// </summary>
public class VolunteersStoryComponent : WorldComponent
{
    private const int ProtectIntervalTicks = 2500;
    private const string DeadTagPrefix = "Dead_";

    private Dictionary<string, Pawn> storyNpcs = new Dictionary<string, Pawn>();
    private Dictionary<string, int> storyFlags = new Dictionary<string, int>();

    private List<string> tmpStoryNpcKeys;
    private List<Pawn> tmpStoryNpcValues;
    private int nextProtectTick = -1;

    public VolunteersStoryComponent(World world) : base(world)
    {
    }

    public static VolunteersStoryComponent GetOrCreate()
    {
        return Find.World?.GetComponent<VolunteersStoryComponent>();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref storyNpcs, "storyNpcs", LookMode.Value, LookMode.Reference, ref tmpStoryNpcKeys, ref tmpStoryNpcValues);
        Scribe_Collections.Look(ref storyFlags, "storyFlags", LookMode.Value, LookMode.Value);
        Scribe_Values.Look(ref nextProtectTick, "nextProtectTick", -1);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            EnsureState();
        }
    }

    public override void WorldComponentUpdate()
    {
        base.WorldComponentUpdate();
        if (Find.TickManager == null)
        {
            return;
        }
        if (nextProtectTick < 0 || Find.TickManager.TicksGame >= nextProtectTick)
        {
            nextProtectTick = Find.TickManager.TicksGame + ProtectIntervalTicks;
            ProtectRegisteredStoryNpcsFromGc();
            PinVolunteerFactionGoodwill();
            EnsureVolunFactionLeader();
        }
    }

    private void EnsureState()
    {
        storyNpcs ??= new Dictionary<string, Pawn>();
        storyFlags ??= new Dictionary<string, int>();

        if (storyNpcs.Count <= 0)
        {
            return;
        }

        // 清理失效引用（null / Destroyed）——死亡者不删除 flag，防复活由 deadTags 承担
        List<string> invalidTags = storyNpcs
            .Where(pair => pair.Value == null || pair.Value.Destroyed)
            .Select(pair => pair.Key)
            .ToList();
        foreach (string tag in invalidTags)
        {
            storyNpcs.Remove(tag);
        }
    }

    // ── flags API ──────────────────────────────────────────────

    public int GetFlag(string key, int defaultValue = 0)
    {
        return storyFlags.TryGetValue(key, out int value) ? value : defaultValue;
    }

    public void SetFlag(string key, int value)
    {
        storyFlags[key] = value;
    }

    // ── NPC 存取 ────────────────────────────────────────────────

    // 入队时原版 SetFaction 可能重写 kindDef。用随档保存的角色引用识别两名救援目标。
    internal bool IsRescueVolunteer(Pawn pawn) =>
        pawn != null && storyNpcs != null &&
        (storyNpcs.GetValueOrDefault(NpcIdentity.GunnerTag) == pawn
            || storyNpcs.GetValueOrDefault(NpcIdentity.ResearcherTag) == pawn);

    public bool IsStoryNpcMarkedDead(string tag)
    {
        return GetFlag(DeadTagPrefix + tag, 0) != 0;
    }

    public void MarkStoryNpcDead(string tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return;
        }
        SetFlag(DeadTagPrefix + tag, 1);
        if (storyNpcs.TryGetValue(tag, out var pawn) && pawn != null && !pawn.Destroyed)
        {
            // 保留尸体/物品的正常游戏流程，仅解除我们的持有
            storyNpcs.Remove(tag);
        }
    }

    /// <summary>懒获取/生成：一个存档周期内同一 tag 永远返回同一实例。</summary>
    public Pawn GetOrCreateNpc(string tag)
    {
        EnsureState();
        if (IsStoryNpcMarkedDead(tag))
        {
            return null;
        }
        if (storyNpcs.TryGetValue(tag, out Pawn pawn) && pawn != null && !pawn.Destroyed)
        {
            return pawn;
        }

        pawn = StoryNpcGenerator.GenerateNpc(tag);
        if (pawn == null)
        {
            return null;
        }
        RegisterStoryNpc(tag, pawn);
        return pawn;
    }

    public bool TryGetRegisteredNpc(string tag, out Pawn pawn)
    {
        EnsureState();
        pawn = storyNpcs.TryGetValue(tag, out var p) && p != null && !p.Destroyed ? p : null;
        return pawn != null;
    }

    public void RegisterStoryNpc(string tag, Pawn pawn)
    {
        if (string.IsNullOrEmpty(tag) || pawn == null || pawn.Destroyed)
        {
            return;
        }
        EnsureState();
        storyNpcs[tag] = pawn;
        ForceKeepStoryNpc(pawn);
    }

    // ── 抗 GC（PLAN §3.2 规范 1/2/3）────────────────────────────

    private static void ForceKeepStoryNpc(Pawn pawn)
    {
        if (pawn == null || pawn.Destroyed || Find.WorldPawns == null)
        {
            return;
        }
        // 已加入玩家派系 / 已在地图上的 pawn 不需要世界层持有
        if (pawn.Faction == Faction.OfPlayer || pawn.Spawned || pawn.MapHeld != null || pawn.ParentHolder != null && !(pawn.ParentHolder is WorldPawns))
        {
            return;
        }
        try
        {
            if (!pawn.Spawned && !pawn.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            }
            if (pawn.IsWorldPawn())
            {
                Find.WorldPawns.ForcefullyKeptPawns.Add(pawn);
            }
        }
        catch (Exception ex)
        {
            Log.Warning($"[MiliraVolunteers] failed to force-keep story npc '{pawn.LabelShortCap}': {ex.Message}");
        }
    }

    /// <summary>每 2500 tick 重申白名单（跳过：已死/玩家派系/已落地）。</summary>
    public void ProtectRegisteredStoryNpcsFromGc()
    {
        if (storyNpcs == null || storyNpcs.Count == 0)
        {
            return;
        }
        foreach (var pair in storyNpcs.ToList())
        {
            var pawn = pair.Value;
            if (pawn == null || pawn.Destroyed || pawn.Dead)
            {
                continue;
            }
            if (pawn.Faction == Faction.OfPlayer || pawn.Spawned || pawn.MapHeld != null)
            {
                continue; // 天然 critical（Colonist/Spawned），无需重申
            }
            ForceKeepStoryNpc(pawn);
        }
    }

    /// <summary>
    /// 义勇军对玩家好感恒定 100（PLAN §2.2）。1.7 FactionDef 无 playerInitialGoodwill 字段，
    /// 变化已被 Patch_VolunGoodwillLock 拦截，此处只负责把初始/异常值钉回 100
    /// 1.7 运行时好感 = baseGoodwill + 情境修正；直接字段赋值绕过 TryAffectGoodwillWith 避免自我拦截。
    /// </summary>
    private static void PinVolunteerFactionGoodwill()
    {
        Faction player = Faction.OfPlayer;
        if (player == null)
        {
            return;
        }
        Faction volun = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Volun_Faction"));
        if (volun == null)
        {
            return;
        }
        FactionRelation relation = volun.RelationWith(player);
        if (relation == null)
        {
            return;
        }
        if (relation.baseGoodwill != 100)
        {
            relation.baseGoodwill = 100;
        }
        // 原版 CheckKindThresholds：goodwill>=75 → Ally；但该检查只在好感变化时触发，
        // 而好感锁拦截了一切变化 → 关系会卡在初始 Neutral。此处一并钉为 Ally。
        if (relation.kind != FactionRelationKind.Ally)
        {
            relation.kind = FactionRelationKind.Ally;
        }
    }

    /// <summary>仅在发放主线时查询当前世界的外交关系，不改写米莉拉本体的派系定义。</summary>
    internal static Faction HostileMilira
    {
        get
        {
            var factions = Find.World?.factionManager;
            var player = factions?.OfPlayer;
            if (player == null) return null;
            var def = DefDatabase<FactionDef>.GetNamedSilentFail("Milira_Faction");
            var milira = def == null ? null : factions.FirstFactionOfDef(def);
            if (milira == null || milira == player || milira.defeated) return null;
            return milira.RelationWith(player, allowNull: true)?.kind == FactionRelationKind.Hostile
                ? milira : null;
        }
    }

    /// <summary>
    /// 义勇军领袖自愈：人类派系无领袖时 FactionTick 持续报错；
    /// 候选来自 pawnGroupMakers 中 factionLeader=true 的 kind（Volun_Soldier）。
    /// 旧档（kind 修复前生成）与领袖死亡后均可由此补齐。
    /// </summary>
    private static void EnsureVolunFactionLeader()
    {
        Faction volun = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Volun_Faction"));
        if (volun != null && volun.leader == null)
        {
            volun.TryGenerateNewLeader();
        }
    }

    // ── 诊断（DevDebug 用）──────────────────────────────────────

    public string DebugDescribeState()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("[MiliraVolunteers] Story state:");
        foreach (var pair in storyNpcs)
        {
            var pawn = pair.Value;
            sb.AppendLine($"  {pair.Key}: {(pawn == null ? "null" : pawn.LabelShortCap)} loadID={pawn?.thingIDNumber} dead={pawn?.Dead} worldPawn={pawn?.IsWorldPawn()} kept={pawn != null && Find.WorldPawns.ForcefullyKeptPawns.Contains(pawn)}");
        }
        sb.AppendLine($"  flags: {string.Join(", ", storyFlags.Select(kv => $"{kv.Key}={kv.Value}"))}");
        return sb.ToString();
    }
}

/// <summary>三关键 NPC 的生成器（请求参数按 PLAN §3.3 注 1：背景钉在 kindDef 上）。</summary>
public static class StoryNpcGenerator
{
    public static Pawn GenerateNpc(string tag)
    {
        PawnKindDef kind = tag switch
        {
            NpcIdentity.GunnerTag => VolunDefOf.Volun_Gunner,
            NpcIdentity.ResearcherTag => VolunDefOf.Volun_Researcher,
            NpcIdentity.SisterTag => VolunDefOf.Volun_Sister,
            _ => null,
        };
        if (kind == null)
        {
            Log.Error($"[MiliraVolunteers] no pawnkind for story tag {tag}");
            return null;
        }

        // 义勇军二人隶属义勇军派系；修女生成时不挂派系（Q2 冷冻仓发现后加入玩家）
        Faction faction = null;
        if (tag != NpcIdentity.SisterTag)
        {
            faction = Find.FactionManager?.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamedSilentFail("Volun_Faction"));
            if (faction == null)
            {
                // 常见于"派系生成失败时期"的旧档：新档不会发生
                Log.Error("[MiliraVolunteers] Volun_Faction not found in this save — Gunner/Researcher will be factionless. Use a new save.");
            }
        }

        float age = tag switch
        {
            NpcIdentity.GunnerTag => 25f,
            NpcIdentity.ResearcherTag => 28f,
            NpcIdentity.SisterTag => 115f,
            _ => 30f,
        };
        Gender gender = tag == NpcIdentity.ResearcherTag ? Gender.Male : Gender.Female;

        var request = new PawnGenerationRequest(kind)
        {
            Faction = faction,
            ForceGenerateNewPawn = true,
            CanGeneratePawnRelations = false,
            FixedGender = gender,
            FixedBiologicalAge = age,
            FixedChronologicalAge = age,
            AllowDead = false,
            AllowDowned = false,
            ForceNoIdeoGear = true,
            ForbidAnyTitle = true,
            DontGiveWeapon = true,
            ColonistRelationChanceFactor = 0f,
            RelationWithExtraPawnChanceFactor = 0f,
        };

        Pawn pawn;
        try
        {
            pawn = PawnGenerator.GeneratePawn(request);
        }
        catch (Exception ex)
        {
            Log.Error($"[MiliraVolunteers] story npc generation failed for {tag}: {ex}");
            return null;
        }

        // 教义刻疤独立于 allowOldAgeInjuries。仅处理本次新生成的两人，复用旧角色时保留伤势。
        if (pawn != null && ModsConfig.IdeologyActive && tag is NpcIdentity.GunnerTag or NpcIdentity.ResearcherTag)
        {
            foreach (Hediff scar in pawn.health.hediffSet.hediffs.FindAll(h => h.def == HediffDefOf.Scarification))
            {
                pawn.health.RemoveHediff(scar);
            }
        }

        NpcIdentity.Apply(pawn, tag);
        return pawn;
    }
}
