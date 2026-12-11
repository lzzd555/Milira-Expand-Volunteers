using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安扩展标记：挂载于废品单位 ThingDef 上，标识其身份、允许的专属武器 tag 与自定义头部贴图路径。
/// </summary>
public class ScrapMilianExtension : DefModExtension
{
    public bool isScrapMilian = true;
    public string requiredWeaponTag;
    public string headTexPath = "Volun/Scrap/Head/ScrapHead";
}

public static class ScrapMilianUtility
{
    public static bool IsScrapMilian(Pawn pawn)
    {
        return pawn?.def?.GetModExtension<ScrapMilianExtension>()?.isScrapMilian == true;
    }

    public static bool TryGetRequiredWeaponTag(Pawn pawn, out string requiredTag)
    {
        ScrapMilianExtension ext = pawn?.def?.GetModExtension<ScrapMilianExtension>();
        if (ext != null && ext.isScrapMilian && !ext.requiredWeaponTag.NullOrEmpty())
        {
            requiredTag = ext.requiredWeaponTag;
            return true;
        }
        requiredTag = null;
        return false;
    }
}
