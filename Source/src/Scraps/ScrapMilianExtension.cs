using System.Collections.Generic;
using RimWorld;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 废品米莉安扩展标记：挂载于废品单位 ThingDef 上，标识其身份与自定义头部贴图路径。
/// </summary>
public class ScrapMilianExtension : DefModExtension
{
    public bool isScrapMilian = true;
    public string headTexPath = "Volun/Scrap/Head/ScrapHead";
}

public static class ScrapMilianUtility
{
    public static bool IsScrapMilian(Pawn pawn)
    {
        return pawn?.def?.GetModExtension<ScrapMilianExtension>()?.isScrapMilian == true;
    }

    public static bool HasEquippedWeapon(Pawn pawn, ThingDef weaponDef)
    {
        return weaponDef == null || pawn?.equipment?.Primary?.def == weaponDef;
    }

    public static bool IsWearingApparel(Pawn pawn, ThingDef apparelDef)
    {
        if (apparelDef == null)
        {
            return true;
        }
        List<Apparel> worn = pawn?.apparel?.WornApparel;
        if (worn == null)
        {
            return false;
        }
        for (int i = 0; i < worn.Count; i++)
        {
            if (worn[i]?.def == apparelDef)
            {
                return true;
            }
        }
        return false;
    }
}
