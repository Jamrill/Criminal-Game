#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
public static class ConstructionReloadValidation
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Debug.Log("RELOAD_PASS "+message);}
    public static void Run()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var wall=catalog.entries.First(e=>e.prefab&&e.title=="Wall_complete");
        var plot=new GameObject("Isolated plot").AddComponent<BuildPlot>();plot.propertyId=1;plot.catalog=catalog;plot.buildable=true;
        plot.Volume.isTrigger=true;plot.Volume.size=new Vector3(100,50,100);plot.foundationHeight=-8;
        var records=Enumerable.Range(0,3).Select(i=>new BuildRecord{id="test-wall-"+i,definitionId=wall.id,propertyId=1,
            sceneName=scene.name,position=new Vector3((i-1)*4,0,0),rotation=Quaternion.identity,scale=Vector3.one,finish=-1}).ToArray();
        foreach(var record in records)ConstructionPersistence.Spawn(catalog,record,true,scene);
        var snapshot=JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData{buildings=records}));
        foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>())UnityEngine.Object.DestroyImmediate(item.gameObject);
        var persistence=new GameObject("Persistence").AddComponent<ConstructionPersistence>();persistence.catalog=catalog;
        persistence.RestoreScene(snapshot,scene);
        var middle=plot.GetComponentsInChildren<PlacedBuildObject>().Single(p=>p.persistentId==records[1].id);
        middle.GetComponent<WallTopology>().automaticVariants=false;
        ConstructionPersistence.Spawn(catalog,records[1],true,scene);
        persistence.RestoreScene(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(snapshot)),scene);
        Check(plot.GetComponentsInChildren<PlacedBuildObject>().Length==3,"Duplicate saved identity consolidated");
        middle=plot.GetComponentsInChildren<PlacedBuildObject>().Single(p=>p.persistentId==records[1].id);
        WallTopology.RefreshScene(scene);
        Check(middle.GetComponent<WallTopology>().automaticVariants&&middle.GetComponent<WallTopology>().currentVariant==1,"Reloaded wall updates to semi-complete");
        Physics.SyncTransforms();
        foreach(var box in middle.GetComponentsInChildren<BoxCollider>(true))Debug.Log($"RELOAD_COLLIDER layer={box.gameObject.layer} enabled={box.enabled} trigger={box.isTrigger} active={box.gameObject.activeInHierarchy} bounds={box.bounds} scale={box.transform.lossyScale}");
        Debug.Log($"RELOAD_PREFAB scale={wall.prefab.transform.localScale} colliders={wall.prefab.GetComponentsInChildren<BoxCollider>(true).Length}");
        Check(!BuildPlacement.IsValid(wall,plot,Vector3.zero,Quaternion.identity,new Vector3(2,0,0)),"Existing wall cannot be overlapped");
        records[2].deleted=true;
        persistence.RestoreScene(new SaveData{buildings=records},scene);WallTopology.RefreshScene(scene);Physics.SyncTransforms();
        Check(middle.GetComponent<WallTopology>().currentVariant==0,"Deleting reloaded neighbor restores complete cap");
        Check(BuildPlacement.IsValid(wall,plot,new Vector3(4,0,0),Quaternion.identity,new Vector3(6,0,0)),"Deleted wall leaves no blocking collider");
        var floor=catalog.entries.First(e=>e.prefab&&e.prefab.GetComponent<BuildFloorCoverage>());
        ConstructionPersistence.Spawn(catalog,new BuildRecord{id="floor",definitionId=floor.id,propertyId=1,sceneName=scene.name,position=new Vector3(20,0,0),scale=Vector3.one,finish=-1},true,scene);
        Physics.SyncTransforms();
        Check(!BuildPlacement.IsValid(floor,plot,new Vector3(20,0,0),Quaternion.identity,new Vector3(22,0,2)),"Existing floor cannot be overlapped");
        var tile=plot.GetComponentsInChildren<PlacedBuildObject>().Single(p=>p.persistentId=="floor");
        tile.Restore(JsonUtility.FromJson<BuildRecord>(JsonUtility.ToJson(tile.Capture())),catalog);
        Check(!tile.GetComponent<RoomFloorPatch>()&&tile.GetComponentsInChildren<Collider>().Any(c=>c.enabled),"Normal floor remains solid after JSON round-trip");
        var empty=tile.Capture();empty.hasFloorPatch=true;empty.floorTriangles=Array.Empty<Vector3>();
        tile.Restore(JsonUtility.FromJson<BuildRecord>(JsonUtility.ToJson(empty)),catalog);
        Check(tile.GetComponent<RoomFloorPatch>()&&tile.GetComponent<RoomFloorPatch>().triangles.Length==0,"Explicit empty patch remains empty");
        Debug.Log("CONSTRUCTION_RELOAD_VALIDATION_OK");
    }
}
#endif
