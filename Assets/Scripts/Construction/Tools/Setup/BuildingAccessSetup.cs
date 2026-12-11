#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using UnityEditor;
using JuegoCriminal.Construction;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildingAccessSetup
{
    const string ScenePath="Assets/Scenes/10_World_City.unity";
    public static void Apply()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Exit Play mode first.");
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var plot=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<BuildPlot>()).Single(p=>p.propertyId==1);
        var catalog=plot.catalog;
        var group=plot.transform.Find("Bloque_Mixto_Demo");
        if(!group)throw new InvalidOperationException("Authored building not found.");
        if(plot.GetComponentsInChildren<PlacedBuildObject>().Any(p=>p.persistentId=="building-access:external-door"))
        {Validate(plot);Debug.Log("BUILDING_ACCESS_ALREADY_APPLIED");return;}
        string backup="Documentation/BuildingAccessBackup/10_World_City.before-access.unity";
        Directory.CreateDirectory(Path.GetDirectoryName(backup));
        if(File.Exists(backup))throw new InvalidOperationException("Backup already exists. Inspect before reapplying.");
        File.Copy(ScenePath,backup,false);
        BuildEntry Entry(string name)=>catalog.entries.Single(e=>e.prefab&&e.prefab.name==name);
        Vector3 World(float x,float z)=>plot.Grid.TransformPoint(new Vector3(x,0,z));
        PlacedBuildObject Place(BuildRecord r,string label)
        {
            var prefab=Entry(catalog.Find(r.definitionId).prefab.name).prefab;
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
            var item=go.GetComponent<PlacedBuildObject>()??go.AddComponent<PlacedBuildObject>();
            item.Restore(r,catalog);go.name=label;go.transform.SetParent(group,true);return item;
        }
        void Change(WallChangePlan plan,string label)
        {
            if(plan==null||!string.IsNullOrEmpty(plan.error))throw new InvalidOperationException(label+": "+plan?.error);
            if(!WallReconfiguration.Validate(plan,catalog,out var reason))throw new InvalidOperationException(label+": "+reason);
            foreach(var item in plan.removed)UnityEngine.Object.DestroyImmediate(item.gameObject);
            int index=0;
            foreach(var r in plan.added)
            {
                r.id="building-access:"+label+":"+index++;r.sceneName=scene.name;r.propertyId=plot.propertyId;
                Place(r,label);
            }
            Physics.SyncTransforms();WallTopology.RefreshScene(scene);
        }
        // Complete the 4m gap between the existing toilets and stair divider.
        var wallEntry=Entry("Wall_complete");
        var bridge=WallReconfiguration.Placement(catalog,plot,wallEntry,World(-6,-10),plot.Grid.rotation);
        if(bridge==null)
        {
            bridge=new WallChangePlan{plot=plot};
            bridge.added.Add(new BuildRecord{definitionId=wallEntry.id,propertyId=plot.propertyId,position=World(-6,-10),rotation=plot.Grid.rotation,scale=wallEntry.prefab.transform.localScale,finish=-1});
        }
        Change(bridge,"Vestibulo - cierre sur");
        var requested=new WallGeometry.Span(World(-22,-10),World(-22,-6));
        var touching=plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted&&p.GetComponent<WallTopology>()&&
            WallGeometry.World(p.GetComponent<WallTopology>()).Any(s=>s.Same(requested))).OrderByDescending(p=>WallGeometry.World(p.GetComponent<WallTopology>()).Count).ToArray();
        if(touching.Length==0)throw new InvalidOperationException("External entrance span not found.");
        var opening=WallReconfiguration.Opening(catalog,plot,touching[0],Entry("Wall_door_hole"),World(-22,-8));
        foreach(var duplicate in touching.Skip(1))
        {
            if(WallGeometry.World(duplicate.GetComponent<WallTopology>()).Count!=1)throw new InvalidOperationException("Ambiguous overlapping junction at the entrance.");
            if(!opening.removed.Contains(duplicate))opening.removed.Add(duplicate);
        }
        Change(opening,"Portal del bloque");
        var frame=plot.GetComponentsInChildren<PlacedBuildObject>().Single(p=>p.persistentId.StartsWith("building-access:Portal del bloque:")&&catalog.Find(p.definitionId).doorway.size.x>0);
        var door=Entry("Door");var socket=catalog.Find(frame.definitionId).doorway;
        var anchor=frame.transform.TransformPoint(socket.center-Vector3.up*socket.extents.y);
        var position=anchor-frame.transform.rotation*new Vector3(door.bounds.center.x,door.bounds.min.y,door.bounds.center.z);
        position=BuildPlacement.ClampToPlot(door,plot,position,frame.transform.rotation);
        Place(new BuildRecord{id="building-access:external-door",definitionId=door.id,propertyId=plot.propertyId,sceneName=scene.name,
            position=position,rotation=frame.transform.rotation,scale=door.prefab.transform.localScale,finish=-1},"Portal independiente del bloque");
        // The shop remains connected, but this doorway now marks its private boundary.
        var connecting=plot.GetComponentsInChildren<PlacedBuildObject>().Single(p=>p.persistentId=="solar-block:0:stair-east:-2:-6:door");
        var record=connecting.Capture();record.definitionId=Entry("Main_Door_Commercial").id;
        record.hasPropertyEntrance=true;record.entrance=new PropertyEntranceRecord{unitId=1000000,unitName="Local planta baja",category=PropertyCategory.Commercial,
            interiorPoint=new Vector3(door.bounds.center.x,.25f,-1)};
        if(UnityEngine.Object.FindObjectsByType<PropertyEntrance>(FindObjectsSortMode.None).Any(e=>e.unitId==record.entrance.unitId))
            throw new InvalidOperationException("Shop identity is already in use.");
        UnityEngine.Object.DestroyImmediate(connecting.gameObject);
        Place(record,"Acceso interior al local");
        Physics.SyncTransforms();WallTopology.RefreshScene(scene);
        Validate(plot);
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        Debug.Log("BUILDING_ACCESS_OK: independent exterior portal, shared stair vestibule and interior shop connection saved.");
    }
    static void Validate(BuildPlot plot)
    {
        var manager=plot.GetComponent<RoomConstruction>();manager.Rebuild();
        RoomConstruction.Room At(float x,float z)=>manager.rooms.Single(r=>Mathf.Abs(r.floor)<.1f&&r.shape.Contains(new Vector2(x,z)));
        var hall=At(-20,-8);var shop=At(4,0);
        if(hall==shop)throw new InvalidOperationException("Vestibule is not separated from the shop.");
        if(!hall.floorComplete||!hall.ceilingComplete)throw new InvalidOperationException("Vestibule has a missing floor or ceiling.");
        var units=plot.GetComponent<BuildingUnits>();
        var commercial=units.units.Single(u=>u.Id==1000000);
        if(!commercial.valid||!commercial.rooms.Contains(shop)||commercial.rooms.Contains(hall))throw new InvalidOperationException("Shop boundary includes common areas or is invalid.");
        Debug.Log($"BUILDING_ACCESS_VALIDATED rooms={manager.rooms.Count} shopRooms={commercial.rooms.Count} vestibule={hall.shape.min}->{hall.shape.max}");
    }
    public static void PlayTest()
    {
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var plot=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<BuildPlot>()).Single(p=>p.propertyId==1);
        Validate(plot);
        var doors=plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>p.persistentId=="building-access:external-door"||
            p.persistentId=="solar-block:0:stair-east:-2:-6:door").ToArray();
        if(doors.Length!=2)throw new InvalidOperationException("Both access doors must exist.");
        foreach(var door in doors)
        {
            var controller=door.GetComponentInChildren<JuegoCriminal.Interaction.DoorController>();
            if(!controller)throw new InvalidOperationException("Access door has no interaction controller.");
            var serialized=new SerializedObject(controller);
            var hinge=(Transform)serialized.FindProperty("doorPivot").objectReferenceValue;
            var rotation=hinge.localRotation;
            try
            {
                hinge.localRotation=rotation*Quaternion.AngleAxis(serialized.FindProperty("openAngle").floatValue,serialized.FindProperty("doorAxis").vector3Value);
                Physics.SyncTransforms();
                var entry=plot.catalog.Find(door.definitionId);
                var center=door.transform.TransformPoint(new Vector3(entry.bounds.center.x,entry.bounds.min.y,entry.bounds.center.z));
                for(int i=-8;i<=8;i++)
                {
                    var foot=center+door.transform.forward*(i*.25f);
                    var obstacles=Physics.OverlapCapsule(foot+Vector3.up*.4f,foot+Vector3.up*1.7f,.3f,~0,QueryTriggerInteraction.Ignore);
                    if(obstacles.Length>0)throw new InvalidOperationException("Access passage blocked: "+door.name+" "+string.Join(",",obstacles.Select(c=>c.name)));
                }
                Debug.Log("BUILDING_ACCESS_PASSAGE_OK: "+door.name);
            }
            finally{hinge.localRotation=rotation;Physics.SyncTransforms();}
        }
        BuildingStartupValidation.Play();
    }
    public static void Inspect()
    {
        var scene=EditorSceneManager.OpenScene(ScenePath);
        var plot=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<BuildPlot>()).Single(p=>p.propertyId==1);
        var rooms=plot.GetComponent<RoomConstruction>();rooms.Rebuild();
        foreach(var room in rooms.rooms)Debug.Log($"ACCESS_ROOM floor={room.floor} bounds={room.shape.min}->{room.shape.max} type={room.type}");
        foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>().Where(i=>!i.deleted))
        {
            var entry=plot.catalog.Find(item.definitionId);if(entry==null)continue;
            var local=plot.Grid.InverseTransformPoint(item.transform.position);
            if(entry.mount==BuildMount.Doorway||entry.prefab.name=="Stairs"||
                (local.y<1&&item.GetComponent<WallTopology>()&&local.x< -18))
                Debug.Log($"ACCESS_OBJECT id={item.persistentId} prefab={entry.prefab.name} local={local:F3} yaw={item.transform.eulerAngles.y} "+
                    (item.TryGetComponent<WallTopology>(out var wall)?string.Join(";",WallGeometry.World(wall).Select(s=>$"{plot.Grid.InverseTransformPoint(s.a):F2}->{plot.Grid.InverseTransformPoint(s.b):F2}")):""));
        }
    }
}
#endif
