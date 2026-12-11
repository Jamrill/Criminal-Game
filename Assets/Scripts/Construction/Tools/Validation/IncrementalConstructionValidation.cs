#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class IncrementalConstructionValidation
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Debug.Log("INCREMENTAL_PASS "+label);}
    public static void InspectStroke()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var entry=catalog.entries.First(e=>e.prefab&&e.prefab.name=="Wall_complete");
        var floor=catalog.entries.First(FloorEditing.IsFloor);
        var plot=new GameObject("Stroke closure fixture").AddComponent<BuildPlot>();
        plot.propertyId=997;plot.catalog=catalog;plot.fitFurnitureGridToPlot=true;
        plot.Volume.size=new Vector3(44.5f,70,44.5f);plot.Volume.isTrigger=true;
        foreach(var offset in new[]{Vector3.zero,new Vector3(474,109,507)})
        for(int yaw=0;yaw<360;yaw+=90)foreach(int direction in new[]{-1,1})
        {
            plot.transform.position=offset;
            var rotation=Quaternion.Euler(0,yaw,0);
            Vector3 P(float x,float z,float y=7)=>offset+rotation*new Vector3(x,y,z);
            for(int x=0;x<11;x++)for(int z=0;z<11;z++)
                ConstructionPersistence.Spawn(catalog,new BuildRecord{id=Guid.NewGuid().ToString(),definitionId=floor.id,propertyId=997,
                    position=P(-22+x*4,-22+z*4),rotation=rotation,scale=Vector3.one,finish=-1},true,scene);
            foreach(var segment in new[]{(new Vector2(-22,-22),new Vector2(22,-22)),(new Vector2(22,-22),new Vector2(22,22)),(new Vector2(22,22),new Vector2(-22,22))})
                for(int i=0;i<11;i++)
                {
                    var a=Vector2.Lerp(segment.Item1,segment.Item2,i/11f);var b=Vector2.Lerp(segment.Item1,segment.Item2,(i+1)/11f);
                    var record=StairAdaptation.Wall(entry,plot,P(a.x,a.y),P(b.x,b.y));record.id=Guid.NewGuid().ToString();
                    ConstructionPersistence.Spawn(catalog,record,true,scene);
                }
            Physics.SyncTransforms();
            var records=new List<BuildRecord>();
            for(int i=0;i<11;i++)
            {
                int cell=direction>0?i:10-i;
                records.Add(StairAdaptation.Wall(entry,plot,P(-22,-22+cell*4),P(-22,-18+cell*4)));
                var plan=WallReconfiguration.Stroke(catalog,plot,records);
                var blockers=new List<Collider>();
                bool valid=WallReconfiguration.Validate(plan,catalog,out var reason,blockers);
                Debug.Log($"STROKE_CLOSURE offset={offset} yaw={yaw} direction={direction} count={records.Count} valid={valid} reason={reason} blockers={string.Join(",",blockers.Select(b=>b.name))}");
                if(!valid)foreach(var record in plan.added)
                {
                    var item=catalog.Find(record.definitionId);
                    Debug.Log($"STROKE_FAILURE {item.prefab.name} pos={record.position} rot={record.rotation.eulerAngles} bounds={item.bounds} fits={BuildPlacement.FitsPlot(item,plot,record.position,record.rotation)} support={BuildPlacement.HasWallSupport(item,plot,record.position,record.rotation)}");
                }
                Check(valid,"All closure spans accepted including last corner");
            }
            var final=WallReconfiguration.Stroke(catalog,plot,records);
            var corner=final.added.First(r=>WallGeometry.Local(catalog.Find(r.definitionId).prefab.GetComponent<WallTopology>()).Count==2);
            Check(!BuildPlacement.FitsPlot(catalog.Find(corner.definitionId),plot,corner.position+rotation*Vector3.left*.01f,corner.rotation),"Tolerance still rejects a corner one centimetre outside the plot");
            foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>())Object.DestroyImmediate(item.gameObject);
        }
        Debug.Log("STROKE_CLOSURE_INSPECT_OK");
    }
    public static void Run()
    {
        InspectStroke();
        SlicedRooms();
        ConstructionDetailValidation.Run();
        LargeRoofValidation.Run();
        var target=new UnityEditor.Build.Player.ScriptCompilationSettings
        {target=BuildTarget.StandaloneWindows64,group=BuildTargetGroup.Standalone};
        System.IO.Directory.CreateDirectory("Documentation/IncrementalConstructionCompilation");
        var compilation=UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(target,"Documentation/IncrementalConstructionCompilation");
        try{Check(compilation.assemblies!=null&&compilation.assemblies.Count>0,"Windows player scripts compile");}
        finally{compilation.typeDB?.Dispose();}
        Debug.Log("INCREMENTAL_CONSTRUCTION_VALIDATION_OK");
    }
    public static void SlicedRooms()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=Object.Instantiate(AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset"));catalog.developmentFreeConstruction=false;
        var services=new GameObject("Isolated test economy");var save=services.AddComponent<SaveService>();
        var money=services.AddComponent<EconomyService>();var properties=services.AddComponent<PropertyService>();
        foreach(var target in new Component[]{money,properties})target.GetType().GetField("_save",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,save);
        var data=new SaveData{slotId=1,money=1000000,ownedProperties=new[]{997}};
        typeof(SaveService).GetProperty("Current").GetSetMethod(true).Invoke(save,new object[]{data});
        save.GetPlayerData().money=data.money;save.GetPlayerData().ownedProperties=data.ownedProperties;
        var plot=new GameObject("Sliced roof fixture").AddComponent<BuildPlot>();
        plot.propertyId=997;plot.catalog=catalog;plot.buildable=true;plot.fitFurnitureGridToPlot=true;plot.Volume.size=new Vector3(44.5f,70,44.5f);plot.Volume.isTrigger=true;
        var manager=plot.gameObject.AddComponent<RoomConstruction>();
        var entry=catalog.entries.First(e=>e.prefab&&e.prefab.name=="Wall_complete");
        var corners=new[]{new Vector3(-22,0,-22),new Vector3(22,0,-22),new Vector3(22,0,22),new Vector3(-22,0,22)};
        for(int side=0;side<4;side++)for(int i=0;i<11;i++)
        {
            var record=StairAdaptation.Wall(entry,plot,Vector3.Lerp(corners[side],corners[(side+1)%4],i/11f),Vector3.Lerp(corners[side],corners[(side+1)%4],(i+1)/11f));
            record.id=Guid.NewGuid().ToString();ConstructionPersistence.Spawn(catalog,record,true,scene);
        }
        Physics.SyncTransforms();
        int Drain(IEnumerator<int> work,string label)
        {
            int slices=0;double max=0,total=0;
            using(work)
                while(true)
                {
                    bool done=ConstructionWork.Advance(work,.25);slices++;
                    max=Math.Max(max,ConstructionWork.LastSliceMilliseconds);total+=ConstructionWork.LastSliceMilliseconds;
                    CheckLimit(slices<100000,"Sliced task must terminate");if(done)break;
                }
            Debug.Log($"INCREMENTAL_METRIC {label} slices={slices} totalMs={total:F3} maxSliceMs={max:F3}");return slices;
        }
        var prior=manager.rooms;
        using(var cancelled=manager.RebuildSteps().GetEnumerator())
        {
            for(int i=0;i<40;i++)CheckLimit(cancelled.MoveNext(),"Geometry has work pending");
            Check(ReferenceEquals(prior,manager.rooms),"Intermediate graph does not replace published rooms");
        }
        Check(Drain(manager.RebuildSteps().GetEnumerator(),"room detection")>1,"Room detection is spread over multiple slices");
        Check(manager.rooms.Count==1&&!manager.rooms[0].ceilingComplete,"Sliced detection finds the closed room and missing roof");
        string key=manager.rooms[0].key;
        manager.Rebuild();Check(manager.rooms.Count==1&&manager.rooms[0].key==key,"Synchronous tools and sliced runtime use identical geometry");
        int balance=money.Money;
        using(var interrupted=manager.RebuildSteps(true,money).GetEnumerator())
        {
            int steps=0;
            while(plot.GetComponentsInChildren<RoomFloorPatch>().Length==0)
            {CheckLimit(interrupted.MoveNext()&&++steps<1000000,$"Completion reaches its first committed tile: warning={manager.Warning} owned={properties.IsOwned(997)} money={money.Money} cost={manager.PendingCost} buildable={plot.buildable}");}
        }
        int committed=plot.GetComponentsInChildren<RoomFloorPatch>().Length;
        var floor=catalog.entries.First(FloorEditing.IsFloor);int tileCost=catalog.Cost(floor);
        Check(committed==1&&balance-money.Money==tileCost,"Cancellation leaves only the completed paid tile, no batch precharge");
        Check(Drain(manager.RebuildSteps(true,money).GetEnumerator(),"roof completion")>1,"Automatic floor and roof construction are sliced");
        Check(manager.rooms.Single().ceilingComplete&&manager.rooms.Single().floorComplete,"Closing the perimeter completes the ceiling without another click");
        int tiles=plot.GetComponentsInChildren<RoomFloorPatch>().Length;
        Check(tiles==242&&balance-money.Money==tiles*tileCost,"Restart resumes missing tiles without duplicates or double payment");
        balance=money.Money;Drain(manager.RebuildSteps(true,money).GetEnumerator(),"unchanged room");
        Check(money.Money==balance&&plot.GetComponentsInChildren<RoomFloorPatch>().Length==tiles,"Repeated completion is idempotent");
        // Ordinary MonoBehaviours do not register OnEnable in this edit-mode
        // fixture. Seed the same registries that are populated in Play Mode.
        foreach(var slab in plot.GetComponentsInChildren<BuildFloorCoverage>())BuildFloorCoverage.Active.Add(slab);
        WallTopology.RefreshScene(scene);
        var wallSteps=(IEnumerable<int>)typeof(WallTopology).GetMethod("RefreshSteps",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        Check(Drain(wallSteps.GetEnumerator(),"wall caps")>1,"Wall indices, floor coverage and remates are sliced");
        var walls=plot.GetComponentsInChildren<WallTopology>();var variants=walls.Select(w=>w.currentVariant).ToArray();
        WallTopology.RefreshAll();Check(walls.Select(w=>w.currentVariant).SequenceEqual(variants),"Sliced and synchronous wall remates match");
        // Exercise the runtime cancellation branch, not just iterator disposal.
        var pending=manager.RebuildSteps().GetEnumerator();pending.MoveNext();
        typeof(RoomConstruction).GetField("pending",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(manager,pending);
        typeof(RoomConstruction).GetField("workingRevision",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(manager,RoomConstruction.Revision);
        var removed=walls[0];removed.gameObject.SetActive(false);WallTopology.MarkDirty();
        typeof(RoomConstruction).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(manager,null);
        Check(!ReferenceEquals(pending,typeof(RoomConstruction).GetField("pending",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(manager)),"A wall edit invalidates the in-flight calculation");
        manager.Rebuild();Check(manager.rooms.Count==0,"Removing a perimeter wall does not publish an obsolete closed room");
        Object.DestroyImmediate(plot.gameObject);Object.DestroyImmediate(services);Object.DestroyImmediate(catalog);
        Debug.Log("SLICED_ROOMS_VALIDATION_OK");
    }
    static void CheckLimit(bool value,string label){if(!value)throw new Exception(label);}
}
#endif
