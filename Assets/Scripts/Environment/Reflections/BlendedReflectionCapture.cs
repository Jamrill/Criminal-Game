using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoCriminal.Core
{
    // Capture and display are separate: incomplete cubemap faces are never shown.
    internal sealed class BlendedReflectionCapture : IDisposable
    {
        private static BlendedReflectionCapture captureOwner;
        private readonly ReflectionProbe capture;
        private readonly ReflectionProbe display;
        private readonly RenderTexture previous;
        private readonly RenderTexture next;
        public RenderTexture Output { get; }
        public bool Ready { get; private set; }
        private int renderId = -1;
        private float nextCapture;
        private float blendElapsed;
        private bool blending;
        private float nextBlend;
        public bool Capturing=>renderId>=0;
        private bool failed;
        private bool geometryChangedDuringCapture;
        private bool roomZone;
        private Vector3 zonePosition, zoneSize, capturePosition;

        public BlendedReflectionCapture(Transform parent, string name, Vector3 position,
            int resolution, int mask, float farClip, ReflectionZone zone, Texture seed)
        {
            previous = NewCube(resolution, name + " Previous");
            next = NewCube(resolution, name + " Next");
            Output = NewCube(resolution, name + " Blended");
            var go = new GameObject(name + " Capture (runtime)");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.identity);
            capture = go.AddComponent<ReflectionProbe>();
            capture.mode = ReflectionProbeMode.Realtime;
            capture.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            capture.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            capture.resolution = resolution;
            capture.hdr = true;
            capture.cullingMask = mask;
            capture.nearClipPlane = 0.1f;
            capture.farClipPlane = farClip;
            capture.clearFlags = ReflectionProbeClearFlags.Skybox;
            capture.size = Vector3.one;
            // Move only the influence volume away; retain the real capture origin.
            capture.center = new Vector3(0f, -100000f, 0f);
            go.SetActive(true);

            if (zone != null)
            {
                var visual = new GameObject(name + " Reflection (runtime)");
                visual.SetActive(false);
                visual.transform.SetParent(parent, false);
                visual.transform.SetPositionAndRotation(position, Quaternion.identity);
                display = visual.AddComponent<ReflectionProbe>();
                display.mode = ReflectionProbeMode.Custom;
                display.size = zone.Size;
                display.center = zone.transform.position - position;
                display.blendDistance = zone.BlendDistance;
                display.boxProjection = zone.BoxProjection;
                display.importance = zone.Importance;
                display.customBakedTexture = Output;
                visual.SetActive(true);
                display.enabled = false;
                UpdateZone(zone);
            }
            // A zone must first capture its own surroundings. Seeding an interior
            // with the global sky publishes an exterior reflection inside the room
            // and then blends it away, particularly visible on walls and floors.
            if (zone == null && seed != null && seed.dimension == TextureDimension.Cube && seed.width == resolution)
            {
                Ready = ReflectionProbe.BlendCubemap(seed, seed, 0f, Output);
                if (display != null) display.enabled = Ready;
            }
        }

        public void UpdateZone(ReflectionZone zone)
        {
            if(!zone || !display)return;
            bool changed=zonePosition!=zone.transform.position || zoneSize!=zone.Size || capturePosition!=zone.CapturePosition || roomZone!=zone.IsRoom;
            roomZone=zone.IsRoom;
            zonePosition=zone.transform.position;zoneSize=zone.Size;capturePosition=zone.CapturePosition;
            // Probe size is world-space, irrespective of the zone's parent scale.
            SetWorldTransform(capture.transform,capturePosition);
            SetWorldTransform(display.transform,capturePosition);
            display.size=zoneSize;display.center=zonePosition-capturePosition;
            display.blendDistance=zone.BlendDistance;display.boxProjection=zone.BoxProjection;display.importance=zone.Importance;
            capture.cullingMask=zone.ReflectedLayers;capture.farClipPlane=zone.CaptureDistance;
            if(changed)
            {
                nextCapture=0;
                if(renderId>=0)geometryChangedDuringCapture=true;
                if(zone.IsRoom)
                {
                    // A disabled room probe falls back to the outdoor probes.
                    // Publish a neutral local cubemap until this geometry has a
                    // complete capture; never move the previous room's image.
                    Ready=false;blending=false;nextBlend=0;
                    ClearOutput();
                    display.enabled=true;
                }
            }
        }

        private void ClearOutput()
        {
            var active=RenderTexture.active;
            try
            {
                for(int face=0;face<6;face++)
                {
                    Graphics.SetRenderTarget(Output,0,(CubemapFace)face);
                    GL.Clear(false,true,Color.black);
                }
                Output.GenerateMips();
                Output.IncrementUpdateCount();
            }
            finally { RenderTexture.active=active; }
        }

        static void SetWorldTransform(Transform target,Vector3 position)
        {
            target.SetPositionAndRotation(position,Quaternion.identity);
            var scale=target.parent?target.parent.lossyScale:Vector3.one;
            target.localScale=new Vector3(1f/Mathf.Max(.0001f,Mathf.Abs(scale.x)),
                1f/Mathf.Max(.0001f,Mathf.Abs(scale.y)),1f/Mathf.Max(.0001f,Mathf.Abs(scale.z)));
        }

        public bool Tick(float interval, float duration, bool allowCapture=true)
        {
            if (failed) return false;
            if (renderId >= 0)
            {
                if (!capture.IsFinishedRendering(renderId)) return false;
                renderId = -1;
                captureOwner = null;
                if(geometryChangedDuringCapture)
                {
                    // The completed cubemap belongs to the previous room geometry.
                    geometryChangedDuringCapture=false;nextCapture=0;
                }
                else
                {
                    if (!Ready)
                    {
                        Graphics.CopyTexture(next, Output);
                        Output.IncrementUpdateCount();
                        Ready = true;
                        if (display != null) display.enabled = true;
                    }
                    else
                    {
                        Graphics.CopyTexture(Output, previous);
                        blending = true;
                        blendElapsed = 0f;
                    }
                    nextCapture = Time.time + interval;
                }
            }
            if (blending)
            {
                blendElapsed += Time.deltaTime;
                if(Time.unscaledTime<nextBlend)return false;
                nextBlend=Time.unscaledTime+.1f;
                float t = Mathf.Clamp01(blendElapsed / Mathf.Max(0.2f, duration));
                if (!ReflectionProbe.BlendCubemap(previous, next, Mathf.SmoothStep(0f, 1f, t), Output))
                {
                    failed = true;
                    Debug.LogWarning("Reflection crossfade unsupported; keeping the last capture.", capture);
                    return false;
                }
                blending = t < 1f;
                Output.IncrementUpdateCount();
            }
            if (allowCapture && !blending && captureOwner == null && Time.time >= nextCapture)
            {
                captureOwner = this;
                renderId = capture.RenderProbe(next);
                if (renderId < 0)
                {
                    captureOwner = null;
                    nextCapture = Time.time + interval;
                }
                else return true;
            }
            return false;
        }

        private static RenderTexture NewCube(int resolution, string name)
        {
            var texture = new RenderTexture(resolution, resolution, 0, RenderTextureFormat.ARGBHalf)
            {
                name = name, dimension = TextureDimension.Cube,
                useMipMap = true, autoGenerateMips = false, hideFlags = HideFlags.DontSave
            };
            texture.Create();
            return texture;
        }

        public void Dispose()
        {
            if (captureOwner == this) captureOwner = null;
            if (display != null) { display.enabled = false; UnityEngine.Object.Destroy(display.gameObject); }
            if (capture != null) { capture.enabled = false; UnityEngine.Object.Destroy(capture.gameObject); }
            // Destroy at frame end; do not synchronously release active render targets.
            UnityEngine.Object.Destroy(previous);
            UnityEngine.Object.Destroy(next);
            UnityEngine.Object.Destroy(Output);
        }
    }
}
