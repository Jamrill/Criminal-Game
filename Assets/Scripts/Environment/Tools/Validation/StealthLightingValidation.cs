#if UNITY_EDITOR
using System;
using System.Reflection;
using JuegoCriminal.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static class StealthLightingValidation
{
    public static void RenderComparison()
    {
        Run();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", new Color(.65f, .65f, .65f));
        material.SetFloat("_Smoothness", 0);
        void Box(Vector3 position, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.position = position;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
        }
        // Open-front covered room and an identical object outside its roof.
        Box(new Vector3(0, -.2f, 4), new Vector3(30, .4f, 30));
        Box(new Vector3(-4, 2, 4), new Vector3(.3f, 4, 8));
        Box(new Vector3(4, 2, 4), new Vector3(.3f, 4, 8));
        Box(new Vector3(0, 2, 8), new Vector3(8, 4, .3f));
        Box(new Vector3(0, 4, 4), new Vector3(8.3f, .3f, 8.3f));
        Box(new Vector3(0, .75f, 4), Vector3.one * 1.5f);
        Box(new Vector3(-7, .75f, 2), Vector3.one * 1.5f);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.shadows = LightShadows.Hard;
        sun.shadowBias = 0; sun.shadowNormalBias = 0; sun.shadowNearPlane = .1f;
        sun.gameObject.AddComponent<UniversalAdditionalLightData>().usePipelineSettings = false;
        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional; moon.color = new Color(.55f, .68f, 1);
        var cycle = new GameObject("Cycle").AddComponent<DayNightCycle>();
        cycle.Configure(sun, moon, null);
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black; camera.nearClipPlane = .1f; camera.farClipPlane = 60;
        camera.transform.position = new Vector3(-10, 5, -14);
        camera.transform.LookAt(new Vector3(-1, 1.5f, 3));
        var target = new RenderTexture(960, 540, 24);
        camera.targetTexture = target;
        RenderSettings.skybox = null; RenderSettings.reflectionIntensity = 0; RenderSettings.fog = false;
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
        ShaderUtil.allowAsyncCompilation = false;
        System.IO.Directory.CreateDirectory("Documentation/StealthLighting");
        try
        {
            var settings = new SerializedObject(cycle);
            foreach (bool previous in new[] { true, false })
            {
                settings.FindProperty("dayAmbientFill").floatValue = previous ? 1 : .35f;
                settings.FindProperty("nightAmbientFill").floatValue = previous ? 1 : .12f;
                settings.FindProperty("moonIntensity").floatValue = previous ? .16f : .025f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                moon.shadows = previous ? LightShadows.None : LightShadows.Hard;
                foreach (float hour in new[] { 12f, 0f })
                {
                    Apply(cycle, hour);
                    camera.Render(); camera.Render();
                    var old = RenderTexture.active;
                    RenderTexture.active = target;
                    var texture = new Texture2D(960, 540, TextureFormat.RGB24, false);
                    try
                    {
                        texture.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); texture.Apply();
                        System.IO.File.WriteAllBytes($"Documentation/StealthLighting/{(previous ? "Before" : "After")}_{hour}.png", texture.EncodeToPNG());
                    }
                    finally { RenderTexture.active = old; Object.DestroyImmediate(texture); }
                }
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            camera.targetTexture = null; Object.DestroyImmediate(target); Object.DestroyImmediate(material);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
        Debug.Log("STEALTH_LIGHTING_RENDER_OK");
    }

    static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        Debug.Log("STEALTH_LIGHTING_PASS " + label);
    }

    static void Apply(DayNightCycle cycle, float hour)
    {
        typeof(DayNightCycle).GetMethod("ApplyLighting", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(cycle, new object[] { (float?)hour });
    }

    public static void Run()
    {
        // Inspect the real scene without saving it or loading player saves.
        EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var cycle = Object.FindFirstObjectByType<DayNightCycle>();
        Check(cycle, "World has day/night controller");
        var serialized = new SerializedObject(cycle);
        var sun = (Light)serialized.FindProperty("sun").objectReferenceValue;
        var moon = (Light)serialized.FindProperty("moon").objectReferenceValue;
        Check(sun && moon, "World has both celestial lights");
        Check(serialized.FindProperty("moonIntensity").floatValue <= .03f, "World uses dim moonlight");
        cycle.Configure(sun, moon, null);
        Check(moon.shadows != LightShadows.None && moon.shadowStrength == 1,
            "Moon casts opaque enclosure shadows");
        Check(!moon.GetComponent<UniversalAdditionalLightData>().usePipelineSettings,
            "Moon uses enclosure-safe shadow bias");

        Apply(cycle, 12);
        Color day = RenderSettings.ambientSkyColor;
        Check(RenderSettings.sun == sun && sun.enabled && !moon.enabled, "Sun is main daylight source");
        Check(Mathf.Abs(sun.intensity - 1.15f) < .001f, "Direct daylight preserved");
        Check(day.maxColorComponent < .23f, "Daytime diffuse fill subdued");

        Apply(cycle, 0);
        Check(RenderSettings.sun == moon && moon.enabled && !sun.enabled, "Moon is main shadowed night source");
        Check(moon.intensity <= .03f, "Night direct light is subdued");
        Check(RenderSettings.ambientSkyColor.maxColorComponent < .01f, "Night diffuse fill nearly dark");
        Check(RenderSettings.ambientSkyColor.grayscale < day.grayscale * .1f, "Night substantially darker than day");
        Check(RenderSettings.ambientMode == AmbientMode.Trilight, "No sky-derived diffuse ambient override");

        float clock = cycle.CurrentHour;
        for (int step = 0; step < 288; step++)
        {
            Apply(cycle, step / 12f);
            Check(!(sun.enabled && moon.enabled), "One shadowed directional source at " + step / 12f);
            Check(RenderSettings.sun == (sun.enabled ? sun : moon.enabled ? moon : null),
                "Main light follows active source");
        }
        Check(cycle.CurrentHour == clock, "Lighting previews do not advance game clock");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Debug.Log("STEALTH_LIGHTING_VALIDATION_OK");
    }
}
#endif
