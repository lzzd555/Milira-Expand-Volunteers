using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 三名关键 NPC 的固定档案与身份锁定。
/// 数值来源 PLAN §1.2/§2.4/§3.3：技能为公式推导后的基础等级（SetSkill 钉死，
/// 米莉拉 aptitude 由游戏运行时自动叠加，见 §3.3 两段式公式）。
/// Apply 幂等：任何来源生成到这三个 kind 都会被校正为同一张面孔。
/// </summary>
public static class NpcIdentity
{
    public const string GunnerTag = "Gunner";
    public const string ResearcherTag = "Researcher";
    public const string SisterTag = "Sister";

    private class NpcProfile
    {
        public string First;
        public string Nick;
        public string Last;
        public Gender Gender;
        public float BiologicalAge;
        public List<(string defName, int degree)> Traits;
        // (技能, 基础等级, 激情)
        public List<(SkillDef skill, int level, Passion passion)> Skills;
        public bool IsSister;
        public string ChildhoodDefName;
        public string AdulthoodDefName;
        public BodyTypeDef BodyType;
        public string ApparelDefName;
        public Color ApparelColor;
    }

    private static readonly Dictionary<string, NpcProfile> Profiles = new()
    {
        [GunnerTag] = new NpcProfile
        {
            First = "薇拉", Nick = "薇拉", Last = "灰雀",
            Gender = Gender.Female, BiologicalAge = 25f,
            Traits = new List<(string defName, int degree)>
            {
                ("ShootingAccuracy", -1),
                ("Tough", 0),
                ("Nerves", 2),
            },
            Skills = new List<(SkillDef, int, Passion)>
            {
                (SkillDefOf.Shooting, 15, Passion.Major),
                (SkillDefOf.Medicine, 7, Passion.Major),
                (SkillDefOf.Melee, 6, Passion.Minor),
                (SkillDefOf.Plants, 4, Passion.Minor),
                (SkillDefOf.Animals, 3, Passion.Minor),
                (SkillDefOf.Construction, 2, Passion.None),
                (SkillDefOf.Cooking, 2, Passion.None),
                (SkillDefOf.Crafting, 1, Passion.None),
                (SkillDefOf.Mining, 1, Passion.None),
                (SkillDefOf.Intellectual, 1, Passion.None),
                (SkillDefOf.Artistic, 1, Passion.None),
                (SkillDefOf.Social, 0, Passion.None),
            },
            BodyType = BodyTypeDefOf.Female,
            ChildhoodDefName = "Volun_Backstory_GunnerChild",
            AdulthoodDefName = "Volun_Backstory_GunnerAdult",
            ApparelDefName = "Volun_Apparel_GunnerCoat",
            ApparelColor = new Color(0.455f, 0.490f, 0.443f),
        },
        [ResearcherTag] = new NpcProfile
        {
            First = "奥托", Nick = "扳手", Last = "维尔纳",
            Gender = Gender.Male, BiologicalAge = 28f,
            Traits = new List<(string defName, int degree)>
            {
                ("TooSmart", 0),
                ("NaturalMood", 2),
                ("Industriousness", 2),
            },
            Skills = new List<(SkillDef, int, Passion)>
            {
                (SkillDefOf.Intellectual, 14, Passion.Major),
                (SkillDefOf.Crafting, 11, Passion.Major),
                (SkillDefOf.Social, 4, Passion.Major),
                (SkillDefOf.Construction, 7, Passion.Minor),
                (SkillDefOf.Artistic, 3, Passion.None),
                (SkillDefOf.Mining, 2, Passion.None),
                (SkillDefOf.Shooting, 1, Passion.None),
                (SkillDefOf.Melee, 1, Passion.None),
                (SkillDefOf.Medicine, 1, Passion.None),
                (SkillDefOf.Cooking, 1, Passion.None),
                (SkillDefOf.Plants, 1, Passion.None),
                (SkillDefOf.Animals, 1, Passion.None),
            },
            BodyType = BodyTypeDefOf.Male,
            ChildhoodDefName = "Volun_Backstory_ResearcherChild",
            AdulthoodDefName = "Volun_Backstory_ResearcherAdult",
            ApparelDefName = "Volun_Apparel_MechanicCoat",
            ApparelColor = new Color(0.569f, 0.510f, 0.459f),
        },
        [SisterTag] = new NpcProfile
        {
            First = "薇丝特拉", Nick = "晨祷", Last = "",
            Gender = Gender.Female, BiologicalAge = 115f,
            Traits = new List<(string defName, int degree)>
            {
                ("HAR_Xenophobia", -1),
                ("Kind", 0),
                ("Beauty", 1),
                ("GreatMemory", 0),
            },
            Skills = new List<(SkillDef, int, Passion)>
            {
                (SkillDefOf.Social, 10, Passion.Major),
                (SkillDefOf.Medicine, 9, Passion.Major),
                (SkillDefOf.Intellectual, 6, Passion.Minor),
                (SkillDefOf.Artistic, 6, Passion.Minor),
                (SkillDefOf.Cooking, 1, Passion.Minor),
                (SkillDefOf.Plants, 2, Passion.None),
                (SkillDefOf.Shooting, 1, Passion.None),
                (SkillDefOf.Melee, 1, Passion.None),
                (SkillDefOf.Construction, 1, Passion.None),
                (SkillDefOf.Crafting, 1, Passion.None),
                (SkillDefOf.Mining, 1, Passion.None),
                (SkillDefOf.Animals, 1, Passion.None),
            },
            IsSister = true,
            ChildhoodDefName = "Volun_Backstory_SisterChild",
            AdulthoodDefName = "Volun_Backstory_SisterAdult",
        },
    };

