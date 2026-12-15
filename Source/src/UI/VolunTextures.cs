using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 义勇军 UI 纹理缓存：必须在主线程（StaticConstructorOnStartup）加载。
/// </summary>
[StaticConstructorOnStartup]
public static class VolunTextures
{
    public static readonly Texture2D OpenHQ =
        ContentFinder<Texture2D>.Get("Volun/UI/OpenHQ", false)
        ?? ContentFinder<Texture2D>.Get("Volun/HQ", false)
        ?? TexCommand.Attack;

    public static readonly Texture2D HQBuilding = ContentFinder<Texture2D>.Get("Volun/HQ", false);

    public static readonly Texture2D ScrapBlueprintIcon = ContentFinder<Texture2D>.Get("Volun/Scrap/Item/Transcore_Basic", false);

    public static readonly Texture2D TranscoreStandardIcon = ContentFinder<Texture2D>.Get("Volun/Scrap/Item/Transcore_Standard", false);

    public static readonly Texture2D TranscoreHighIcon = ContentFinder<Texture2D>.Get("Volun/Scrap/Item/Transcore_High", false);
}
