#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

public static class ConstructionSceneRegression
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Debug.Log("SCENE_REGRESSION_PASS "+label);}
    public static void Inspect()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var persistence=new GameObject("Read-only save inspection").AddComponent<ConstructionPersistence>();persistence.catalog=catalog;
        string path=Path.Combine(Application.persistentDataPath,"saves/slot_1.json");
        if(File.Exists(path))persistence.RestoreScene(JsonUtility.FromJson<SaveData>(File.ReadAllText(path)),scene);
        foreach(var plot in Object.FindObjectsByType<BuildPlot>(FindObjectsSortMode.None))
        {
            var manager=plot.GetComponent<RoomConstruction>();if(!manager)continue;
            manager.Rebuild();
            Debug.Log($"INSPECT_PLOT {plot.name} grid={plot.Grid.position} rooms={manager.rooms.Count} warning={manager.Warning}");
            foreach(var room in manager.rooms)Debug.Log($"INSPECT_ROOM floor={room.floor} ceiling={room.ceiling} type={room.type} min={room.shape.min} max={room.shape.max}");
            foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>())
            {
                var entry=catalog.Find(item.definitionId);if(entry==null||entry.roomUse==RoomUse.None)continue;
                Debug.Log($"INSPECT_FURNITURE {entry.id} use={entry.roomUse} pos={plot.Grid.InverseTransformPoint(item.transform.position)}");
            }
        }
        foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            var additional=light.GetComponent<UniversalAdditionalLightData>();
            Debug.Log($"INSPECT_LIGHT {light.name} type={light.type} pos={light.transform.position} color={light.color} angle={light.spotAngle} range={light.range} shadow={light.shadows} bias={light.shadowBias} normal={light.shadowNormalBias} pipeline={additional?.usePipelineSettings} tier={additional?.additionalLightsShadowResolutionTier}");
        }
        Debug.Log("SCENE_INSPECTION_OK");
    }
    public static void Run()
    {
        ConstructionDetailValidation.Run();
        Persistence();
        ExposedWallBase();
        RoomHUDReflectionValidation.Run();
        Debug.Log("CONSTRUCTION_SCENE_REGRESSION_OK");
    }
    public static void FinalRun()
    {
        Run();
        IncrementalConstructionValidation.Run();
        Debug.Log("CONSTRUCTION_SCENE_FINAL_OK");
    }
    public static void RenderLighting()=>RenderLightingCore("Documentation/ConstructionLightingRegression");
    public static void RenderFinal()=>RenderLightingCore("Documentation/ConstructionLightingFinal");
    static void RenderLightingCore(string folder)
    {
        Inspect();
        var lights=Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach(var light in lights)if(light.type==LightType.Directional)light.enabled=false;
        foreach(var floor in Object.FindObjectsByType<BuildFloorCoverage>(FindObjectsSortMode.None))BuildFloorCoverage.Active.Add(floor);
        WallTopology.RefreshScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight=Color.gray*.03f;RenderSettings.reflectionIntensity=0;
        var camera=new GameObject("Read-only lighting comparison").AddComponent<Camera>();camera.enabled=false;
        camera.nearClipPlane=.1f;camera.farClipPlane=100;camera.fieldOfView=65;
        var target=new RenderTexture(1280,720,24);camera.targetTexture=target;
        var previous=RenderTexture.active;bool async=ShaderUtil.allowAsyncCompilation;ShaderUtil.allowAsyncCompilation=false;
        Directory.CreateDirectory(folder);
        try
        {
            for(int mode=0;mode<2;mode++)
            {
                if(mode==1)foreach(var light in lights)if(light.type!=LightType.Directional)InteriorLightingCorrection.Tune(light);
                var views=new[]{(new Vector3(471,110,504),new Vector3(470,110,498)),(new Vector3(490,110,496),new Vector3(488,110,485)),(new Vector3(478,103,493),new Vector3(488,103,488))};
                for(int view=0;view<views.Length;view++)
                {
                    camera.transform.position=views[view].Item1;camera.transform.LookAt(views[view].Item2);
                    camera.Render();camera.Render();RenderTexture.active=target;
                    var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1280,720),0,0);texture.Apply();
                    File.WriteAllBytes($"{folder}/mode{mode}_view{view}.png",texture.EncodeToPNG());Object.DestroyImmediate(texture);
                }
            }
            Debug.Log("CONSTRUCTION_LIGHTING_RENDER_OK");
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation=async;RenderTexture.active=previous;camera.targetTexture=null;target.Release();Object.DestroyImmediate(target);
        }
    }
    public static void InspectWallMeshes()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        foreach(var entry in catalog.entries)
        {
            var wall=entry.prefab?entry.prefab.GetComponent<WallTopology>():null;if(!wall)continue;
            foreach(var mesh in wall.variants.Where(m=>m).Distinct())
            {
                using var data=MeshUtility.AcquireReadOnlyMeshData(mesh);
                using var vertices=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp);
                data[0].GetVertices(vertices);var areas=new float[6];
                for(int s=0;s<data[0].subMeshCount;s++)
                {
                    using var indices=new Unity.Collections.NativeArray<int>(data[0].GetSubMesh(s).indexCount,Unity.Collections.Allocator.Temp);data[0].GetIndices(indices,s);
                    for(int i=0;i<indices.Length;i+=3)
                    {
                        var n=Vector3.Cross(vertices[indices[i+1]]-vertices[indices[i]],vertices[indices[i+2]]-vertices[indices[i]]);
                        var abs=new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z));
                        int axis=abs.x>abs.y&&abs.x>abs.z?0:abs.y>abs.z?1:2;areas[axis*2+(n[axis]<0?1:0)]+=n.magnitude*.5f;
                    }
                }
                Debug.Log($"WALL_MESH {entry.prefab.name} / {mesh.name} bounds={mesh.bounds} areas +/-XYZ={string.Join(",",areas)}");
            }
        }
    }
    static void ExposedWallBase()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var plot=new GameObject("Exposed bottom fixture").AddComponent<BuildPlot>();plot.propertyId=997;plot.catalog=catalog;
        plot.Volume.size=new Vector3(40,70,40);
        var entry=catalog.entries.First(e=>e.prefab&&e.prefab.name=="Wall_complete");
        WallTopology middle=null;
        for(int i=-1;i<=1;i++)
        {
            var item=ConstructionPersistence.Spawn(catalog,new BuildRecord{id="base"+i,definitionId=entry.id,propertyId=997,
                position=new Vector3(i*4,7,0),scale=Vector3.one,rotation=Quaternion.identity,finish=-1},true,scene);
            if(i==0)middle=item.GetComponent<WallTopology>();
        }
        WallTopology.RefreshScene(scene);
        Check(middle.currentVariant==0,"Joined wall with exposed underside keeps complete caps");
        var manager=plot.GetComponent<RoomConstruction>()??plot.gameObject.AddComponent<RoomConstruction>();
        manager.Rebuild();
        var floor=catalog.entries.First(FloorEditing.IsFloor);
        foreach(var record in manager.PlanTiles(new(){new(){new(-8,-4),new(12,-4),new(12,4),new(-8,4)}},7,floor))
            ConstructionPersistence.Spawn(catalog,record,true,scene);
        foreach(var slab in plot.GetComponentsInChildren<BuildFloorCoverage>())BuildFloorCoverage.Active.Add(slab);
        WallTopology.RefreshScene(scene);
        Check(middle.currentVariant==1,"Supported wall can use semi-complete caps");
    }
    public static void Persistence()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var plot=new GameObject("Indexed restore fixture").AddComponent<BuildPlot>();plot.propertyId=997;plot.catalog=catalog;
        var persistence=plot.gameObject.AddComponent<ConstructionPersistence>();persistence.catalog=catalog;
        var floor=catalog.entries.First(FloorEditing.IsFloor);
        BuildRecord Record(string id)=>new(){id=id,definitionId=floor.id,sceneName=scene.name,propertyId=997,scale=Vector3.one,rotation=Quaternion.identity,finish=-1};
        var a=Record("a");var b=Record("b");
        var first=ConstructionPersistence.Spawn(catalog,a,true,scene);first.gameObject.SetActive(false);
        ConstructionPersistence.Spawn(catalog,a,true,scene);
        ConstructionPersistence.Spawn(catalog,b,true,scene);
        var deleted=Record("b");deleted.deleted=true;
        var moved=Record("a");moved.position=Vector3.right*4;
        var data=new SaveData{buildings=new[]{a,moved,deleted}};
        persistence.RestoreScene(data,scene);
        var objects=plot.GetComponentsInChildren<PlacedBuildObject>(true);
        Check(objects.Count(p=>p.persistentId=="a")==1&&objects.Single(p=>p.persistentId=="a").transform.position==moved.position,"Inactive duplicates and repeated records use the same identity");
        Check(!objects.Any(p=>p.persistentId=="b")&&BuildDeletionLedger.Deleted(plot).Any(r=>r.id=="b"),"Deleted records keep the tombstone without colliders");
        persistence.RestoreScene(new SaveData{buildings=new[]{b}},scene);
        Check(plot.GetComponentsInChildren<PlacedBuildObject>().Count(p=>p.persistentId=="b")==1,"Later restore has a fresh index and can resurrect a saved identity");
        var entranceObject=new GameObject("Sold entrance");entranceObject.transform.SetParent(plot.transform);
        var marker=entranceObject.AddComponent<PlacedBuildObject>();marker.persistentId="door";marker.propertyId=997;
        var entrance=entranceObject.AddComponent<PropertyEntrance>();entrance.unitId=1000001;
        var unit=new BuildingUnits.Unit{entrance=entrance,valid=true};
        Check(unit.valid,"Placed entrance is live");Object.DestroyImmediate(entranceObject);
        Check(!unit.valid&&!unit.Contains(Vector3.zero)&&unit.Id==0,"Destroyed entrance fails closed during incremental rebuild");
        var manager=plot.GetComponent<RoomConstruction>()??plot.gameObject.AddComponent<RoomConstruction>();
        var shape=new RoomGeometry.Region{outline=new(){new(-4,-4),new(4,-4),new(4,4),new(-4,4)},min=new(-4,-4),max=new(4,4)};
        manager.rooms.Clear();
        manager.rooms.Add(new(){key="shop",floor=0,ceiling=7,shape=shape,type=RoomUse.Shop});
        manager.rooms.Add(new(){key="bath",floor=7,ceiling=14,shape=shape,type=RoomUse.Bathroom});
        Check(manager.At(new Vector3(0,6.99f,0)).type==RoomUse.Bathroom,"HUD resolves upper storey when feet overlap floor tolerance");
        Check(manager.At(new Vector3(0,0,0)).type==RoomUse.Shop,"HUD still resolves shop downstairs");
        Debug.Log("INDEXED_RESTORE_VALIDATION_OK");
    }
}
#endif
