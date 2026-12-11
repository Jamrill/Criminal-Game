#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using JuegoCriminal.Construction;
public static class RooftopRulesValidation
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Debug.Log("ROOFTOP_PASS "+label);}
    public static void Run()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var plot=new GameObject("Rooftop test").AddComponent<BuildPlot>();plot.propertyId=957;plot.catalog=catalog;plot.Volume.isTrigger=true;plot.Volume.center=Vector3.zero;plot.Volume.size=new Vector3(100,40,100);
        var rooms=plot.gameObject.AddComponent<RoomConstruction>();rooms.RefreshForEditing();
        Check(Mathf.Abs(plot.RooftopHeight-14)<.01f,"Rooftop leaves headroom inside volume");
        var stairs=catalog.entries.Single(StairConstruction.IsStairs);var wall=catalog.entries.First(e=>e.title=="Wall_complete");
        Check(!BuildPlacement.FitsPlot(wall,plot,Vector3.up*14,Quaternion.identity),"No walls on rooftop");
        Check(!BuildPlacement.FitsPlot(stairs,plot,Vector3.up*14,Quaternion.identity),"No stairs leaving rooftop");
        foreach(float yaw in new[]{0,90,180,270})
        {
            var r=new BuildRecord{id="stairs",definitionId=stairs.id,propertyId=957,scale=stairs.prefab.transform.localScale,rotation=Quaternion.Euler(0,yaw,0)};
            var item=ConstructionPersistence.Spawn(catalog,r,true,scene);
            var region=new RoomGeometry.Region{min=Vector2.one*-20,max=Vector2.one*20,outline=new(){new(-20,-20),new(20,-20),new(20,20),new(-20,20)}};
            Check(StairConstruction.WithPassages(region,plot,7,false).holes.Count>0,"Stair exit opening "+yaw);
            Check(StairConstruction.WithPassages(region,plot,14,false).holes.Count==0,"No phantom opening one storey above "+yaw);
            Check(StairConstruction.WithPassages(region,plot,14,true).holes.Count==0,"Automatic roof also closed above stair "+yaw);
            UnityEngine.Object.DestroyImmediate(item.gameObject);
        }
        var floor=catalog.entries.First(FloorEditing.IsFloor);
        Check(!string.IsNullOrEmpty(FloorConstruction.Plan(floor,plot,new Vector3(0,21,0),new Vector3(4,21,4)).error),"No slabs above rooftop");
        Debug.Log("ROOFTOP_RULES_VALIDATION_OK");
    }
}
#endif
