#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;

public static class ClearSolarConstruction
{
    const string ScenePath="Assets/Scenes/10_World_City.unity";
    static BuildPlot Open()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play first");
        var scene=EditorSceneManager.OpenScene(ScenePath);
        return scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>(true)).Single(p=>p.propertyId==1);
    }
    public static void Inspect()
    {
        var plot=Open();
        Debug.Log($"SOLAR_INSPECT objects={plot.GetComponentsInChildren<PlacedBuildObject>(true).Length}");
        foreach(var collider in plot.GetComponentsInChildren<Collider>(true).Where(c=>!c.isTrigger&&!c.GetComponentInParent<PlacedBuildObject>()))
            Debug.Log("SOLAR_UNMARKED_COLLIDER "+AnimationUtility.CalculateTransformPath(collider.transform,plot.transform));
        var foundations=plot.GetComponentsInChildren<PlacedBuildObject>(true).Where(p=>p.ProtectedFloor&&!FloorEditing.CanRemove(p)&&!p.deleted).ToArray();
        Debug.Log("SOLAR_FOUNDATIONS "+foundations.Length);
    }
    public static void Apply()
    {
        var plot=Open();
        string backup="Documentation/SolarClearBackup/10_World_City."+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".unity";
        Directory.CreateDirectory(Path.GetDirectoryName(backup));File.Copy(ScenePath,backup,false);
        var kept=new HashSet<string>();int removed=0;
        foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>(true))
        {
            if(!item||item.GetComponentInParent<BuildPlot>()!=plot)continue;
            bool foundation=!item.deleted&&item.ProtectedFloor&&!FloorEditing.CanRemove(item);
            string key=item.definitionId+"|"+item.transform.position.ToString("R")+"|"+item.transform.rotation.ToString("R")+"|"+item.transform.lossyScale.ToString("R");
            if(item.GetComponent<RoomFloorPatch>() is RoomFloorPatch patch)key+="|"+string.Join(";",(patch.triangles??Array.Empty<Vector3>()).Select(v=>v.ToString("R")));
            if(foundation&&kept.Add(key))continue;
            UnityEngine.Object.DestroyImmediate(item.gameObject);removed++;
        }
        foreach(var employee in plot.GetComponentsInChildren<ShopEmployee>(true))UnityEngine.Object.DestroyImmediate(employee.gameObject);
        foreach(var zone in plot.GetComponentsInChildren<ReflectionZone>(true))
            if(zone.name.StartsWith("Room reflection ",StringComparison.Ordinal))UnityEngine.Object.DestroyImmediate(zone.gameObject);
        var ledger=plot.GetComponent<BuildDeletionLedger>();if(ledger)UnityEngine.Object.DestroyImmediate(ledger);
        var rooms=plot.GetComponent<RoomConstruction>();if(rooms)rooms.Rebuild();
        var remaining=plot.GetComponentsInChildren<PlacedBuildObject>(true);
        if(remaining.Length==0||remaining.Any(p=>!p.ProtectedFloor||FloorEditing.CanRemove(p)||p.deleted)||plot.GetComponentsInChildren<WallTopology>(true).Length>0)
            throw new InvalidOperationException("Unexpected construction remains; scene NOT saved");
        EditorSceneManager.MarkSceneDirty(plot.gameObject.scene);EditorSceneManager.SaveScene(plot.gameObject.scene);
        Debug.Log($"SOLAR_CLEAR_OK removed={removed} foundation={remaining.Length} backup={backup}");
    }
}
#endif
