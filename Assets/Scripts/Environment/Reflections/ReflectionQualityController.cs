using System.Collections.Generic;
using System.Linq;
using JuegoCriminal.Environment;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JuegoCriminal.Core
{
    // Coordinates fixed scene zones and the global sky. No player-following probe.
    public sealed class ReflectionQualityController : MonoBehaviour
    {
        private readonly Dictionary<ReflectionZone, BlendedReflectionCapture> zones = new();
        private readonly List<ReflectionZone> removed = new();
        private BlendedReflectionCapture sky;
        private Texture previousReflection;
        private DefaultReflectionMode previousMode;
        private int ownerScene;
        private int quality = -1;
        private float nextScan;
        [SerializeField,Range(1,6)] private int nearbyZoneBudget=3;
        [SerializeField,Min(1)] private float nearbyDistance=20;
        [SerializeField,Min(.1f)] private float captureSpacing=.75f;
        private float nextCapture;
        private readonly HashSet<ReflectionZone> selected=new();
        private readonly Dictionary<ReflectionZone,float> lastSelected=new();
        private readonly Dictionary<ReflectionZone,float> priorities=new();
        public int LiveZoneCount=>zones.Count;
        public int SelectedZoneCount=>selected.Count;

        public static int ResolutionFor(int quality) => quality <= 0 ? 0 : quality == 1 ? 128 : quality == 2 ? 256 : 512;
        public static float IntervalFor(int quality) => quality <= 0 ? float.PositiveInfinity : quality == 1 ? 5f : quality == 2 ? 2f : 0.5f;
        public static int ZoneBudgetFor(int quality,int baseline=3)=>quality<=0?0:Mathf.Max(1,baseline)+Mathf.Clamp(quality-1,0,2)*2;
        public static float SelectionScore(ReflectionZone zone,Vector3[] observers,ReflectionZone[] occupied)
        {
            var bounds=new Bounds(zone.transform.position,zone.Size);
            float distance=observers.Min(p=>bounds.SqrDistance(p));
            if(distance<.001f)return -10000+observers.Min(p=>(p-zone.CapturePosition).sqrMagnitude)*.001f;
            // Prewarm touching rooms on this storey without enlarging probe influence.
            bool adjacent=occupied.Any(other=>other!=zone && Mathf.Abs(other.transform.position.y-zone.transform.position.y)<1f &&
                bounds.SqrDistance(new Bounds(other.transform.position,other.Size).ClosestPoint(bounds.center))<.25f);
            return (adjacent?-1000:0)+distance;
        }

        private void OnEnable() => SceneManager.activeSceneChanged += ActiveSceneChanged;
        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= ActiveSceneChanged;
            Release();
        }
        private void ActiveSceneChanged(Scene previous, Scene current) => Release();
        public void InvalidateAfterLightingPreparation() => Release();

        private void LateUpdate()
        {
            if(LoadingShaderPreparation.IsPreparing || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            if (quality != VideoSettings.Reflections)
            {
                Release();
                quality = VideoSettings.Reflections;
            }
            if (quality <= 0 || Time.timeScale <= 0f) return;
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .2f;
                if (sky == null && FindFirstObjectByType<DayNightCycle>() != null)
                {
                    previousReflection = RenderSettings.customReflectionTexture;
                    previousMode = RenderSettings.defaultReflectionMode;
                    ownerScene = SceneManager.GetActiveScene().handle;
                    sky = new BlendedReflectionCapture(transform, "Global Sky", Vector3.zero,
                        128, 0, 10f, null, previousReflection);
                }
                // Local/split-screen cameras share a single bounded GPU budget.
                // Reflection/preview cameras must never select additional rooms.
                var observers=Camera.allCameras.Where(c=>c.isActiveAndEnabled&&c.cameraType==CameraType.Game&&c.targetTexture==null)
                    .Select(c=>c.transform.position).ToArray();
                selected.Clear();
                priorities.Clear();
                var candidates=FindObjectsByType<ReflectionZone>(FindObjectsSortMode.None).Where(z=>z.isActiveAndEnabled).ToArray();
                var occupied=candidates.Where(z=>observers.Any(p=>new Bounds(z.transform.position,z.Size).Contains(p))).ToArray();
                int budget=ZoneBudgetFor(quality,nearbyZoneBudget);
                if(observers.Length>0)
                    foreach(var zone in candidates
                        .Select(z=>new {zone=z,score=SelectionScore(z,observers,occupied)})
                        .Where(z=>z.score<=nearbyDistance*nearbyDistance).OrderBy(z=>z.score).ThenBy(z=>z.zone.GetInstanceID()).Take(budget))
                    {selected.Add(zone.zone);priorities[zone.zone]=zone.score;}
                foreach(var zone in selected)lastSelected[zone]=Time.unscaledTime;
                // Finish in-flight work before disposal; never destroy a cubemap
                // that Unity is still rendering. At most one extra zone can drain.
                removed.Clear();
                var cached=zones.Keys.Where(z=>z&&!selected.Contains(z)).OrderByDescending(z=>lastSelected.TryGetValue(z,out var time)?time:0).ToArray();
                foreach(var entry in zones)
                    if(!entry.Value.Capturing && (!entry.Key || (!selected.Contains(entry.Key) &&
                        (System.Array.IndexOf(cached,entry.Key)>=budget || !lastSelected.TryGetValue(entry.Key,out var time) || Time.unscaledTime-time>15f))))
                    {entry.Value.Dispose();removed.Add(entry.Key);}
                foreach(var zone in removed){zones.Remove(zone);lastSelected.Remove(zone);}
                foreach (ReflectionZone zone in selected)
                {
                    if (!zone.isActiveAndEnabled || zones.ContainsKey(zone)) continue;
                    zones.Add(zone, new BlendedReflectionCapture(zone.transform, zone.name,
                        zone.CapturePosition, Mathf.Min(ResolutionFor(quality), zone.MaxResolution),
                        zone.ReflectedLayers, zone.CaptureDistance, zone,
                        sky != null && sky.Ready ? sky.Output : RenderSettings.customReflectionTexture));
                }
            }
            if (sky != null)
            {
                if(sky.Tick(Mathf.Max(5f,IntervalFor(quality)),2f,Time.unscaledTime>=nextCapture && !zones.Any(z=>selected.Contains(z.Key)&&!z.Value.Ready)))nextCapture=Time.unscaledTime+captureSpacing;
                if (sky.Ready)
                {
                    RenderSettings.customReflectionTexture = sky.Output;
                    RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                }
            }
            removed.Clear();
            foreach (var entry in zones.OrderBy(e=>e.Value.Ready?1:0).ThenBy(e=>priorities.TryGetValue(e.Key,out var score)?score:float.PositiveInfinity))
            {
                if (entry.Key == null || !entry.Key.isActiveAndEnabled)
                {
                    entry.Value.Dispose();
                    removed.Add(entry.Key);
                    continue;
                }
                entry.Value.UpdateZone(entry.Key);
                if(entry.Value.Tick(Mathf.Max(5f,Mathf.Max(IntervalFor(quality), entry.Key.RefreshInterval)), entry.Key.TransitionSeconds,
                    selected.Contains(entry.Key)&&Time.unscaledTime>=nextCapture))nextCapture=Time.unscaledTime+captureSpacing;
            }
            foreach (ReflectionZone zone in removed) zones.Remove(zone);
        }

        private void Release()
        {
            if (sky != null && RenderSettings.customReflectionTexture == sky.Output)
            {
                bool sameScene = ownerScene == SceneManager.GetActiveScene().handle;
                RenderSettings.customReflectionTexture = sameScene ? previousReflection : null;
                RenderSettings.defaultReflectionMode = sameScene ? previousMode : DefaultReflectionMode.Skybox;
            }
            sky?.Dispose();
            sky = null;
            foreach (var capture in zones.Values) capture.Dispose();
            zones.Clear();
            selected.Clear();lastSelected.Clear();priorities.Clear();nextCapture=0;
            nextScan = 0f;
        }
    }
}
