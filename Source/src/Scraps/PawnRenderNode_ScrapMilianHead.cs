using System.Linq;
using Milira;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安头部渲染节点：继承本体 PawnRenderNode_MilianHead，按 ScrapMilianExtension 指定贴图加载，
/// 避免本体硬编码 MilianHeadN1/N2 覆盖做旧外观，同时保留本体头发渲染与头部偏移。
/// </summary>
public class PawnRenderNode_ScrapMilianHead : PawnRenderNode_MilianHead
{
    private const string DefaultHeadTexPath = "Volun/Scrap/Head/ScrapHead";

    public PawnRenderNode_ScrapMilianHead(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
        : base(pawn, props, tree)
    {
    }

    public override Graphic GraphicFor(Pawn pawn)
    {
        BodyPartRecord headPart = pawn?.health?.hediffSet?.GetNotMissingParts()
            .FirstOrDefault(x => x.def.defName == "Milian_Head");
        if (headPart == null)
        {
            return null;
        }
        string texPath = pawn.def?.GetModExtension<ScrapMilianExtension>()?.headTexPath;
        if (texPath.NullOrEmpty())
        {
            texPath = DefaultHeadTexPath;
        }
        return GraphicDatabase.Get<Graphic_Multi>(texPath, ShaderDatabase.Cutout, Vector2.one, Color.white);
    }
}
