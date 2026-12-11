#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using JuegoCriminal.Interaction;
using JuegoCriminal.Player;
using JuegoCriminal.Services;
using Object = UnityEngine.Object;

public static class ATMModelSetup
{
    const string ModelPath = "Assets/Original_assets/furniture/ATM.fbx";
    const string PreviewDirectory = "Documentation/ATMModel";
    const string PrefabPath = "Assets/Prefabs/Interaction/ATM.prefab";
    const string LegacyPath = "Assets/Prefabs/Interaction/ATM_Prototype.prefab";

    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Exit Play mode first");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (!source) throw new Exception("Missing ATM model");
        string current = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ? PrefabPath : LegacyPath;
        string backup = PreviewDirectory + "/Backup_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        Directory.CreateDirectory(backup);
        File.Copy(current, backup + "/" + Path.GetFileName(current));
        File.Copy(current + ".meta", backup + "/" + Path.GetFileName(current) + ".meta");
        string guid = AssetDatabase.AssetPathToGUID(current);
        if (current != PrefabPath)
        {
            string error = AssetDatabase.MoveAsset(current, PrefabPath);
            if (!string.IsNullOrEmpty(error)) throw new Exception(error);
        }
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var atm = root.GetComponent<BankATM>();
            if (!atm || !atm.promptAnchor || !atm.promptPrefab) throw new Exception("Missing existing ATM interaction references");
            foreach (string name in new[] { "Model_ReplaceWithBlender", "Screen", "CashSlot", "ATM_Label", "Model" })
            {
                var obsolete = root.transform.Find(name);
                if (obsolete) Object.DestroyImmediate(obsolete.gameObject);
            }
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            var bounds = BoundsOf(model);
            // Preserve Blender dimensions/front (+Z); root remains on the floor
            // at the old scene position, centered horizontally for interaction.
            model.transform.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.layer;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            bounds = BoundsOf(model);
            var box = root.GetComponent<BoxCollider>() ?? root.AddComponent<BoxCollider>();
            box.center = bounds.center; box.size = bounds.size; box.isTrigger = false; box.enabled = true;
            atm.promptAnchor.localPosition = new Vector3(0, bounds.size.y * .6f, bounds.max.z + .1f);
            root.name = "ATM";
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        if (AssetDatabase.AssetPathToGUID(PrefabPath) != guid) throw new Exception("ATM prefab identity changed");
        Validate();
        Debug.Log("ATM_MODEL_APPLIED backup=" + backup);
    }

    public static void Validate()
    {
        void Check(bool condition, string message)
        { if (!condition) throw new Exception(message); Debug.Log("ATM_PASS " + message); }
        EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var placed = Object.FindObjectsByType<BankATM>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Check(placed.Length > 0, "Existing world ATM found");
        foreach (var atm in placed)
        {
            Check(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(atm.gameObject) == PrefabPath, "Scene still references upgraded prefab");
            Check(atm.transform.Find("Model") && !atm.transform.Find("Model_ReplaceWithBlender"), "Scene uses Blender model, not placeholder");
            Physics.SyncTransforms();
            var box = atm.GetComponent<BoxCollider>();
            Check(box && box.enabled && !box.isTrigger, "Solid collision in world");
            var overlaps = Physics.OverlapBox(box.bounds.center + Vector3.up*.03f, box.size*.5f - Vector3.one*.04f, atm.transform.rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Where(c => !c.transform.IsChildOf(atm.transform)).ToArray();
            Debug.Log("ATM_WORLD position=" + atm.transform.position + " overlaps=" + string.Join(",", overlaps.Select(c=>c.name)));
            Check(overlaps.Length == 0, "New model fits existing scene position without overlap");
        }
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        var bank = instance.GetComponent<BankATM>();
        var collider = instance.GetComponent<BoxCollider>();
        var bounds = BoundsOf(instance);
        Check(Mathf.Abs(bounds.min.y) < .001f && Mathf.Abs(bounds.center.x) < .001f && Mathf.Abs(bounds.center.z) < .001f, "Model centered and grounded");
        Check((bounds.size - collider.size).sqrMagnitude < .00001f, "Box collider fitted to model");
        Check(instance.GetComponentsInChildren<Collider>().Length == 1, "One inexpensive collider, no duplicate mesh collision");
        Check(bank.promptAnchor.localPosition.z > bounds.max.z, "Interaction point is in front of screen");
        var save = new GameObject("ATM validation save (memory only)").AddComponent<SaveService>();
        save.SetCurrent(new SaveData { slotId = 1 });
        var actor = new GameObject("ATM validation actor").AddComponent<PlayerContext>();
        actor.Initialize(save.LocalPlayerId, true, null);
        actor.transform.position = Vector3.forward * (bounds.extents.z + .85f);
        Physics.SyncTransforms();
        Check(bank.CanReach(actor.transform), "Player can reach the front of the new model");
        int cash = actor.Economy.Money, balance = actor.Economy.BankMoney;
        Check(cash > 0 && bank.TryDeposit(actor.transform), "Deposit works with replacement prefab");
        Check(actor.Economy.Money == 0 && actor.Economy.BankMoney == balance + cash, "Cash transfers to correct player bank");
        Check(!bank.TryDeposit(actor.transform), "Cannot duplicate deposit");
        actor.transform.position = Vector3.forward * 10;
        Check(!bank.CanReach(actor.transform), "Cannot interact from afar");
        Render(instance, "Prefab");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Debug.Log("ATM_MODEL_VALIDATION_OK");
    }

    public static void Inspect()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
        if (!model) throw new Exception("ATM model not imported");
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            Debug.Log($"ATM_MODEL part={renderer.name} bounds={renderer.bounds} materials={string.Join(",", renderer.sharedMaterials.Select(m => m ? m.name + ":" + m.shader.name : "NULL"))}");
        foreach (var mesh in model.GetComponentsInChildren<MeshFilter>(true))
            Debug.Log($"ATM_MESH {mesh.name} vertices={mesh.sharedMesh.vertexCount} local={mesh.transform.localPosition} rotation={mesh.transform.localEulerAngles}");
        Render(model, "Imported");
        Debug.Log("ATM_INSPECT_OK");
    }

    static Bounds BoundsOf(GameObject model)
    {
        var renderers = model.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
        if (renderers.Length == 0) throw new Exception("ATM has no visible mesh");
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    static void Render(GameObject model, string prefix)
    {
        var bounds = BoundsOf(model);
        Debug.Log("ATM_BOUNDS " + bounds);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.gray * .35f;
        RenderSettings.skybox = null; RenderSettings.fog = false;
        var light = new GameObject("Preview Light").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(35, 155, 0); RenderSettings.sun = light;
        var camera = new GameObject("Preview Camera").AddComponent<Camera>();
        camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.15f,.17f,.19f); camera.nearClipPlane = .01f;
        camera.orthographic = true; camera.orthographicSize = bounds.size.magnitude * .6f;
        var rt = new RenderTexture(640, 640, 24); camera.targetTexture = rt;
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
        Directory.CreateDirectory(PreviewDirectory);
        try
        {
            foreach (int yaw in new[] { 0, 90, 180, 270 })
            {
                camera.transform.position = bounds.center + Quaternion.Euler(0,yaw,0) * new Vector3(0,bounds.size.y*.2f,bounds.size.magnitude*2);
                camera.transform.LookAt(bounds.center);
                light.transform.rotation = camera.transform.rotation * Quaternion.Euler(25,-25,0);
                camera.Render(); camera.Render();
                var previous = RenderTexture.active; RenderTexture.active = rt;
                var image = new Texture2D(640,640,TextureFormat.RGB24,false);
                try { image.ReadPixels(new Rect(0,0,640,640),0,0); image.Apply(); File.WriteAllBytes($"{PreviewDirectory}/{prefix}_{yaw}.png",image.EncodeToPNG()); }
                finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation;
            camera.targetTexture = null; Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(light.gameObject);
        }
    }
}
#endif
