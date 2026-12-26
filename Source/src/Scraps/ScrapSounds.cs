using RimWorld;
using Verse;
using Verse.Sound;

namespace MiliraVolunteers;

[DefOf]
public static class ScrapSounds
{
    public static SoundDef Volun_GrappleReel;
    public static SoundDef Metal_Drop;
    public static SoundDef GasPack_Deploy;
    public static SoundDef JumpMechLaunch;
    public static SoundDef JumpMechLand;
    public static SoundDef PsycastWallraise;
    public static SoundDef BuildingDestroyed_Metal_Small;
    public static SoundDef MeleeHit_BionicPunch;
    public static SoundDef Milira_Shot_StunImpulse;
    public static SoundDef Milira_HammerSkill_Landing;
    public static SoundDef Milira_SpearSkill_Fire;
    public static SoundDef Milira_BeepA;

    static ScrapSounds()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(ScrapSounds));
    }

    // 只调整本次播放的音量，避免改动其他模组共用的 SoundDef。
    internal static void PlayAt(this SoundDef sound, IntVec3 cell, Map map, float volume = 1f)
    {
        if (sound == null || map == null || !cell.InBounds(map))
        {
            return;
        }
        SoundInfo info = SoundInfo.InMap(new TargetInfo(cell, map));
        info.volumeFactor = volume;
        sound.PlayOneShot(info);
    }
}
