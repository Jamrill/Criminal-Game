#if UNITY_EDITOR
using System;
using System.Linq;
using JuegoCriminal.Construction;
using UnityEditor;
using UnityEngine;

public static class ShopEmployeeSetup
{
    public static void Apply()
    {
        const string path="Assets/Resources/NPC/ShopEmployee.prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(path))
        {
            var existing=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var body=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab").GetComponent<CharacterController>();
                var collider=existing.GetComponent<CapsuleCollider>();collider.radius=body.radius;collider.height=body.height;collider.center=body.center;
                PrefabUtility.SaveAsPrefabAsset(existing,path);AssetDatabase.SaveAssets();
            }
            finally{PrefabUtility.UnloadPrefabContents(existing);}
            Debug.Log("SHOP_EMPLOYEE_EXISTS: capsule matches player dimensions");return;
        }
        if(!AssetDatabase.IsValidFolder("Assets/Resources"))AssetDatabase.CreateFolder("Assets","Resources");
        if(!AssetDatabase.IsValidFolder("Assets/Resources/NPC"))AssetDatabase.CreateFolder("Assets/Resources","NPC");
        var player=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab");
        var source=player.GetComponentsInChildren<Animator>(true).Single();
        if(!source.avatar||!source.runtimeAnimatorController)throw new InvalidOperationException("Player animator is not configured.");
        var root=new GameObject("ShopEmployee");
        try
        {
            var visual=UnityEngine.Object.Instantiate(source.gameObject,root.transform);
            visual.name="EmployeeVisual";
            foreach(var behaviour in visual.GetComponentsInChildren<MonoBehaviour>(true))UnityEngine.Object.DestroyImmediate(behaviour);
            foreach(var collider in visual.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(collider);
            foreach(var camera in visual.GetComponentsInChildren<Camera>(true))UnityEngine.Object.DestroyImmediate(camera.gameObject);
            foreach(var t in visual.GetComponentsInChildren<Transform>(true))t.gameObject.tag="Untagged";
            var animator=visual.GetComponent<Animator>();animator.applyRootMotion=false;
            var staff=root.AddComponent<ShopEmployee>();staff.animator=animator;
            var capsule=root.AddComponent<CapsuleCollider>();var body=player.GetComponent<CharacterController>();capsule.radius=body.radius;capsule.height=body.height;capsule.center=body.center;
            if(visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length==0)throw new InvalidOperationException("Animator subtree contains no character meshes.");
            PrefabUtility.SaveAsPrefabAsset(root,path);AssetDatabase.SaveAssets();
            Debug.Log("SHOP_EMPLOYEE_SETUP_OK: player visual rig and controller, no player gameplay components.");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
