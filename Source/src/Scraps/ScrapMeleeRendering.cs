using HarmonyLib;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

// 仅改变手持网格，保留物品落地和界面使用的 Graphic。握点从 512 方图左上角量起。
public sealed class ScrapWeaponGrip : DefModExtension
{
    public Vector2 gripPixel = new Vector2(256f, 256f);
    public float heldSize;
    public Vector2 chargeGripPixel;
    public float chargeSize;

    private const float LanceHand = 0.25f;
    private const float BatonHand = 0.22f;
    private const float BatonAngle = 55f;
    private const float LanceAngle = 143f; // 与 PawnRenderUtility.DrawCarriedWeapon 的东向斜持一致。

    internal void DrawReady(Thing weapon, Vector3 origin, Rot4 facing, float distanceFactor)
    {
        // 朝南时右手在画面左侧，朝北时在右侧。镜像整件武器，保留侧面的棍头朝上、枪尖朝下。
        bool left = facing == Rot4.South || facing == Rot4.West;
        bool lance = weapon.def == VolunDefOf.Volun_Weapon_ScrapChargeLance;
        float eastAngle = lance ? LanceAngle : BatonAngle;
        float angle = left ? 360f - eastAngle : eastAngle;
        if (lance && facing.IsHorizontal)
        {
            // 左右共用米莉安骑士的侧面图心和绘制层，只按朝向水平镜像。
            Vector3 center = new Vector3(facing.FacingCell.x * 0.22f, 0f, -0.22f);
            DrawMesh(weapon, origin + center * distanceFactor, angle, heldSize, gripPixel);
            return;
        }
        float reach = facing.IsHorizontal ? 0.15f : lance ? LanceHand : BatonHand;
        Vector3 hand = new Vector3(left ? -reach : reach, 0f, lance ? 0.03f : -0.06f);
        DrawMesh(weapon, origin + hand * distanceFactor, angle, heldSize, lance ? chargeGripPixel : gripPixel);
    }

    internal void DrawAimed(Thing weapon, Vector3 anchor, float angle)
    {
        if (weapon.def == VolunDefOf.Volun_Weapon_ScrapGuardBaton)
            anchor += RightHandOffset(angle, BatonHand, 0.11f);
        else if (weapon.def == VolunDefOf.Volun_Weapon_ScrapChargeLance)
            anchor += RightHandOffset(angle, LanceHand, 0f);
        DrawMesh(weapon, anchor, angle, heldSize, gripPixel);
    }

    internal void DrawLance(Thing weapon, Vector3 origin, float angle)
    {
        // 冲撞时改用枪柄中心作支点，枪尖距机体约 2.5 格。
        DrawMesh(weapon, origin + RightHandOffset(angle, LanceHand, 0.05f), angle, chargeSize, chargeGripPixel);
    }

    private static Vector3 RightHandOffset(float angle, float width, float drop)
    {
        // 纵向瞄准与冲锋时避开头盔，横向沿用原来的高度，中间方向连续过渡。
        float radians = angle * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(radians) * width, 0f, -Mathf.Abs(Mathf.Sin(radians)) * drop);
    }

    private static void DrawMesh(Thing weapon, Vector3 anchor, float angle, float size, Vector2 pixel)
    {
        Vector3 pivot = new Vector3(pixel.x - 256f, 0f, 256f - pixel.y);
        angle = Mathf.Repeat(angle, 360f);
        bool flip = angle > 200f && angle < 340f;
        float offset = weapon.def.equippedAngleOffset;
        float yaw = flip ? angle - 270f - offset : angle - 90f + offset;
        Quaternion rotation = Quaternion.AngleAxis(yaw, Vector3.up);
        if (flip) pivot.x = -pivot.x;
        Vector3 center = anchor - rotation * (pivot * (size / 512f));
        Matrix4x4 matrix = Matrix4x4.TRS(center, rotation, new Vector3(size, 0f, size));
        GenDraw.DrawMeshNowOrLater(flip ? MeshPool.plane10Flip : MeshPool.plane10, matrix,
            weapon.Graphic.MatSingleFor(weapon), drawNow: false);
    }
}

[HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
internal static class Patch_ScrapMeleeAim
{
    private static bool Prefix(Thing eq, Vector3 drawLoc, float aimAngle)
    {
        if (eq.def.GetModExtension<ScrapWeaponGrip>() is not { } grip ||
            eq.ParentHolder is not Pawn_EquipmentTracker equipment)
        {
            return true;
        }
        if (equipment.pawn.ParentHolder is not PawnFlyer_VolunCuirassierCharge)
        {
            grip.DrawAimed(eq, drawLoc, aimAngle);
        }
        return false;
    }
}

[HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawCarriedWeapon))]
internal static class Patch_ScrapWeaponCarry
{
    private static bool Prefix(ThingWithComps weapon, Vector3 drawPos, Rot4 facing, float equipmentDrawDistanceFactor)
    {
        // The aim stance can end while the winch is still drawing in the cable.
        if (weapon.def == VolunDefOf.Volun_Weapon_ScrapHarpoonGun &&
            weapon.ParentHolder is Pawn_EquipmentTracker gun && gun.pawn.Map is { } map &&
            map.GetComponent<MapComponent_VolunGrapples>().TryGetAim(gun.pawn, out float aim))
        {
            Vector3 offset = new Vector3(0f, 0f, 0.4f + weapon.def.equippedDistanceOffset).RotatedBy(aim);
            PawnRenderUtility.DrawEquipmentAiming(weapon, drawPos + offset * equipmentDrawDistanceFactor, aim);
            return false;
        }
        if (weapon.def.GetModExtension<ScrapWeaponGrip>() is not { } grip ||
            weapon.ParentHolder is not Pawn_EquipmentTracker equipment)
        {
            return true;
        }
        Pawn pawn = equipment.pawn;
        if (pawn.ParentHolder is PawnFlyer_VolunCuirassierCharge) return false;
        if (grip.chargeSize > 0f && pawn.pather?.MovingNow == true &&
            pawn.TryGetComp<Comp_VolunMomentum>() is { } drive && drive.Momentum >= drive.Props.ramMinMomentum)
        {
            IntVec3 next = pawn.pather.nextCell;
            float angle = next.IsValid && next != pawn.Position ? (next - pawn.Position).AngleFlat : facing.AsAngle;
            grip.DrawLance(weapon, drawPos, angle);
        }
        else if (weapon.def == VolunDefOf.Volun_Weapon_ScrapGuardBaton ||
            weapon.def == VolunDefOf.Volun_Weapon_ScrapChargeLance)
        {
            grip.DrawReady(weapon, drawPos, facing, equipmentDrawDistanceFactor);
        }
        else
        {
            return true;
        }
        return false;
    }
}

// 冲锋期间机体已离图，原版手持节点不绘制。沿用飞行体的实时位置和前后层级。
public partial class PawnFlyer_VolunCuirassierCharge
{
    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        base.DrawAt(drawLoc, flip);
        ThingWithComps weapon = FlyingPawn?.equipment?.Primary;
        if (weapon?.def != VolunDefOf.Volun_Weapon_ScrapChargeLance ||
            weapon.def.GetModExtension<ScrapWeaponGrip>() is not { } grip) return;

        Vector3 origin = DrawPos;
        origin.y += PawnRenderUtility.AltitudeForLayer(FlyingPawn.Rotation == Rot4.North ? -10f : 90f);
        grip.DrawLance(weapon, origin, chargeDir.AngleFlat());
    }
}
