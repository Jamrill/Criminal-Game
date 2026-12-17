#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using JuegoCriminal.Construction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Collections;
using Object=UnityEngine.Object;

public static class ConstructionDetailValidation
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Debug.Log("DETAIL_PASS "+label);}
    public static void Run()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var plot=new GameObject("Regression fixture").AddComponent<BuildPlot>();plot.propertyId=997;plot.catalog=catalog;plot.Volume.isTrigger=true;plot.Volume.size=new Vector3(100,70,100);
        var wall=catalog.entries.First(e=>e.prefab&&e.prefab.name=="Wall_complete");
        var stairs=catalog.entries.First(StairConstruction.IsStairs);var floor=catalog.entries.First(FloorEditing.IsFloor);
        var manager=plot.gameObject.AddComponent<RoomConstruction>();manager.RefreshForEditing();
        for(int yaw=0;yaw<360;yaw+=90)
        {
            var rotation=Quaternion.Euler(0,yaw,0);
            Vector3 P(float x,float z)=>rotation*new Vector3(x,0,z);
            var first=StairAdaptation.Wall(wall,plot,P(0,0),P(4,0));
            var stroke=new WallBuildStroke();
            foreach(int sign in new[]{-1,1})foreach(float fraction in new[]{.02f,.25f,.49f,.75f,.98f})
            {
                stroke.Begin(wall,plot,first.position,first.rotation);
                int expected=sign>0?2:-3;
                var target=stroke.Target(P((expected+fraction)*4,0));
                var records=new List<BuildRecord>{first};
                while(stroke.Next(target,out var next,out int index))
                {Check(Math.Abs(index)<=3,"Stroke bounded");stroke.Commit(index);records.Add(new BuildRecord{definitionId=wall.id,propertyId=997,position=next,rotation=first.rotation,scale=wall.prefab.transform.localScale,finish=-1});}
                Check(records.Count==Math.Abs(expected)+1,$"Pointer anywhere in final span includes it yaw={yaw} sign={sign} fraction={fraction}");
                Check(stroke.Trim(stroke.Target(P(1,0)))&&!stroke.Next(stroke.Target(P(1,0)),out _,out _),"Return to first span retracts preview");
            }
            foreach(int sign in new[]{-1,1})
            {
                int start=sign>0?0:-12,end=sign>0?12:4;
                var neighbour=StairAdaptation.Wall(wall,plot,P(sign>0?end:start,0),P(sign>0?end:start,4));neighbour.id=Guid.NewGuid().ToString();
                var existing=ConstructionPersistence.Spawn(catalog,neighbour,true,scene);Physics.SyncTransforms();
                var records=Enumerable.Range(0,(end-start)/4).Select(i=>StairAdaptation.Wall(wall,plot,P(start+i*4,0),P(start+(i+1)*4,0))).ToList();
                var plan=WallReconfiguration.Stroke(catalog,plot,records);
                Check(WallReconfiguration.Validate(plan,catalog,out var reason),"Final wall joins existing corner: "+reason);
                Object.DestroyImmediate(existing.gameObject);
            }
            var record=new BuildRecord{id="detail-stair",definitionId=stairs.id,propertyId=997,rotation=rotation,scale=stairs.prefab.transform.localScale,finish=-1};
            StairConstruction.Passage(catalog,plot,record,out var bounds,out float level);
            var holes=StairConstruction.FloorOpenings(catalog,plot,record);
            Check(holes.Count==1 && Mathf.Abs(Mathf.Abs(RoomGeometry.SignedArea(holes[0]))-144)<.001f,"One continuous 3 x 3 stair opening yaw="+yaw);
            var step=ConstructionPersistence.Spawn(catalog,record,true,scene);
            var region=new RoomGeometry.Region{min=bounds.min,max=bounds.max,outline=holes[0]};
            Check(RoomGeometry.Missing(StairConstruction.WithPassages(region,plot,level,false),new List<List<Vector2>>()).Count==0,"Manual floors exclude all nine cells");
            Check(RoomGeometry.Missing(StairConstruction.WithPassages(region,plot,level,true),new List<List<Vector2>>()).Count==0,"Automatic ceilings exclude all nine cells");
            Check(StairConstruction.WithPassages(region,plot,level*2,false).holes.Count==0,"No phantom opening on next storey");
            // Legacy saved full tiles spanning the stairwell, plus a higher roof.
            var large=new List<Vector2>{new(-20,-20),new(20,-20),new(20,20),new(-20,20)};
            foreach(float height in new[]{level,level*2})
                foreach(var tile in manager.PlanTiles(new(){large},height,floor))ConstructionPersistence.Spawn(catalog,tile,true,scene);
            int stairColliders=step.GetComponentsInChildren<Collider>().Length;
            Check(StairConstruction.RefreshExistingOpenings(plot)>0,"Legacy ceiling obstruction repaired");
            Check(StairConstruction.RefreshExistingOpenings(plot)==0,"Repair is idempotent");
            float covered=0,upper=0;
            foreach(var tile in plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted&&p.ProtectedFloor))
            {
                foreach(var polygon in StairConstruction.Tile(tile,plot.Grid,out float height))
                {
                    var area=RoomGeometry.AreaInRectangle(new RoomGeometry.Region{outline=polygon,min=polygon.Aggregate(Vector2.Min),max=polygon.Aggregate(Vector2.Max)},bounds.min,bounds.max);
                    if(Mathf.Abs(height-level)<.06f)covered+=area;else if(Mathf.Abs(height-level*2)<.06f)upper+=area;
                }
            }
            Check(covered<.001f&&Mathf.Abs(upper-144)<.001f,"Repair clears only current stair ceiling");
            var landingPolygons=StairConstruction.PrefabFloors(stairs,plot,record,level);
            Check(landingPolygons.Count>0,"Stair prefab has authored upper landing coverage");
            foreach(var tile in plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted&&p.ProtectedFloor))
            {
                var pieces=StairConstruction.Tile(tile,plot.Grid,out float height);if(Mathf.Abs(height-level)>.06f)continue;
                float before=pieces.Sum(p=>Mathf.Abs(RoomGeometry.SignedArea(p)));
                foreach(var polygon in landingPolygons)pieces=RoomGeometry.Subtract(pieces,polygon);
                Check(Mathf.Abs(before-pieces.Sum(p=>Mathf.Abs(RoomGeometry.SignedArea(p))))<.001f,"No tile overlaps the authored upper landing");
            }
            Check(step.GetComponentsInChildren<Collider>().Length==stairColliders,"Authored stair and landings remain intact");
            var manual=FloorConstruction.Plan(floor,plot,new Vector3(-20,level,-20),new Vector3(16,level,16));
            Check(string.IsNullOrEmpty(manual.error)&&manual.additions.Count==0,"Dragging over repaired floor cannot refill stairwell");
            Object.DestroyImmediate(step.gameObject);
            Check(StairConstruction.WithPassages(region,plot,level,true).holes.Count==0,"Removing stairs does not leave permanent ceiling exclusion");
            foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>())Object.DestroyImmediate(item.gameObject);
            var ledger=plot.GetComponent<BuildDeletionLedger>();if(ledger)Object.DestroyImmediate(ledger);
        }
        Debug.Log("CONSTRUCTION_DETAIL_VALIDATION_OK");
        StairOpenAirValidation.Run();
        RooftopRulesValidation.Run();
        InspectNormals();
    }

    public static void InspectNormals()
    {
        foreach(string name in new[]{"Counter","Central_display_unit","Display_shelving_unit"})
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Furniture/"+name+".prefab");
            foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                using var data=MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);
                var mesh=data[0];
                using var vertices=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp);
                using var normals=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp);
                mesh.GetVertices(vertices);mesh.GetNormals(normals);
                int faces=0,smoothed=0;float maxAngle=0;
                for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    var desc=mesh.GetSubMesh(sub);if(desc.topology!=MeshTopology.Triangles)continue;
                    using var indices=new NativeArray<int>(desc.indexCount,Allocator.Temp);mesh.GetIndices(indices,sub);
                    for(int i=0;i+2<indices.Length;i+=3)
                    {
                        int a=indices[i],b=indices[i+1],c=indices[i+2];
                        var normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                        if(normal.sqrMagnitude<.0000001f)continue;
                        float angle=Mathf.Max(Vector3.Angle(normal,normals[a]),Vector3.Angle(normal,normals[b]),Vector3.Angle(normal,normals[c]));
                        faces++;if(angle>20)smoothed++;maxAngle=Mathf.Max(maxAngle,angle);
                    }
                }
                Debug.Log($"DETAIL_NORMAL_AUDIT {name}/{filter.name}: faces={faces} smoothedOver20Degrees={smoothed} maxAngle={maxAngle}");
            }
        }
    }

    public static void Inspect()
    {
        foreach(string name in new[]{"Counter","Central_display_unit","Display_shelving_unit"})
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Furniture/"+name+".prefab");
            foreach(var r in prefab.GetComponentsInChildren<Renderer>(true))foreach(var m in r.sharedMaterials)
                if(m)Debug.Log($"DETAIL_MATERIAL {name}/{r.name}: {AssetDatabase.GetAssetPath(m)} {m.name} shader={m.shader.name} smoothness={(m.HasProperty("_Smoothness")?m.GetFloat("_Smoothness"):-1)} metallic={(m.HasProperty("_Metallic")?m.GetFloat("_Metallic"):-1)} color={m.color}");
            foreach(var f in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                string path=AssetDatabase.GetAssetPath(f.sharedMesh);
                if(AssetImporter.GetAtPath(path) is ModelImporter importer)Debug.Log($"DETAIL_NORMALS {name}/{f.name} path={path} normals={importer.importNormals} smoothing={importer.normalSmoothingAngle}");
            }
        }
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var plot=new GameObject("Detail fixture").AddComponent<BuildPlot>();plot.propertyId=997;plot.catalog=catalog;plot.Volume.isTrigger=true;plot.Volume.size=new Vector3(24.5f,70,24.5f);plot.fitFurnitureGridToPlot=true;
        var wall=catalog.entries.First(e=>e.prefab&&e.prefab.name=="Wall_complete");
        for(int yaw=0;yaw<360;yaw+=90)
        {
            foreach(var old in plot.GetComponentsInChildren<PlacedBuildObject>())Object.DestroyImmediate(old.gameObject);
            var rot=Quaternion.Euler(0,yaw,0);
            Vector3 P(float x,float z)=>rot*new Vector3(x,0,z);
            var neighbour=StairAdaptation.Wall(wall,plot,P(12,0),P(12,4));neighbour.id=Guid.NewGuid().ToString();
            ConstructionPersistence.Spawn(catalog,neighbour,true,scene);Physics.SyncTransforms();
            var first=StairAdaptation.Wall(wall,plot,P(0,0),P(4,0));
            var stroke=new WallBuildStroke();stroke.Begin(wall,plot,first.position,first.rotation);
            var records=new List<BuildRecord>{first};
            for(int i=1;i<=2;i++)
            {
                var next=StairAdaptation.Wall(wall,plot,P(i*4,0),P(i*4+4,0));
                var single=WallReconfiguration.Placement(catalog,plot,wall,next.position,next.rotation);
                bool singleValid=single!=null?WallReconfiguration.Validate(single,catalog,out _):BuildPlacement.IsValid(wall,plot,next.position,next.rotation,next.cellCenter);
                records.Add(next);var batch=WallReconfiguration.Stroke(catalog,plot,records);
                bool valid=WallReconfiguration.Validate(batch,catalog,out var reason);
                Debug.Log($"DETAIL_WALL yaw={yaw} index={i} single={singleValid} batch={valid} reason={reason}");
            }
            foreach(float aim in new[]{8f,9f,10f,11f,12f,15f})
            {
                var position=BuildPlacement.ClampToPlot(wall,plot,BuildPlacement.Position(wall,plot.SnapOrigin(P(aim,0)),first.rotation),first.rotation);
                stroke.Next(position,out var next,out int index);
                Debug.Log($"DETAIL_AIM yaw={yaw} cursor={aim} position={position} next={next} index={index} first={first.position}");
            }
        }
        var stair=catalog.entries.First(StairConstruction.IsStairs);
        var record=new BuildRecord{definitionId=stair.id,position=Vector3.zero,rotation=Quaternion.identity,scale=stair.prefab.transform.localScale};
        StairConstruction.Passage(catalog,plot,record,out var passage,out var level);
        Debug.Log($"DETAIL_STAIR footprint={StairConstruction.LocalFootprint(stair)} passage={passage} top={level} holes={string.Join(";",StairConstruction.FloorOpenings(catalog,plot,record).Select(h=>string.Join(",",h)))}");
        Debug.Log("CONSTRUCTION_DETAIL_INSPECT_OK");
    }
}
#endif
