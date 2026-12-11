#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using JuegoCriminal.Construction;
using UnityEditor;
using UnityEngine;

public static class PropertyEntranceSetup
{
    [MenuItem("Tools/Criminal Game/Properties/Create main entrance variants")]
    public static void Apply()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Exit Play mode first.");
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        var source=catalog.entries.Single(e=>e.prefab&&e.prefab.name=="Door");
        if(!AssetDatabase.IsValidFolder("Assets/Materials/PropertyDoors"))AssetDatabase.CreateFolder("Assets/Materials","PropertyDoors");
        Add("Main_Door_Housing",PropertyCategory.Housing,new Color(.38f,.22f,.10f));
        Add("Main_Door_Commercial",PropertyCategory.Commercial,new Color(.08f,.26f,.31f));
        EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
        Debug.Log("PROPERTY_ENTRANCE_SETUP_OK: two catalog variants, no scene objects modified.");

        void Add(string name,PropertyCategory category,Color tint)
        {
            string path="Assets/Prefabs/Construction/"+name+".prefab";
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(!prefab)
            {
                var root=PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(source.prefab));
                try
                {
                    root.name=name;
                    var entrance=root.AddComponent<PropertyEntrance>();
                    entrance.unitId=0;entrance.category=category;
                    // Sample inside at walkable height. Keep Blender's pivot;
                    // the door mesh is offset from it within the wall module.
                    entrance.interiorPoint=new Vector3(source.bounds.center.x,source.bounds.min.y+.25f,source.bounds.center.z+1);
                    var materials=new Dictionary<Material,Material>();
                    foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
                    {
                        var slots=renderer.sharedMaterials;
                        for(int i=0;i<slots.Length;i++)
                        {
                            var original=slots[i];if(!original)continue;
                            if(!materials.TryGetValue(original,out var material))
                            {
                                string materialPath=$"Assets/Materials/PropertyDoors/{name}_{materials.Count}.mat";
                                material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                                if(!material)
                                {
                                    material=new Material(original){name=name+"_"+original.name};
                                    if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",tint);
                                    else if(material.HasProperty("_Color"))material.SetColor("_Color",tint);
                                    AssetDatabase.CreateAsset(material,materialPath);
                                }
                                materials.Add(original,material);
                            }
                            slots[i]=material;
                        }
                        renderer.sharedMaterials=slots;
                    }
                    prefab=PrefabUtility.SaveAsPrefabAsset(root,path);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
            string id=AssetDatabase.AssetPathToGUID(path);
            if(catalog.Find(id)!=null)return; // Preserve any later authored tuning.
            var entry=JsonUtility.FromJson<BuildEntry>(JsonUtility.ToJson(source));
            entry.id=id;entry.title=name;entry.prefab=prefab;entry.hiddenInMenu=false;
            catalog.entries=catalog.entries.Append(entry).ToArray();
        }
    }
}
#endif