    /// <summary>穿戴指定 apparel；返回是否成功（已穿着视为成功）。</summary>
    private static bool TryWear(Pawn pawn, string defName)
    {
        if (pawn.apparel.WornApparel.Any(a => a.def.defName == defName))
        {
            return true; // 幂等
        }
        var def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
        if (def == null)
        {
            return false; // 交给 fallback 链
        }
        var stuff = def.MadeFromStuff ? ThingDefOf.Cloth : null;
        if (ThingMaker.MakeThing(def, stuff) is not Apparel apparel)
        {
            return false;
        }
        pawn.apparel.Wear(apparel, dropReplacedApparel: false);
        return pawn.apparel.Wearing(apparel);
    }

    private static readonly Dictionary<string, TraitDef> TraitCache = new();

    private static TraitDef ResolveTrait(string defName)
    {
        if (!TraitCache.TryGetValue(defName, out TraitDef def))
        {
            def = DefDatabase<TraitDef>.GetNamedSilentFail(defName);
            TraitCache[defName] = def;
        }
        return def;
    }

    /// <summary>该 pawnKind 是否属于三关键 NPC（用于生成器 patch 的快速判定）。</summary>
    public static bool IsStoryNpcKind(PawnKindDef kind)
    {
        return kind == VolunDefOf.Volun_Gunner || kind == VolunDefOf.Volun_Researcher || kind == VolunDefOf.Volun_Sister;
    }

    public static string TagForKind(PawnKindDef kind)
    {
        if (kind == VolunDefOf.Volun_Gunner) return GunnerTag;
        if (kind == VolunDefOf.Volun_Researcher) return ResearcherTag;
        if (kind == VolunDefOf.Volun_Sister) return SisterTag;
        return null;
    }

