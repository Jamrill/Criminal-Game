#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEditor.SceneManagement;
using UnityEditor;
using UnityEngine;

public static class RoomUseValidation
{
    static void Check(bool condition,string message)
    {if(!condition)throw new Exception(message);Debug.Log("ROOM_USE PASS: "+message);}
    public static void Run()
    {
        var realCatalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var originalDoor=realCatalog.entries.Single(e=>e.prefab&&e.prefab.name=="Door");
        foreach(var name in new[]{"Main_Door_Housing","Main_Door_Commercial"})
        {
            var variant=realCatalog.entries.Single(e=>e.prefab&&e.prefab.name==name);
            Check(variant.mount==BuildMount.Doorway&&variant.bounds==originalDoor.bounds&&
                variant.prefab.transform.localPosition==originalDoor.prefab.transform.localPosition&&
                variant.prefab.transform.localRotation==originalDoor.prefab.transform.localRotation&&
                variant.prefab.transform.localScale==originalDoor.prefab.transform.localScale,
                name+" preserves the imported origin, transform and doorway bounds");
            Check(variant.prefab.GetComponent<PropertyEntrance>().unitId==0,"Prefab does not share a fixed unit identity");
        }
        var scores=new Dictionary<RoomUse,int>{{RoomUse.Bathroom,8},{RoomUse.Bedroom,4}};
        Check(RoomUseAnalysis.Classify(scores)==RoomUse.Bathroom,"Predominant bathroom furniture determines the room type");
        scores=new(){{RoomUse.Living,4},{RoomUse.Dining,4},{RoomUse.Kitchen,8}};
        Check(RoomUseAnalysis.Classify(scores)==(RoomUse.Living|RoomUse.Dining|RoomUse.Kitchen),"Living, dining and kitchen coexist in an open-plan room");
        scores.Remove(RoomUse.Kitchen);
        Check(RoomUseAnalysis.Classify(scores)==(RoomUse.Living|RoomUse.Dining),"Living/dining combination remains valid without a kitchen");
        scores[RoomUse.Shop]=16;
        Check(RoomUseAnalysis.Classify(scores)==RoomUse.Shop,"Predominant shop furniture is not counted as a complete home");
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var plot=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<BuildPlot>()).Single(p=>p.propertyId==1);
        var manager=plot.GetComponent<RoomConstruction>();manager.Rebuild();
        foreach(var use in new[]{RoomUse.Bathroom,RoomUse.Bedroom,RoomUse.Shop})
            Check(manager.rooms.Any(r=>(r.type&use)!=0),"Actual building detects "+use);
        foreach(var group in manager.rooms.GroupBy(r=>r.type))Debug.Log($"ROOM_USE actual type={group.Key} rooms={group.Count()}");

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        plot=new GameObject("Unit boundary fixture").AddComponent<BuildPlot>();plot.propertyId=1;
        var building=plot.gameObject.AddComponent<BuildingUnits>();
        var catalog=ScriptableObject.CreateInstance<BuildCatalog>();plot.catalog=catalog;
        catalog.entries=new[]{new BuildEntry{id="door",mount=BuildMount.Doorway,bounds=new Bounds(new Vector3(0,1.5f,0),new Vector3(2,3,.2f))}};
        RoomConstruction.Room Room(float x,string key)=>new(){key=key,floor=0,ceiling=7,floorComplete=true,ceilingComplete=true,
            shape=RoomGeometry.Find(new[]{new RoomGeometry.Edge(new(x,0),new(x+4,0)),new RoomGeometry.Edge(new(x+4,0),new(x+4,4)),new RoomGeometry.Edge(new(x+4,4),new(x,4)),new RoomGeometry.Edge(new(x,4),new(x,0))}).Single()};
        var common=Room(-4,"common");var a=Room(0,"living");var b=Room(4,"bedroom");
        a.type=RoomUse.Living|RoomUse.Dining|RoomUse.Kitchen;b.type=RoomUse.Bedroom;
        var rooms=new[]{common,a,b};
        PlacedBuildObject Door(float x)
        {
            var go=new GameObject("Door");go.transform.SetParent(plot.transform,false);go.transform.localPosition=new Vector3(x,0,2);go.transform.localRotation=Quaternion.Euler(0,90,0);
            var marker=go.AddComponent<PlacedBuildObject>();marker.definitionId="door";marker.propertyId=plot.propertyId;marker.persistentId=Guid.NewGuid().ToString("N");return marker;
        }
        var first=Door(0).gameObject.AddComponent<PropertyEntrance>();first.unitId=10;first.interiorPoint=Vector3.forward;
        Door(4);building.Refresh(rooms);
        var unit=building.units.Single();
        Check(unit.valid&&unit.rooms.Count==2&&!unit.rooms.Contains(common),"Main door excludes common hall while internal doors connect the home");
        Check(unit.Missing==RoomUse.Bathroom,"Required bathroom is reported per home, not from a neighbouring space");
        common.type=RoomUse.Bathroom;building.Refresh(rooms);
        Check(building.units.Single().Missing==RoomUse.Bathroom,"A bathroom in common areas cannot complete the home");
        first.unitName="Vivienda A";first.category=PropertyCategory.Housing;
        var marker=first.GetComponent<PlacedBuildObject>();marker.persistentId="main-door-fixture";
        var saved=JsonUtility.FromJson<BuildRecord>(JsonUtility.ToJson(marker.Capture()));
        first.unitId=99;first.unitName="Changed";first.category=PropertyCategory.Commercial;first.interiorPoint=Vector3.back;
        marker.Restore(saved,catalog);
        Check(first.unitId==10&&first.unitName=="Vivienda A"&&first.category==PropertyCategory.Housing&&first.interiorPoint==Vector3.forward,
            "Save/load preserves the principal entrance identity, category, name and interior side");
        Check(saved.propertyId==plot.propertyId,"Unit identity does not replace the construction parent plot identity");
        var legacy=JsonUtility.FromJson<BuildRecord>("{\"propertyId\":1,\"definitionId\":\"door\"}");
        Check(!legacy.hasPropertyEntrance,"Old construction records remain ordinary doors without invented ownership");
        var data=new SaveData{nextPropertyUnitId=1000000,players=new[]{new PlayerSaveData{ownedProperties=new[]{1000000}}},
            buildings=new[]{new BuildRecord{deleted=true,entrance=new PropertyEntranceRecord{unitId=1000001}}}};
        Check(PropertyEntrance.AllocateIdentity(data)==1000002,"New units skip owned IDs and deleted entrances retained in saves");
        data=JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
        Check(PropertyEntrance.AllocateIdentity(data)==1000003,"The saved identity counter prevents reuse after reload");
        var bypass=Door(0);building.Refresh(rooms);
        Check(!building.units.Single().valid,"An alternate doorway into the common hall invalidates the private boundary");
        UnityEngine.Object.DestroyImmediate(bypass.gameObject);building.Refresh(rooms);
        Check(building.units.Single().valid,"Removing the bypass restores the private boundary");
        var second=Door(8).gameObject.AddComponent<PropertyEntrance>();second.unitId=11;second.interiorPoint=Vector3.back;
        building.Refresh(rooms);
        Check(building.units.All(u=>!u.valid),"Overlapping principal entrances are rejected instead of sharing private rooms");
        UnityEngine.Object.DestroyImmediate(catalog);
        Debug.Log("ROOM_USE_VALIDATION_OK");
    }
}
#endif
