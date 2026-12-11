#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using JuegoCriminal.Construction;

public static class BathroomFurnitureSetup
{
    public static void Run()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        Create(catalog,"Sink","Assets/Original_assets/furniture/Sink.fbx",150,false);
        Create(catalog,"Bathtub","Assets/Original_assets/furniture/bathtub.fbx",300,true);
        EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
        Debug.Log("BATHROOM_FURNITURE_OK");
    }
    static void Create(BuildCatalog catalog,string name,string source,int price,bool lod)
    {
        string path="Assets/Prefabs/Furniture/"+name+".prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(path))throw new InvalidOperationException("Refusing to overwrite existing prefab: "+path);
        var root=new GameObject(name);
        try
        {
            var visual=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source));
            visual.transform.SetParent(root.transform,false);
            var renderers=root.GetComponentsInChildren<MeshRenderer>();
            var bounds=new Bounds();bool first=true;
            foreach(var r in renderers){if(first){bounds=r.bounds;first=false;}else bounds.Encapsulate(r.bounds);}
            var box=root.AddComponent<BoxCollider>();box.center=bounds.center;box.size=bounds.size;
            if(lod)
            {
                var low=renderers.Where(r=>r.name.EndsWith("_LOD",StringComparison.OrdinalIgnoreCase)).Cast<Renderer>().ToArray();
                var high=renderers.Where(r=>!low.Contains(r)).Cast<Renderer>().ToArray();
                if(low.Length==0||high.Length==0)throw new InvalidOperationException("Missing authored bathtub LOD");
                var group=root.AddComponent<LODGroup>();
                group.SetLODs(new[]{new LOD(.2f,high),new LOD(.005f,low)});group.RecalculateBounds();
            }
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,path);
            var entry=new BuildEntry{id=AssetDatabase.AssetPathToGUID(path),title=name,prefab=prefab,
                category=BuildCategory.Furniture,bounds=bounds,price=price,roomUse=RoomUse.Bathroom,
                footprintCells=new Vector2Int(Mathf.CeilToInt(bounds.size.x/4),Mathf.CeilToInt(bounds.size.z/4))};
            catalog.entries=catalog.entries.Concat(new[]{entry}).ToArray();
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
