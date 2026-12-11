#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class PropertyBrowsingSetup
{
    const string UIPrefab="Assets/Prefabs/UI/ConstructionUI.prefab";
    const string WorldScene="Assets/Scenes/10_World_City.unity";
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Exit Play mode before setting up the property tablet.");
        string backup="Documentation/PropertyBrowsingBackup/"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");Directory.CreateDirectory(backup);
        File.Copy(UIPrefab,Path.Combine(backup,Path.GetFileName(UIPrefab)));
        File.Copy(WorldScene,Path.Combine(backup,Path.GetFileName(WorldScene)));
        var prefab=PrefabUtility.LoadPrefabContents(UIPrefab);
        try
        {
            var view=prefab.GetComponent<BuildMenuView>();if(!view||!view.tablet)throw new Exception("Construction UI tablet is missing.");
            TabletLayout.EnsurePropertyBrowsing(view.tablet);view.tablet.Initialize();
            PrefabUtility.SaveAsPrefabAsset(prefab,UIPrefab);
        }
        finally{PrefabUtility.UnloadPrefabContents(prefab);}
        var scene=EditorSceneManager.OpenScene(WorldScene,OpenSceneMode.Single);
        var plot=UnityEngine.Object.FindObjectsByType<BuildPlot>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(p=>p.gameObject.scene==scene&&p.propertyId==1);
        if(plot)
        {
            if(string.IsNullOrWhiteSpace(plot.address))plot.address="Calle Inventada, 1";
            plot.category=PropertyCategory.Housing;
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();Debug.Log("PROPERTY_BROWSING_SETUP_OK backup="+backup);
    }
}
#endif
