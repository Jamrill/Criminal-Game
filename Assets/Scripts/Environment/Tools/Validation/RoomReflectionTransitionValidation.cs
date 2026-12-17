#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoCriminal.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Explicit GPU texture/state regression, not a gameplay rendering benchmark.
// Verifies native probe selection and all cubemap mips without waiting for
// realtime probe rendering in Edit mode. Never loads or writes player saves.
public static class RoomReflectionTransitionValidation
{
    const string Folder="Documentation/RoomReflectionFallback";
    static void Check(bool value,string label)
    {
        if(!value)throw new Exception(label);
        Debug.Log("REFLECTION_FALLBACK_PASS "+label);
    }
    static object Field(object target,string name)=>target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(target);
    static void Set(object target,string name,object value)=>target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(target,value);
    public static void Run()
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new Exception("GPU validation requires -force-d3d11, not -nographics");
        bool oldAsync=ShaderUtil.allowAsyncCompilation;
        bool oldReflections=QualitySettings.realtimeReflectionProbes;
        var resources=new List<Object>();
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            ShaderUtil.allowAsyncCompilation=false;
            QualitySettings.realtimeReflectionProbes=true;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
            RenderSettings.reflectionIntensity=1;RenderSettings.skybox=null;RenderSettings.fog=false;
            var exteriorTexture=new Cubemap(128,TextureFormat.RGBAHalf,true);resources.Add(exteriorTexture);
            var pixels=Enumerable.Repeat(new Color(0,1,0,1),128*128).ToArray();
            for(int face=0;face<6;face++)exteriorTexture.SetPixels(pixels,(CubemapFace)face);
            exteriorTexture.Apply(true);
            var exterior=new GameObject("Controlled green exterior reflection").AddComponent<ReflectionProbe>();
            exterior.mode=ReflectionProbeMode.Custom;exterior.customBakedTexture=exteriorTexture;
            exterior.size=Vector3.one*100;exterior.importance=0;exterior.blendDistance=0;

            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);sphere.name="Reflective test object";
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit"));resources.Add(material);
            material.SetColor("_BaseColor",Color.white);material.SetFloat("_Metallic",1);material.SetFloat("_Smoothness",.8f);
            var renderer=sphere.GetComponent<Renderer>();renderer.sharedMaterial=material;
            Directory.CreateDirectory(Folder);
            var probes=new List<ReflectionProbeBlendInfo>();renderer.GetClosestReflectionProbes(probes);
            Check(probes.Count>0&&probes[0].probe==exterior,"Unprotected room falls back to broad exterior probe");

            var zone=new GameObject("Enclosed room").AddComponent<ReflectionZone>();
            zone.ConfigureRoom(new Bounds(Vector3.zero,Vector3.one*10),Vector3.zero);
            var capture=new BlendedReflectionCapture(zone.transform,zone.name,zone.CapturePosition,128,~0,20,zone,null);
            resources.Add(capture.Output);resources.Add((Object)Field(capture,"previous"));resources.Add((Object)Field(capture,"next"));
            var display=(ReflectionProbe)Field(capture,"display");
            Check(zone.IsRoom&&!capture.Ready&&display.enabled,"Room reserves its local reflection volume before first capture");
            CheckBlack(capture.Output);
            probes.Clear();renderer.GetClosestReflectionProbes(probes);
            Check(probes.Count>0&&probes[0].probe==display,"Room probe outranks broad exterior probe");

            // Simulate an already published capture without bypassing production
            // invalidation. The asynchronous GPU capture itself is not tested here.
            Graphics.CopyTexture(exteriorTexture,capture.Output);capture.Output.IncrementUpdateCount();
            typeof(BlendedReflectionCapture).GetProperty("Ready").SetValue(capture,true);
            uint revision=capture.Output.updateCount;
            capture.UpdateZone(zone);
            Check(capture.Ready&&capture.Output.updateCount==revision,"Unchanged room keeps capture without clearing every frame");
            Set(capture,"blending",true);Set(capture,"renderId",123);
            zone.ConfigureRoom(new Bounds(Vector3.right,Vector3.one*12),Vector3.right);
            capture.UpdateZone(zone);
            Check(!capture.Ready&&display.enabled&&!(bool)Field(capture,"blending"),"Changed room invalidates old capture and crossfade");
            Check((bool)Field(capture,"geometryChangedDuringCapture"),"In-flight capture of old geometry is marked for discard");
            CheckBlack(capture.Output);
            Set(capture,"renderId",-1);

            var generic=new GameObject("Authored exterior zone").AddComponent<ReflectionZone>();
            var genericCapture=new BlendedReflectionCapture(generic.transform,generic.name,Vector3.zero,128,~0,20,generic,null);
            resources.Add(genericCapture.Output);resources.Add((Object)Field(genericCapture,"previous"));resources.Add((Object)Field(genericCapture,"next"));
            Check(!generic.IsRoom&&!((ReflectionProbe)Field(genericCapture,"display")).enabled,"Generic exterior zones retain their original fallback");

            var settings=new UnityEditor.Build.Player.ScriptCompilationSettings
            {target=BuildTarget.StandaloneWindows64,group=BuildTargetGroup.Standalone};
            var compilation=UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings,Folder);
            try{Check(compilation.assemblies!=null&&compilation.assemblies.Count>0,"Windows player scripts compile");}
            finally{compilation.typeDB?.Dispose();}
            Debug.Log("ROOM_REFLECTION_FALLBACK_OK");
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation=oldAsync;
            QualitySettings.realtimeReflectionProbes=oldReflections;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            foreach(var resource in resources)if(resource)Object.DestroyImmediate(resource);
        }
    }
    static void CheckBlack(RenderTexture cube)
    {
        var previous=RenderTexture.active;
        var pixel=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
        try
        {
            for(int face=0;face<6;face++)for(int mip=0;mip<cube.mipmapCount;mip++)
            {
                Graphics.SetRenderTarget(cube,mip,(CubemapFace)face);
                pixel.ReadPixels(new Rect(0,0,1,1),0,0);pixel.Apply();
                var color=pixel.GetPixel(0,0);
                Check(Mathf.Max(color.r,Mathf.Max(color.g,color.b))<.001f,$"Neutral cubemap face {face}, mip {mip}");
            }
        }
        finally{RenderTexture.active=previous;Object.DestroyImmediate(pixel);}
    }
}
#endif
