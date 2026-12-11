#if UNITY_EDITOR
using System;
using System.Linq;
using System.Diagnostics;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug=UnityEngine.Debug;
public static class BuildingSaleValidation
{
    static void Time(string label,Action action)
    {Debug.Log("SALE_BEGIN "+label);var timer=Stopwatch.StartNew();action();Debug.Log("SALE_TIME "+label+" ms="+timer.Elapsed.TotalMilliseconds.ToString("F2"));}
    public static void Regressions()
    {
        RoomConstructionValidation.Geometry();RoomConstructionValidation.FoundationCoverage();RoomUseValidation.Run();Run();
        Debug.Log("BUILDING_SALE_REGRESSIONS_OK");
    }
    public static void Run()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var plot=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>()).Single(p=>p.propertyId==1);
        BuildPlot.Active.Add(plot);
        foreach(var floor in plot.GetComponentsInChildren<BuildFloorCoverage>())BuildFloorCoverage.Active.Add(floor);
        var root=new GameObject("Sale validation; no disk saves");var save=root.AddComponent<SaveService>();
        save.SetCurrent(new SaveData{slotId=1,players=new[]{new PlayerSaveData{playerId="host",money=5000000,ownedProperties=new[]{plot.propertyId}}}});
        var money=root.AddComponent<EconomyService>();money.Bind(save,"host");var owner=root.AddComponent<PropertyService>();owner.Bind(save,"host");
        var rooms=plot.GetComponent<RoomConstruction>();
        Time("initial topology",()=>WallTopology.RefreshScene(scene));Time("initial rooms",()=>rooms.Rebuild());
        CheckVariants(plot);
        foreach(var kind in new[]{"furniture","wall","floor"})
        {
            var item=plot.GetComponentsInChildren<PlacedBuildObject>().FirstOrDefault(p=>!p.deleted &&
                (kind=="wall"?p.GetComponent<WallTopology>()!=null:kind=="floor"?p.ProtectedFloor&&FloorEditing.CanRemove(p):!p.ProtectedFloor&&!p.GetComponent<WallTopology>()&&plot.catalog.Find(p.definitionId)?.category==BuildCategory.Furniture));
            if(!item){Debug.Log("SALE_SKIP "+kind);continue;}
            Debug.Log("SALE_TARGET "+kind+" "+item.name);
            Time(kind+" transaction",()=>{if(!ConstructionEconomy.Sell(plot.catalog,item,money))throw new Exception("Sale rejected");});
            Time(kind+" topology",()=>WallTopology.RefreshScene(scene));
            CheckVariants(plot);
            Time(kind+" rooms",()=>rooms.Rebuild(true,money));
            Debug.Log("SALE_STATE rooms="+rooms.rooms.Count+" objects="+plot.GetComponentsInChildren<PlacedBuildObject>().Length+" warning="+rooms.Warning);
        }
        Debug.Log("BUILDING_SALE_VALIDATION_OK");
    }
    static void CheckVariants(BuildPlot plot)
    {
        var walls=plot.GetComponentsInChildren<WallTopology>();
        // An unbounded candidate disables the new broad phase, retaining the old
        // exhaustive polygon coverage calculation as a correctness oracle.
        var exhaustive=BuildFloorCoverage.CaptureCoverage().Select(c=>new BuildFloorCoverage.Coverage(c.floor,new Bounds(Vector3.zero,Vector3.one*10000000))).ToArray();
        foreach(var wall in walls.Where(w=>w.automaticVariants && w.wall && w.connections?.Length>=2))
        {
            bool closed=wall.connections.All(p=>walls.Any(other=>other!=wall&&other.connections!=null&&WallGeometry.Contacts(other).Any(q=>Vector3.Distance(wall.transform.TransformPoint(p),other.transform.TransformPoint(q))<.06f)));
            bool above=WallGeometry.CoveredAbove(wall,walls);if(closed&&!above)above=BuildFloorCoverage.Covers(wall,exhaustive);
            if(closed&&above&&!WallGeometry.CoveredAbove(wall,walls,true)&&!BuildFloorCoverage.Covers(wall,exhaustive,true))above=false;
            int expected=WallTopology.ChooseVariant(closed,above);
            if(wall.variants[expected]&&wall.currentVariant!=expected)throw new Exception("Changed wall cap result: "+wall.name);
        }
        Debug.Log("SALE_VARIANTS_MATCH_REFERENCE count="+walls.Length);
    }
}
#endif
