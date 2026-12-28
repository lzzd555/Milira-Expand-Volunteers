using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// 弹包出膛后独立于施法者，按地图 tick 分裂并落地。绘制只读进度，切地图或暂停不会跳过结算。
/// </summary>
public sealed class MapComponent_VolunDeployments : MapComponent
{
    private List<Deployment> shots = new();

    public MapComponent_VolunDeployments(Map map) : base(map) { }

    internal void Launch(AbilityDef def, Pawn caster, IntVec3 center)
    {
        shots.Add(new Deployment(def, caster.Position, center, caster.Faction));
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref shots, "shots", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            shots ??= new();
            shots.RemoveAll(s => s == null);
        }
    }

    public override void MapComponentTick()
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            if (shots[i].Tick(map)) shots.RemoveAt(i);
        }
    }

    public override void MapComponentDraw()
    {
        foreach (Deployment shot in shots) shot.Draw();
    }

    private sealed class Deployment : IExposable
    {
        private const int SpreadTicks = 16;
        private const int FadeTicks = 24;
        private AbilityDef ability;
        private IntVec3 origin, center;
        private Faction owner;
        private int age;
        private List<IntVec3> mineCells;

        private int flightTicks;
        private CompProperties_AbilityVolunNetcast net;
        private CompProperties_AbilityVolunClusterMines mines;

        public Deployment() { }

        internal Deployment(AbilityDef ability, IntVec3 origin, IntVec3 center, Faction owner)
        {
            this.ability = ability;
            this.origin = origin;
            this.center = center;
            this.owner = owner;
            Initialize();
        }

        private void Initialize()
        {
            flightTicks = Mathf.Clamp(Mathf.CeilToInt(origin.DistanceTo(center) * 0.85f), 12, 30);
            net = ability?.comps.OfType<CompProperties_AbilityVolunNetcast>().FirstOrDefault();
            mines = ability?.comps.OfType<CompProperties_AbilityVolunClusterMines>().FirstOrDefault();
        }

        public void ExposeData()
        {
            Scribe_Defs.Look(ref ability, "ability");
            Scribe_Values.Look(ref origin, "origin");
            Scribe_Values.Look(ref center, "center");
            Scribe_References.Look(ref owner, "owner");
            Scribe_Values.Look(ref age, "age");
            Scribe_Collections.Look(ref mineCells, "mineCells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars) Initialize();
        }

        internal bool Tick(Map map)
        {
            if ((net == null && mines == null) || !center.InBounds(map)) return true;

            int elapsed = ++age - flightTicks;
            if (elapsed == 0)
            {
                if (mines != null)
                    mineCells = CompAbilityEffect_VolunClusterMines.Scatter(map, center, mines);
                ScrapSounds.GasPack_Deploy.PlayAt(center, map);
                FleckMaker.ThrowMicroSparks(center.ToVector3Shifted(), map);
            }
            // 只在落地的这一 tick 结算。网在随后淡出时存读档也不会刷新禁移时间。
            if (elapsed == SpreadTicks)
            {
                if (net != null) CompAbilityEffect_VolunNetcast.Land(map, center, net);
                else if (mineCells != null) CompAbilityEffect_VolunClusterMines.Land(map, center, mineCells, owner, mines);
            }
            return elapsed >= SpreadTicks + (net != null ? FadeTicks : 0);
        }

        internal void Draw()
        {
            Vector3 target = center.ToVector3Shifted();
            target.y = AltitudeLayer.MoteOverhead.AltitudeFor();
            int elapsed = age - flightTicks;
            if (elapsed < 0)
            {
                Vector3 start = origin.ToVector3Shifted();
                start.y = target.y;
                DrawShell(start, target, age / (float)flightTicks, net != null);
                return;
            }

            float t = Mathf.Clamp01(elapsed / (float)SpreadTicks);
            if (net != null)
            {
                float fade = Mathf.Clamp01((elapsed - SpreadTicks) / (float)FadeTicks);
                DrawNet(target, Mathf.Max(0.3f, net.radius * t * (2f - t)), fade);
            }
            else if (mineCells != null)
            {
                ThingDef mine = VolunDefOf.Volun_ScrapClusterMine;
                Graphic graphic = mine.graphicData.Graphic;
                Material streak = SolidColorMaterials.SimpleSolidColorMaterial(new Color(1f, 0.67f, 0.19f, 0.84f));
                foreach (IntVec3 cell in mineCells)
                {
                    Vector3 end = cell.ToVector3Shifted();
                    end.y = target.y;
                    Vector3 pos = Arc(target, end, t, 0.9f);
                    if (elapsed > 0)
                    {
                        Vector3 tail = Arc(target, end, Mathf.Max(0f, t - 0.18f), 0.9f);
                        GenDraw.DrawLineBetween(tail, pos, streak, 0.1f);
                    }
                    DrawShadow(Vector3.Lerp(target, end, t));
                    graphic.DrawFromDef(pos + Altitudes.AltIncVect, Rot4.North, mine, (cell.x % 2 == 0 ? 360f : -360f) * t);
                }
            }
        }

        // 俯视投影：用屏幕纵向偏移表现弹道高度，y 仅决定渲染层。
        private static Vector3 Arc(Vector3 a, Vector3 b, float t, float height) =>
            Vector3.Lerp(a, b, t) + Vector3.forward * (4f * t * (1f - t) * height);

        private static void DrawShadow(Vector3 ground)
        {
            ground.y = AltitudeLayer.Shadows.AltitudeFor();
            GenDraw.DrawLineBetween(ground - Vector3.right * 0.25f, ground + Vector3.right * 0.25f,
                SolidColorMaterials.SimpleSolidColorMaterial(new Color(0f, 0f, 0f, 0.35f)), 0.28f);
        }

        private static void DrawShell(Vector3 start, Vector3 end, float t, bool isNet)
        {
            DrawShadow(Vector3.Lerp(start, end, t));
            Material trail = SolidColorMaterials.SimpleSolidColorMaterial(
                isNet ? new Color(0.22f, 0.88f, 1f, 0.85f) : new Color(1f, 0.63f, 0.18f, 0.9f));
            float height = isNet ? 1.2f : 2.3f;
            Vector3 tip = Arc(start, end, t, height);
            Vector3 mid = Arc(start, end, Mathf.Max(0f, t - 0.055f), height);
            Vector3 tail = Arc(start, end, Mathf.Max(0f, t - 0.13f), height);
            Vector3 dir = (tip - mid).sqrMagnitude > 0.0001f ? (tip - mid).normalized : Vector3.forward;
            GenDraw.DrawLineBetween(tail, mid, trail, 0.08f);
            GenDraw.DrawLineBetween(mid, tip, trail, 0.16f);
            GenDraw.DrawLineBetween(tip - dir * 0.36f, tip + dir * 0.36f,
                SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.13f, 0.15f, 0.21f)), 0.46f);
            tip += Altitudes.AltIncVect;
            GenDraw.DrawLineBetween(tip - dir * 0.28f, tip + dir * 0.23f, trail, 0.28f);
            GenDraw.DrawLineBetween(tip + dir * 0.23f, tip + dir * 0.37f,
                SolidColorMaterials.SimpleSolidColorMaterial(Color.white), 0.24f);
        }

        private static void DrawNet(Vector3 center, float radius, float fade)
        {
            // 将两组斜线裁在圆周内；边绳和网眼共用有限档位的透明度材质。
            float alpha = Mathf.Round((1f - fade) * 12f) / 12f;
            Material cord = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.42f, 0.91f, 1f, alpha * 0.72f));
            Material rim = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.84f, 0.99f, 1f, alpha));
            Vector3 u = (Vector3.right + Vector3.forward) * 0.707107f;
            Vector3 v = (Vector3.right - Vector3.forward) * 0.707107f;
            for (int i = -6; i <= 6; i++)
            {
                float offset = i * radius / 7f;
                float half = Mathf.Sqrt(radius * radius - offset * offset);
                Vector3 a = center + offset * u;
                Vector3 b = center + offset * v;
                GenDraw.DrawLineBetween(a - v * half, a + v * half, cord, 0.064f);
                GenDraw.DrawLineBetween(b - u * half, b + u * half, cord, 0.064f);
            }
            Vector3 previous = center + Vector3.right * radius;
            for (int i = 1; i <= 24; i++)
            {
                float angle = i * Mathf.PI / 12f;
                Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                GenDraw.DrawLineBetween(previous, point, rim, 0.11f);
                previous = point;
            }
        }
    }
}
