#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StairRoofSupportValidation
{
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Debug.Log("ROOF_SUPPORT_PASS "+label);}
    public static void Run()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var path=System.IO.Path.Combine(Application.persistentDataPath,"saves","slot_1.json");
        if(System.IO.File.Exists(path))
        {
            var loader=new GameObject("Read-only saved building inspection").AddComponent<ConstructionPersistence>();loader.catalog=catalog;
            loader.RestoreScene(JsonUtility.FromJson<SaveData>(System.IO.File.ReadAllText(path)),scene);Physics.SyncTransforms();
            foreach(var plot in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>()))
            {
                int unsupported=0;
                foreach(var p in plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted&&p.GetComponent<WallTopology>()))
                    if(!BuildPlacement.HasWallSupport(catalog.Find(p.definitionId),plot,p.transform.position,p.transform.rotation,p))
                    {unsupported++;Debug.Log("SAVED_UNSUPPORTED_WALL id="+p.persistentId+" position="+p.transform.position);}
                Debug.Log("SAVED_SUPPORT_AUDIT plot="+plot.propertyId+" unsupported="+unsupported);
            }
        }
        scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var fixture=new GameObject("Support fixture").AddComponent<BuildPlot>();fixture.propertyId=957;fixture.catalog=catalog;fixture.Volume.isTrigger=true;fixture.Volume.size=Vector3.one*300;
        var wall=catalog.entries.First(e=>e.title=="Wall_complete");var stair=catalog.entries.Single(StairConstruction.IsStairs);
        var floor=catalog.entries.First(FloorEditing.IsFloor);var rooms=fixture.gameObject.AddComponent<RoomConstruction>();rooms.RefreshForEditing();
        Check(BuildPlacement.HasWallSupport(wall,fixture,Vector3.zero,Quaternion.identity),"Foundation wall allowed");
        Check(!BuildPlacement.HasWallSupport(wall,fixture,Vector3.up*3.5f,Quaternion.identity),"Mid-height floating wall rejected");
        var lower=ConstructionPersistence.Spawn(catalog,new BuildRecord{id="lower",definitionId=wall.id,propertyId=957,position=Vector3.zero,scale=Vector3.one},true,scene);Physics.SyncTransforms();
        Check(BuildPlacement.HasWallSupport(wall,fixture,Vector3.up*7,Quaternion.identity),"Wall stacked on wall allowed");
        UnityEngine.Object.DestroyImmediate(lower.gameObject);
        foreach(float yaw in new[]{0,90,180,270})
        {
            var r=new BuildRecord{id="stairs",definitionId=stair.id,propertyId=957,rotation=Quaternion.Euler(0,yaw,0),scale=stair.prefab.transform.localScale};
            var item=ConstructionPersistence.Spawn(catalog,r,true,scene);
            StairConstruction.Passage(catalog,fixture,r,out var bounds,out float level);
            var region=new RoomGeometry.Region{min=bounds.min,max=bounds.max,outline=new(){bounds.min,new(bounds.xMax,bounds.yMin),bounds.max,new(bounds.xMin,bounds.yMax)}};
            var manual=StairConstruction.WithPassages(region,fixture,level*2,false);
            var automatic=StairConstruction.WithPassages(region,fixture,level*2,true);
            Check(manual.holes.Count==0,"Manual roof above next storey is not reserved yaw="+yaw);
            Check(automatic.holes.Count==0,"Automatic roof above next storey is not reserved yaw="+yaw);
            var plan=FloorConstruction.Plan(floor,fixture,new Vector3(-20,level*2,-20),new Vector3(20,level*2,20));
            Check(string.IsNullOrEmpty(plan.error)&&plan.additions.Count>0,"Manual floor can surround opening yaw="+yaw);
            float covered=0;
            foreach(var tile in plan.additions)
            {
                var matrix=fixture.Grid.worldToLocalMatrix*Matrix4x4.TRS(tile.position,tile.rotation,tile.scale);
                for(int i=0;i<tile.floorTriangles.Length;i+=3)
                {
                    var triangle=tile.floorTriangles.Skip(i).Take(3).Select(matrix.MultiplyPoint3x4).Select(p=>new Vector2(p.x,p.z)).ToList();
                    var shape=new RoomGeometry.Region{outline=triangle,min=triangle.Aggregate(Vector2.Min),max=triangle.Aggregate(Vector2.Max)};
                    covered+=RoomGeometry.AreaInRectangle(shape,bounds.min,bounds.max);
                }
            }
            Check(covered>.001f,"Actual roof tiles cover the storey above the stair yaw="+yaw);
            UnityEngine.Object.DestroyImmediate(item.gameObject);
        }
        var record=new BuildRecord{id="cascade-floor",definitionId=floor.id,propertyId=957,position=Vector3.up*7,scale=Vector3.one,deleted=true,allowAutomaticRebuild=true};
        BuildDeletionLedger.For(fixture).Remember(record);
        Check(BuildDeletionLedger.Deleted(fixture).Single().allowAutomaticRebuild,"Cascade rebuild flag survives ledger");
        var square=new RoomGeometry.Region{min=Vector2.zero,max=Vector2.one*4,outline=new(){Vector2.zero,Vector2.right*4,Vector2.one*4,Vector2.up*4}};
        Check(FloorEditing.WithRemovedFloors(square,fixture,7).holes.Count==0,"Cascade does not permanently suppress rebuilt roof");
        Debug.Log("STAIR_ROOF_SUPPORT_VALIDATION_OK");
    }
}
#endif
