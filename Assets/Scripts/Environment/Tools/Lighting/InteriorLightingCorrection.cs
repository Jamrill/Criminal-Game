#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

public static class InteriorLightingCorrection
{
    public static void RenderCeilingComparison()=>RenderCeilingCore(0);
    public static void RenderCeilingAfter()=>RenderCeilingCore(1);
    static void RenderCeilingCore(int firstMode)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.gray*.015f;
        RenderSettings.skybox=null;RenderSettings.reflectionIntensity=0;RenderSettings.fog=false;
        var wall=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Wall_Building.mat");
        var floor=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Floor_Sup_Matte.mat");
        void Box(Vector3 p,Vector3 s,Material m){var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.transform.position=p;go.transform.localScale=s;go.GetComponent<Renderer>().sharedMaterial=m;}
        Box(new Vector3(0,-.1f,0),new Vector3(12,.2f,12),floor);
        Box(new Vector3(0,7.1f,0),new Vector3(12,.2f,12),floor);
        Box(new Vector3(-6,3.5f,0),new Vector3(.2f,7,12),wall);Box(new Vector3(6,3.5f,0),new Vector3(.2f,7,12),wall);
        Box(new Vector3(0,3.5f,6),new Vector3(12,7,.2f),wall);Box(new Vector3(0,3.5f,-6),new Vector3(12,7,.2f),wall);
        var lamp=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Furniture/Light_point.prefab"));lamp.transform.position=new Vector3(-2,0,-2);
        var light=lamp.GetComponentInChildren<Light>();
        var camera=new GameObject("Ceiling comparison camera").AddComponent<Camera>();camera.enabled=false;camera.transform.position=new Vector3(4,3,-4);camera.transform.LookAt(new Vector3(-2,4,3));
        camera.fieldOfView=80;camera.nearClipPlane=.1f;camera.farClipPlane=50;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
        string folder="Documentation/CeilingLight20261215";Directory.CreateDirectory(folder);
        var rt=new RenderTexture(1280,720,24);var previous=RenderTexture.active;bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
        try
        {
            camera.targetTexture=rt;
            for(int i=firstMode;i<2;i++)
            {
                if(i==0){light.type=LightType.Spot;light.spotAngle=120;light.innerSpotAngle=90;light.intensity=7;light.range=18;}
                else Tune(light);
                foreach(var renderer in lamp.GetComponentsInChildren<Renderer>())Debug.Log("CEILING_RENDERER mode="+i+" enabled="+renderer.enabled+" pos="+renderer.transform.position+" mats="+string.Join(",",renderer.sharedMaterials.Select(m=>m?m.name+":"+m.GetColor("_EmissionColor"):"NULL")));
                camera.Render();camera.Render();RenderTexture.active=rt;
                var image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
                File.WriteAllBytes(folder+(i==0?"/before.png":"/after.png"),image.EncodeToPNG());Object.DestroyImmediate(image);
            }
        }
        finally{camera.targetTexture=null;RenderTexture.active=previous;rt.Release();Object.DestroyImmediate(rt);ShaderUtil.allowAsyncCompilation=async;}
        Debug.Log("CEILING_COMPARISON_OK");
    }
    public static void ApplyCeilingFixtures()
    {
        const string scenePath="Assets/Scenes/10_World_City.unity";
        string backup="Documentation/CeilingLightBackup/"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");Directory.CreateDirectory(backup);
        File.Copy(scenePath,backup+"/10_World_City.unity");
        foreach(string name in new[]{"Light_point","Light_point_Cold"})
        {
            string path="Assets/Prefabs/Furniture/"+name+".prefab";File.Copy(path,backup+"/"+name+".prefab");
            var root=PrefabUtility.LoadPrefabContents(path);
            try{foreach(var light in root.GetComponentsInChildren<Light>())Tune(light);PrefabUtility.SaveAsPrefabAsset(root,path);}
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        var scene=EditorSceneManager.OpenScene(scenePath);int count=0;
        foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            bool ceiling=false;for(var t=light.transform;t;t=t.parent)if(t.name.StartsWith("Light_point",StringComparison.OrdinalIgnoreCase)){ceiling=true;break;}
            if(!ceiling)continue;Tune(light);PrefabUtility.RecordPrefabInstancePropertyModifications(light);
            PrefabUtility.RecordPrefabInstancePropertyModifications(light.GetComponent<UniversalAdditionalLightData>());count++;
            for(var t=light.transform;t;t=t.parent)if(t.name.StartsWith("Light_point",StringComparison.OrdinalIgnoreCase))
                foreach(var renderer in t.GetComponentsInChildren<Renderer>())PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
        Debug.Log("CEILING_FIXTURES_OK scene lights="+count+" backup="+backup);
    }
    public static void Tune(Light light)
    {
        light.shadowBias=.01f;light.shadowNormalBias=.02f;
        var additional=light.GetComponent<UniversalAdditionalLightData>()??light.gameObject.AddComponent<UniversalAdditionalLightData>();
        additional.usePipelineSettings=false;
        bool signal=light.name.StartsWith("Luz_Real_",StringComparison.Ordinal);
        Transform fixture=null;
        for(var t=light.transform;t;t=t.parent)if(t.name.StartsWith("Light_point",StringComparison.OrdinalIgnoreCase)){fixture=t;break;}
        bool ceiling=fixture;
        if(ceiling)
        {
            // A diffuse ceiling fixture is not a downward spotlight. A point
            // source avoids a cone-shaped unlit strip on the upper wall. Keep
            // occlusion and use the low tier: a point shadow needs six faces.
            light.type=LightType.Point;light.range=12;light.intensity=5;
            light.shadows=LightShadows.Soft;light.shadowNearPlane=.08f;
            // The light sits millimetres beneath its own emissive mesh. Do not
            // inject that surface into all six shadow faces; walls/ceilings and
            // furniture still cast and receive their normal shadows.
            foreach(var renderer in fixture.GetComponentsInChildren<Renderer>())renderer.shadowCastingMode=ShadowCastingMode.Off;
        }
        // Reserve high-resolution maps for the main sun. Many 1024-pixel local
        // lights exhaust the 2048 atlas and force every map down several tiers.
        var serialized=new SerializedObject(additional);
        serialized.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue=signal||ceiling?
            UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow:UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if(light.type==LightType.Spot)
        {
            // Near-180 degree projections waste most texels at the rim and
            // amplify world-space depth/normal offsets through thin walls.
            light.spotAngle=signal?100:120;
            light.innerSpotAngle=signal?65:90;
            light.range=Mathf.Min(light.range,signal?8:18);
        }
    }
    public static void Run()
    {
        const string scenePath="Assets/Scenes/10_World_City.unity",floorPath="Assets/Prefabs/Floor.prefab";
        string backup="Documentation/InteriorLightingBackup/"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");Directory.CreateDirectory(backup);
        void Backup(string path)
        {
            string target=backup+"/"+path;Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(path,target);
        }
        Backup(scenePath);Backup(floorPath);var report=new List<string>();var updated=new HashSet<string>();
        foreach(var guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Prefabs/Furniture"}))
        {
            var path=AssetDatabase.GUIDToAssetPath(guid);var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(!asset.GetComponentsInChildren<Light>(true).Any(l=>l.type!=LightType.Directional))continue;
            Backup(path);var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach(var light in root.GetComponentsInChildren<Light>(true))if(light.type!=LightType.Directional)Tune(light);
                PrefabUtility.SaveAsPrefabAsset(root,path);updated.Add(path);report.Add("LAMP PREFAB "+path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        var floor=PrefabUtility.LoadPrefabContents(floorPath);
        try
        {
            foreach(var r in floor.GetComponentsInChildren<MeshRenderer>())r.shadowCastingMode=ShadowCastingMode.On;
            PrefabUtility.SaveAsPrefabAsset(floor,floorPath);
        }
        finally{PrefabUtility.UnloadPrefabContents(floor);}
        var scene=EditorSceneManager.OpenScene(scenePath);int floorCount=0,lightCount=0;
        foreach(var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            var source=PrefabUtility.GetCorrespondingObjectFromSource(r);
            if(source && AssetDatabase.GetAssetPath(source)==floorPath)
            {
                r.shadowCastingMode=ShadowCastingMode.On;PrefabUtility.RecordPrefabInstancePropertyModifications(r);floorCount++;
            }
        }
        foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if(light.type==LightType.Directional)continue;
            var instance=PrefabUtility.GetOutermostPrefabInstanceRoot(light);
            string path=instance?PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(instance):"";
            if(!updated.Contains(path) && light.name!="Luz_Calida_Real" && light.name!="Luz_Fria_Real" && !light.name.StartsWith("Luz_Real_",StringComparison.Ordinal))continue;
            Tune(light);PrefabUtility.RecordPrefabInstancePropertyModifications(light);
            PrefabUtility.RecordPrefabInstancePropertyModifications(light.GetComponent<UniversalAdditionalLightData>());lightCount++;
        }
        AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        report.Add($"floors={floorCount}; lights={lightCount}; backup={backup}");
        File.WriteAllLines("Documentation/InteriorLightingCorrection.txt",report);Debug.Log("INTERIOR_LIGHTING_CORRECTION_OK "+report.Last());
    }
}
#endif
