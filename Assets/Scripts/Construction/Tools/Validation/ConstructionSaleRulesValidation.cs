#if UNITY_EDITOR
using System;
using System.Linq;
using JuegoCriminal.Construction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ConstructionSaleRulesValidation
{
    static void Audit(UnityEngine.SceneManagement.Scene scene,string label)
    {
        int wallPairs=0,floorPairs=0;
        foreach(var plot in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>()))
        {
            var items=plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted).ToArray();
            var walls=items.Where(p=>p.GetComponent<WallTopology>()).Select(p=>new{item=p,spans=WallGeometry.World(p.GetComponent<WallTopology>())}).ToArray();
            for(int i=0;i<walls.Length;i++)for(int j=i+1;j<walls.Length;j++)
                if(walls[i].spans.Any(a=>walls[j].spans.Any(b=>a.Same(b))))wallPairs++;
            var floors=items.Where(p=>p.ProtectedFloor).Select(p=>{var polygons=StairConstruction.Tile(p,plot.Grid,out float y);return new{polygons,y};}).ToArray();
            for(int i=0;i<floors.Length;i++)for(int j=i+1;j<floors.Length;j++)
            {
                if(Mathf.Abs(floors[i].y-floors[j].y)>.02f)continue;
                var remaining=floors[i].polygons;float before=remaining.Sum(p=>Mathf.Abs(RoomGeometry.SignedArea(p)));
                foreach(var polygon in floors[j].polygons)remaining=RoomGeometry.Subtract(remaining,polygon);
                if(before-remaining.Sum(p=>Mathf.Abs(RoomGeometry.SignedArea(p)))>.01f)floorPairs++;
            }
        }
        Debug.Log($"GEOMETRY_AUDIT {label} overlappingWallPairs={wallPairs} overlappingFloorPairs={floorPairs}");
    }
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Debug.Log("SALE_RULE_PASS "+label);}
    public static void Run()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var authored=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<PlacedBuildObject>()).Where(p=>!p.deleted).ToArray();
        var duplicateGroups=authored.GroupBy(p=>p.propertyId+":"+p.definitionId+":"+p.transform.position.ToString("F4")+":"+p.transform.rotation.ToString("F4")+":"+p.transform.lossyScale.ToString("F4")+":"+string.Join(";",p.Capture().floorTriangles?.Select(v=>v.ToString("F4"))??Array.Empty<string>())).Where(g=>g.Count()>1).ToArray();
        Debug.Log("SCENE_DUPLICATE_AUDIT objects="+authored.Length+" exactDuplicateGroups="+duplicateGroups.Length);
        foreach(var group in duplicateGroups)Debug.LogWarning("DUPLICATE_OBJECTS "+string.Join(",",group.Select(p=>p.name+" id="+p.persistentId)));
        Audit(scene,"authored scene");
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var savePath=System.IO.Path.Combine(Application.persistentDataPath,"saves","slot_1.json");
        if(System.IO.File.Exists(savePath))
        {
            var data=JsonUtility.FromJson<JuegoCriminal.Services.SaveData>(System.IO.File.ReadAllText(savePath));
            var persistence=new GameObject("Read-only save audit").AddComponent<ConstructionPersistence>();persistence.catalog=catalog;
            persistence.RestoreScene(data,scene);Audit(scene,"saved world restored in memory only");
        }
        int splitChecks=0;
        foreach(var plotToCheck in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>()))
        foreach(var item in plotToCheck.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted&&WallGeometry.Solid(catalog.Find(p.definitionId))))
        {
            var spans=WallGeometry.World(item.GetComponent<WallTopology>());if(spans.Count<2)continue;
            foreach(var span in spans)
            {
                var plan=WallReconfiguration.Removal(catalog,plotToCheck,item,(span.a+span.b)*.5f,out _);
                Check(WallReconfiguration.Validate(plan,catalog,out var reason),"Existing compound wall section removable: "+reason);splitChecks++;
            }
        }
        Debug.Log("SAVED_COMPOUND_WALL_CHECKS="+splitChecks);
        scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var entry=catalog.entries.First(e=>WallGeometry.Solid(e)&&WallGeometry.Local(e.prefab.GetComponent<WallTopology>()).Count==1);
        var stair=catalog.entries.Single(StairConstruction.IsStairs);
        var plot=new GameObject("Sale test").AddComponent<BuildPlot>();plot.propertyId=957;plot.catalog=catalog;plot.buildable=true;plot.Volume.isTrigger=true;plot.Volume.size=Vector3.one*300;
        PlacedBuildObject Spawn(BuildEntry e,Vector3 position)=>ConstructionPersistence.Spawn(catalog,new BuildRecord{id=Guid.NewGuid().ToString("N"),definitionId=e.id,propertyId=plot.propertyId,position=position,scale=e.prefab.transform.localScale,finish=-1},true,scene);
        var a=Spawn(entry,Vector3.zero);var b=Spawn(entry,Vector3.right*4);var upper=Spawn(entry,Vector3.up*7);
        var sale=new WallChangePlan{plot=plot};sale.removed.Add(a);StructuralDemolition.Expand(sale,catalog);
        Check(!sale.removed.Contains(upper),"One remaining wall keeps upper storey");
        sale.removed.Add(b);StructuralDemolition.Expand(sale,catalog);
        Check(sale.removed.Contains(upper),"Last wall includes upper storey");
        int count=sale.removed.Count;StructuralDemolition.Expand(sale,catalog);Check(sale.removed.Count==count,"Cascade is idempotent");
        var retained=new WallChangePlan{plot=plot};retained.removed.Add(a);retained.added.Add(a.Capture());StructuralDemolition.Expand(retained,catalog);
        Check(!retained.removed.Contains(upper),"Replacing walls does not demolish storeys");
        var origin=plot.FurnitureGridOffset;
        for(float x=-6;x<6;x+=.25f)
        {
            var snapped=plot.Grid.InverseTransformPoint(StairConstruction.SnapGrid(plot,new Vector3(x,7,x)));
            Check(Mathf.Abs((snapped.x-origin.x)/4-Mathf.Round((snapped.x-origin.x)/4))<.001f&&Mathf.Abs(snapped.y-7)<.001f,"Stair 4m grid "+x);
        }
        var credit=new StairBuildPlan{stairs=new BuildRecord{definitionId=stair.id}};
        for(int i=0;i<5;i++)credit.edits.Add((a,a.Capture(),new BuildRecord{deleted=true}));
        Check(credit.Cost(catalog)<0,"Floor refunds can produce a valid negative net price");
        Debug.Log("CONSTRUCTION_SALE_RULES_VALIDATION_OK");
    }
}
#endif
