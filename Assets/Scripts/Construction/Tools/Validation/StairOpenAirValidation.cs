#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using JuegoCriminal.Construction;
public static class StairOpenAirValidation
{
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Debug.Log("OPEN_STAIR_PASS "+label);}
    public static void Run()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var stairs=catalog.entries.Single(StairConstruction.IsStairs);
        var floor=catalog.entries.First(e=>FloorEditing.IsFloor(e));
        var plot=new GameObject("Stair rule test").AddComponent<BuildPlot>();plot.propertyId=957;plot.catalog=catalog;plot.buildable=true;plot.Volume.isTrigger=true;plot.Volume.size=Vector3.one*200;
        var manager=plot.gameObject.AddComponent<RoomConstruction>();
        // The stair planner no longer initializes/rebuilds the room system.
        manager.RefreshForEditing();
        foreach(float yaw in new[]{0,90,180,270})
        {
            var record=new BuildRecord{id="stairs",definitionId=stairs.id,propertyId=957,position=Vector3.zero,rotation=Quaternion.Euler(0,yaw,0),scale=Vector3.one,finish=-1};
            Check(StairConstruction.Passage(catalog,plot,record,out var opening,out float level),"Passage yaw="+yaw);
            var holes=StairConstruction.FloorOpenings(catalog,plot,record);
            var region=new RoomGeometry.Region{min=opening.min,max=opening.max,outline=new(){opening.min,new(opening.xMax,opening.yMin),opening.max,new(opening.xMin,opening.yMax)}};
            Check(holes.Count>0 && holes.SelectMany(p=>p).All(p=>Mathf.Abs(p.x/4-Mathf.Round(p.x/4))<.001f&&Mathf.Abs(p.y/4-Mathf.Round(p.y/4))<.001f),"Flight openings follow whole grid cells yaw="+yaw);
            var plan=StairConstruction.Plan(catalog,plot,record);
            Check(string.IsNullOrEmpty(plan.error),"Plan valid yaw="+yaw+" "+plan.error);
            Check(plan.additions.Count==0,"Prefab only: no generated walls, floors or supports yaw="+yaw);
            var item=ConstructionPersistence.Spawn(catalog,record,true,scene);
            var stacked=new BuildRecord{id="upper",definitionId=stairs.id,propertyId=957,position=Vector3.up*level,rotation=record.rotation,scale=Vector3.one,finish=-1};
            Check(StairConstruction.SpaceAvailable(catalog,plot,stacked),"Same pivot on next storey allowed yaw="+yaw);
            Physics.SyncTransforms();
            Check(BuildPlacement.IsValid(stairs,plot,stacked.position,stacked.rotation,stacked.position),"Physical stacked placement allowed yaw="+yaw);
            StairConstruction.Landing(catalog,plot,record,out var landing,out _);
            var access=new RoomGeometry.Region{min=landing.min,max=landing.max,outline=new(){landing.min,new(landing.xMax,landing.yMin),landing.max,new(landing.xMin,landing.yMax)}};
            foreach(var r in manager.PlanTiles(new List<List<Vector2>>{access.outline},level,floor))
            {
                var tile=ConstructionPersistence.Spawn(catalog,r,true,scene);
                Check(!FloorEditing.CanRemove(tile),"Upper access protected yaw="+yaw);
                UnityEngine.Object.DestroyImmediate(tile.gameObject);
            }
            var roof=StairConstruction.WithPassages(region,plot,level*2);
            Check(roof.holes.Count==0,"A lower stair does not reserve the next storey roof yaw="+yaw);
            UnityEngine.Object.DestroyImmediate(item.gameObject);
            var roofTiles=manager.PlanTiles(new List<List<Vector2>>{region.outline},level*2,floor).Select(r=>ConstructionPersistence.Spawn(catalog,r,true,scene)).ToArray();
            plan=StairConstruction.Plan(catalog,plot,record);
            Check(string.IsNullOrEmpty(plan.error)&&!plan.edits.Any(e=>roofTiles.Contains(e.item)),"Existing roof above next storey remains intact yaw="+yaw);
            foreach(var tile in roofTiles)UnityEngine.Object.DestroyImmediate(tile.gameObject);
            var firstPlan=StairConstruction.Plan(catalog,plot,record);
            var built=ConstructionPersistence.Spawn(catalog,record,true,scene);
            foreach(var r in firstPlan.additions){r.id=Guid.NewGuid().ToString("N");ConstructionPersistence.Spawn(catalog,r,true,scene);}
            Physics.SyncTransforms();
            var nextPlan=StairConstruction.Plan(catalog,plot,stacked);
            Check(nextPlan.additions.Count==0&&string.IsNullOrEmpty(nextPlan.error)&&StairConstruction.Validate(nextPlan,catalog),"Stacked prefab-only transaction valid yaw="+yaw+" "+nextPlan.error);
            ConstructionPersistence.Spawn(catalog,stacked,true,scene);
            StairConstruction.Landing(catalog,plot,stacked,out var entrance,out float entranceHeight,true);
            foreach(var placed in plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>p.ProtectedFloor&&StairConstruction.SupportsAccess(p)).ToArray())UnityEngine.Object.DestroyImmediate(placed.gameObject);
            Physics.SyncTransforms();
            var start=plot.Grid.TransformPoint(new Vector3(entrance.center.x,entranceHeight,entrance.center.y));
            var repair=FloorConstruction.Plan(floor,plot,start,start);
            var blockers=new List<Collider>();FloorConstruction.Validate(repair,blockers);
            Debug.Log($"ACCESS_REPAIR rect={entrance} level={entranceHeight} additions={repair.additions.Count} error={repair.error} blockers={string.Join(",",blockers.Select(b=>b.name+":"+b.bounds))}");
            var offset=plot.FurnitureGridOffset;
            var tileMin=offset+new Vector2(Mathf.Floor((entrance.center.x-offset.x)/4)*4,Mathf.Floor((entrance.center.y-offset.y)/4)*4);
            var tileRegion=new RoomGeometry.Region{min=tileMin,max=tileMin+Vector2.one*4,outline=new(){tileMin,tileMin+Vector2.right*4,tileMin+Vector2.one*4,tileMin+Vector2.up*4}};
            bool alreadySupported=RoomGeometry.Missing(tileRegion,manager.SurfacesAt(entranceHeight,false)).Count==0;
            Check(repair.additions.Count>0?FloorConstruction.Validate(repair):alreadySupported,"Access can be repaired or is already supplied by prefab, never blocked empty yaw="+yaw);
            foreach(var placed in plot.GetComponentsInChildren<PlacedBuildObject>())UnityEngine.Object.DestroyImmediate(placed.gameObject);
        }
        Debug.Log("STAIR_OPEN_AIR_VALIDATION_OK");
    }
}
#endif
