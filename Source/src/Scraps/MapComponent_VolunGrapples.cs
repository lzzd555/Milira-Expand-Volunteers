using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>钩头飞出、挂住后才牵引。游戏逻辑只按地图 tick 推进，绘制不负责命中。</summary>
public sealed class MapComponent_VolunGrapples : MapComponent
{
    private List<Hook> hooks = new();

    public MapComponent_VolunGrapples(Map map) : base(map) { }

    internal void Launch(Pawn caster, Thing target, float range, CompProperties_AbilityVolunGrapple props)
    {
        hooks.Add(new Hook(caster, target, range, props));
        SoundDefOf.TrapSpring.PlayAt(caster.Position, map);
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref hooks, "hooks", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            hooks ??= new();
            hooks.RemoveAll(h => h == null);
        }
    }

    public override void MapComponentTick()
    {
        for (int i = hooks.Count - 1; i >= 0; i--)
        {
            if (hooks[i].Tick(map)) hooks.RemoveAt(i);
        }
    }

    public override void MapComponentDraw()
    {
        foreach (Hook hook in hooks) hook.Draw();
    }

    internal bool TryGetAim(Pawn pawn, out float angle)
    {
        foreach (Hook hook in hooks)
        {
            if (hook.TryAim(pawn, out angle)) return true;
        }
        angle = 0f;
        return false;
    }

    private sealed class Hook : IExposable
    {
        private const int LatchTicks = 5;
        private enum Phase { Outbound, Pulling, Returning }
        private Phase phase;
        private Pawn caster;
        private Thing target;
        private PawnFlyer flyer;
        private IntVec3 origin, anchor;
        private Vector3 tip;
        private int age, flightTicks, stabDamage;
        private float range, armorPenetration;
        private bool rescue, wasDrafted;

        public Hook() { }

        internal Hook(Pawn caster, Thing target, float range, CompProperties_AbilityVolunGrapple props)
        {
            this.caster = caster;
            this.target = target;
            this.range = range;
            stabDamage = props.stabDamage;
            armorPenetration = props.armorPenetration;
            wasDrafted = caster.Drafted;
            rescue = target is Pawn pawn && CompAbilityEffect_VolunGrapple.Friendly(caster, pawn);
            origin = caster.Position;
            // 多格建筑钩住近侧的可见外壁，牵引时另行复查外圈的实际落点。
            anchor = target is Building building ? WallAnchor(building) : target.Position;
            tip = origin.ToVector3Shifted();
            flightTicks = Mathf.Clamp(Mathf.CeilToInt(origin.DistanceTo(anchor)), 9, 30);
        }

        private IntVec3 WallAnchor(Building building)
        {
            IntVec3 best = IntVec3.Invalid;
            int distance = int.MaxValue;
            foreach (IntVec3 cell in building.OccupiedRect().EdgeCells)
            {
                int d = origin.DistanceToSquared(cell);
                if (d < distance && GenSight.LineOfSight(origin, cell, caster.Map, skipFirstCell: true))
                {
                    best = cell;
                    distance = d;
                }
            }
            return best;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref phase, "phase");
            Scribe_References.Look(ref caster, "caster");
            Scribe_References.Look(ref target, "target");
            Scribe_References.Look(ref flyer, "flyer");
            Scribe_Values.Look(ref origin, "origin");
            Scribe_Values.Look(ref anchor, "anchor");
            Scribe_Values.Look(ref tip, "tip");
            Scribe_Values.Look(ref age, "age");
            Scribe_Values.Look(ref flightTicks, "flightTicks");
            Scribe_Values.Look(ref stabDamage, "stabDamage");
            Scribe_Values.Look(ref range, "range");
            Scribe_Values.Look(ref armorPenetration, "armorPenetration");
            Scribe_Values.Look(ref rescue, "rescue");
            Scribe_Values.Look(ref wasDrafted, "wasDrafted");
        }

        private bool TrackTarget(Map map)
        {
            if (!CompAbilityEffect_VolunGrapple.Eligible(caster, target) || caster.Map != map
                || caster.Position != origin || caster.stances?.stunner?.Stunned == true
                || (wasDrafted && !caster.Drafted) || caster.InMentalState
                || !ScrapMilianUtility.HasEquippedWeapon(caster, VolunDefOf.Volun_Weapon_ScrapHarpoonGun))
                return false;

            if (target is Pawn pawn)
            {
                // 可跟随正常走动，但不能追过传送、转变敌我关系或隔墙生效。
                if (!anchor.AdjacentTo8WayOrInside(pawn.Position)
                    || rescue != CompAbilityEffect_VolunGrapple.Friendly(caster, pawn)) return false;
                anchor = pawn.Position;
            }
            else if (!target.OccupiedRect().Contains(anchor)) return false;
            return origin.InHorDistOf(anchor, range)
                && GenSight.LineOfSight(origin, anchor, map, skipFirstCell: true);
        }

        internal bool Tick(Map map)
        {
            if (caster == null || caster.Dead) return true;
            if (phase == Phase.Pulling)
                return flyer == null || !flyer.Spawned || flyer.Map != map || flyer.FlyingPawn == null
                    || (flyer.FlyingPawn != caster && (!caster.Spawned || caster.Map != map));
            if (!caster.Spawned || caster.Map != map) return true;

            if (phase == Phase.Outbound && !TrackTarget(map))
            {
                target = null;
                phase = Phase.Returning;
            }
            if (phase == Phase.Returning)
            {
                Vector3 end = caster.Position.ToVector3Shifted();
                tip = Vector3.MoveTowards(tip, end, 1.6f);
                return tip == end;
            }

            age++;
            Vector3 aim = target is Pawn pawn ? ScrapMovementUtility.MovementPosition(pawn) : anchor.ToVector3Shifted();
            tip = Vector3.Lerp(origin.ToVector3Shifted(), aim, Mathf.Clamp01(age / (float)flightTicks));
            if (age == flightTicks)
            {
                FleckMaker.ThrowMicroSparks(tip, map);
                ScrapSounds.Metal_Drop.PlayAt(anchor, map, 0.55f);
            }
            if (age < flightTicks + LatchTicks) return false;

            // 先退出可结算状态。挂钩后存读档、目标受伤倒地或未找到落点都不会二次命中。
            phase = Phase.Returning;
            flyer = CompAbilityEffect_VolunGrapple.Pull(caster, target, stabDamage, armorPenetration);
            target = null;
            if (flyer != null) phase = Phase.Pulling;
            return false;
        }

        internal bool TryAim(Pawn pawn, out float angle)
        {
            angle = 0f;
            if (caster != pawn || !caster.Spawned) return false;
            Vector3 end = phase == Phase.Pulling && flyer?.Spawned == true ? flyer.DrawPos : tip;
            Vector3 delta = end - caster.DrawPos;
            if (delta.MagnitudeHorizontalSquared() < 0.01f) return false;
            angle = delta.AngleFlat();
            return true;
        }

        internal void Draw()
        {
            if (caster == null) return;
            Vector3 from;
            Vector3 to = tip;
            if (phase == Phase.Pulling)
            {
                if (flyer?.Spawned != true || flyer.FlyingPawn == null) return;
                if (flyer.FlyingPawn == caster) from = flyer.DrawPos;
                else
                {
                    if (!caster.Spawned) return;
                    from = caster.DrawPos;
                    to = flyer.DrawPos;
                }
            }
            else
            {
                if (!caster.Spawned) return;
                from = caster.DrawPos;
            }
            float bite = phase == Phase.Pulling ? 1f : phase == Phase.Returning ? 0f
                : Mathf.Clamp01((age - flightTicks) / (float)LatchTicks);
            bool fromGun = caster.Spawned && PawnRenderUtility.CarryWeaponOpenly(caster)
                && ScrapMilianUtility.HasEquippedWeapon(caster, VolunDefOf.Volun_Weapon_ScrapHarpoonGun);
            DrawHook(from, to, bite, fromGun ? 0.75f : 0.14f);
        }
    }

    // x/z 是地图平面。钢索和双爪画在人物与建筑前、迷雾后，y 只控制各层遮挡。
    private static void DrawHook(Vector3 from, Vector3 to, float bite, float muzzleOffset)
    {
        from.y = to.y = AltitudeLayer.MoteOverhead.AltitudeFor();
        float length = (to - from).magnitude;
        if (length < 0.08f) return;
        Vector3 forward = (to - from) / length;
        Vector3 side = new Vector3(-forward.z, 0f, forward.x);
        Vector3 layer = Altitudes.AltIncVect;
        Material outline = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.04f, 0.07f, 0.1f));
        Material wire = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.21f, 0.93f, 1f));
        Material steel = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.85f, 0.89f, 0.93f));
        Vector3 collar = to - forward * 0.38f;
        if (length > muzzleOffset + 0.38f)
        {
            Vector3 muzzle = from + forward * muzzleOffset;
            Vector3 prev = muzzle;
            // 离膛时留一点松弛，爪尖闭合时绷直，收索时跟随飞行体缩短。
            float bow = Mathf.Min(0.32f, length * 0.035f) * (1f - bite);
            int segments = bow > 0f ? 6 : 1;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 p = Vector3.Lerp(muzzle, collar, t) + side * (4f * t * (1f - t) * bow);
                GenDraw.DrawLineBetween(prev, p, outline, 0.13f);
                GenDraw.DrawLineBetween(prev + layer, p + layer, wire, 0.058f);
                prev = p;
            }
        }

        Vector3 joint = collar + layer * 2f;
        GenDraw.DrawLineBetween(joint - forward * 0.17f, joint + forward * 0.17f, outline, 0.32f);
        GenDraw.DrawLineBetween(joint - forward * 0.11f + layer, joint + forward * 0.11f + layer, wire, 0.18f);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 flank = side * sign;
            Vector3 elbow = joint + flank * (0.35f - 0.12f * bite) + forward * 0.14f;
            Vector3 prong = joint + flank * (0.24f - 0.21f * bite) + forward * 0.48f;
            GenDraw.DrawLineBetween(joint, elbow, outline, 0.19f);
            GenDraw.DrawLineBetween(elbow, prong, outline, 0.16f);
            GenDraw.DrawLineBetween(joint + layer, elbow + layer, steel, 0.11f);
            GenDraw.DrawLineBetween(elbow + layer, prong + layer, steel, 0.09f);
        }
    }
}
