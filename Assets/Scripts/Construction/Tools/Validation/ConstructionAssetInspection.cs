#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using JuegoCriminal.Construction;

public static class ConstructionAssetInspection
{
    public static void Run()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var walls=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<WallTopology>()).ToArray();
        Debug.Log($"ASSET_WALLS total={walls.Length} automatic={walls.Count(w=>w.automaticVariants)}");
        foreach(var path in AssetDatabase.FindAssets("t:Model",new[]{"Assets/Original_assets/furniture"}).Select(AssetDatabase.GUIDToAssetPath)
            .Where(p=>p.ToLowerInvariant().Contains("sink")||p.ToLowerInvariant().Contains("bathtub")))
        {
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach(var mesh in model.GetComponentsInChildren<MeshFilter>(true))
                Debug.Log($"ASSET_MODEL {path} child={AnimationUtility.CalculateTransformPath(mesh.transform,model.transform)} vertices={mesh.sharedMesh.vertexCount} triangles={mesh.sharedMesh.triangles.Length/3} bounds={mesh.sharedMesh.bounds} position={mesh.transform.localPosition}");
        }
        Debug.Log("CONSTRUCTION_ASSET_INSPECTION_OK");
    }
    public static void ValidateBathroom()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        foreach(var name in new[]{"Sink","Bathtub"})
        {
            var entries=catalog.entries.Where(e=>e.prefab&&e.prefab.name==name).ToArray();
            if(entries.Length!=1||entries[0].roomUse!=RoomUse.Bathroom)throw new System.Exception("Bathroom catalogue: "+name);
            var prefab=entries[0].prefab;
            if(prefab.GetComponentsInChildren<Collider>().Length!=1)throw new System.Exception("Duplicate LOD collision");
            if(name=="Bathtub")
            {
                var lods=prefab.GetComponent<LODGroup>().GetLODs();
                if(lods.Length!=2||lods[0].renderers.Intersect(lods[1].renderers).Any())throw new System.Exception("LOD renderer overlap");
                var preview=JuegoCriminal.Construction.MeshPreview.Create(prefab,Vector3.zero,Quaternion.identity,Vector3.one,null,"LOD validation");
                try{if(preview.Root.GetComponentsInChildren<MeshRenderer>().Length!=lods[0].renderers.Length)throw new System.Exception("Preview draws multiple LODs");}
                finally{preview.Dispose();}
            }
        }
        Debug.Log("BATHROOM_LOD_VALIDATION_OK");
    }
}
#endif