    /// <summary>身份锁定（幂等）：清库存 → 固定姓名 → 固定特性 → 技能钉公式值 → 修女创伤 hediff。</summary>
    public static void Apply(Pawn pawn, string tag)
    {
        if (pawn == null || !Profiles.TryGetValue(tag, out var profile))
        {
            return;
        }

        // 清库存与装备（装备由剧情后续配发）
        pawn.inventory?.DestroyAll();
        pawn.equipment?.DestroyAllEquipment();

        // 固定姓名
        pawn.Name = new NameTriple(profile.First, profile.Nick, profile.Last);

        // 固定背景（防止原版 Outlander SolidBio 绕过 fixed*Backstories 覆盖）
        EnsureBackstories(pawn, tag);

        // 固定性别与体型（防止随机生成体型与专属贴图不匹配）
        pawn.gender = profile.Gender;
        if (pawn.story != null && profile.BodyType != null)
        {
            pawn.story.bodyType = profile.BodyType;
        }

        // 专属外套（幂等配发与封面配色染色）
        EnsureSignatureApparel(pawn, profile);

        // 固定特性：清空后逐一授予（§2.4 表，defName 按名解析+静态缓存）
        if (pawn.story?.traits != null)
        {
            pawn.story.traits.allTraits.Clear();
            foreach (var (defName, degree) in profile.Traits)
            {
                // 人形异种框架 1.7 的亲外与排外共用一个特性，-1 才是亲外。
                TraitDef def = ResolveTrait(defName);
                if (defName == "HAR_Xenophobia" && def == null)
                    def = ResolveTrait("Xenophobia");
                if (def != null)
                {
                    pawn.story.traits.GainTrait(new Trait(def, degree, true));
                }
                else if (defName != "HAR_Xenophobia")
                {
                    Log.Error($"[MiliraVolunteers] trait def not found: {defName}");
                }
            }
        }

        // 技能钉公式值 + 激情（§3.3：SetSkill 消除随机浮动；aptitude 由游戏运行时叠加）
        if (pawn.skills != null)
        {
            foreach (var (skill, level, passion) in profile.Skills)
            {
                var record = pawn.skills.GetSkill(skill);
                record.Level = level;
                record.passion = passion;
                record.xpSinceLastLevel = 0f;
            }
        }

        // 联动和无 Kiiro 时的补充定义共用款式 2 的物品 ID。
        if (profile.IsSister && pawn.apparel != null)
        {
            if (!TryWear(pawn, "Milira_SisterDressII"))
            {
                TryWear(pawn, "Milira_BasicDressI");
            }
            if (!TryWear(pawn, "Milira_SisterHatII"))
            {
                TryWear(pawn, "Milira_Hood");
            }
        }

        // 修女：创伤 + 永久身份标记（治愈只摘创伤，标记永在，PLAN §2.4）
        if (profile.IsSister && pawn.health != null)
        {
            if (!pawn.health.hediffSet.HasHediff(VolunDefOf.Volun_UnforgettablePast))
            {
                pawn.health.AddHediff(VolunDefOf.Volun_UnforgettablePast);
            }
            if (!pawn.health.hediffSet.HasHediff(VolunDefOf.Volun_Marker_Sister))
            {
                pawn.health.AddHediff(VolunDefOf.Volun_Marker_Sister);
            }
        }
    }

    internal static void EnsureBackstories(Pawn pawn, string tag)
    {
        if (pawn?.story == null || !Profiles.TryGetValue(tag, out var profile))
        {
            return;
        }
        bool changed = false;
        var child = DefDatabase<BackstoryDef>.GetNamedSilentFail(profile.ChildhoodDefName);
        if (child != null && pawn.story.Childhood != child)
        {
            pawn.story.Childhood = child;
            changed = true;
        }
        var adult = DefDatabase<BackstoryDef>.GetNamedSilentFail(profile.AdulthoodDefName);
        if (adult != null && pawn.story.Adulthood != adult)
        {
            pawn.story.Adulthood = adult;
            changed = true;
        }
        if (changed)
        {
            pawn.Notify_DisabledWorkTypesChanged();
        }
    }

    internal static void RestoreStoryBackstories()
    {
        var story = VolunteersStoryComponent.GetOrCreate();
        if (story == null) return;
        foreach (string tag in Profiles.Keys)
        {
            if (story.TryGetRegisteredNpc(tag, out var pawn) && !pawn.Dead)
            {
                EnsureBackstories(pawn, tag);
            }
        }
    }

    private static void EnsureSignatureApparel(Pawn pawn, NpcProfile profile)
    {
        if (pawn.apparel == null || string.IsNullOrEmpty(profile.ApparelDefName))
        {
            return;
        }
        ThingDef apparelDef = DefDatabase<ThingDef>.GetNamedSilentFail(profile.ApparelDefName);
        if (apparelDef == null)
        {
            return;
        }

        Apparel worn = pawn.apparel.WornApparel?.Find(a => a.def == apparelDef);
        if (worn == null)
        {
            worn = ThingMaker.MakeThing(apparelDef, ThingDefOf.Cloth) as Apparel;
            if (worn == null)
            {
                return;
            }
            worn.SetColor(profile.ApparelColor, reportFailure: false);
            pawn.apparel.Wear(worn, dropReplacedApparel: false, locked: false);
        }
        else
        {
            worn.SetColor(profile.ApparelColor, reportFailure: false);
        }
    }
}
