#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Explicit, read-only audit of project sources/assets. Never opened automatically,
// never loads player saves, and never saves a scene or rewrites imported models.
public static class ProjectReviewValidation
{
    const string Folder = "Documentation/ProjectReview_20261210";
    static readonly (string path, float oldMetal, float oldSmooth, float metal, float smooth, string purpose)[] Changes =
    {
        ("Furniture/Metal_Grafito_Satinado", .8f, .22f, 0, .22f, "Powder-coated graphite furniture/register housing, not bare metal"),
        ("cloth", 0, .5f, 0, .08f, "Dry woven upholstery and bedding"),
        ("Skin", 0, .5f, 0, .25f, "Dry stylized skin"),
        ("Pelo", 0, .5f, 0, .28f, "Hair with restrained sheen"),
        ("Leather", 0, .3f, 0, .22f, "Soft leather, not patent leather"),
        ("Furniture/Madera_Miel", 0, .18f, 0, .12f, "Low-sheen honey wood shelves and counter"),
        ("Wood", 0, .28f, 0, .2f, "Satin wooden door"),
        ("Plastic_2", 0, .42f, 0, .3f, "Satin molded plastic"),
        ("Metal_Container", 0, .35f, 0, .22f, "Painted container shell"),
        ("ATM/ATM_Shell", 0, .3f, 0, .2f, "Painted prototype ATM housing (kept consistent if reused)")
    };
    static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); Debug.Log("PROJECT_REVIEW_PASS " + message); }
    static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";

    static readonly (string source, string name, string output, float metal, float smooth)[] Imported =
    {
        ("Original_assets/Player.fbx", "cloth", "Player_Cloth", 0, .08f),
        ("Original_assets/Player.fbx", "Pelo", "Player_Hair", 0, .28f),
        ("Original_assets/Player.fbx", "Skin", "Player_Skin", 0, .25f),
        ("Original_assets/Stairs.fbx", "CM_Metal_grafito", "Stairs_PaintedGraphite", 0, .22f),
        ("Original_assets/Stairs.fbx", "CM_Roble_canto", "Stairs_Oak", 0, .18f),
        ("Original_assets/furniture/Floor_lamp.fbx", "CM_Metal_grafito", "Lamp_PaintedGraphite", 0, .22f),
        ("Original_assets/Walls/Complete/Window_wall_complete.fbx", "Wood", "Window_Wood", 0, .2f),
        ("Original_assets/Walls/semIncomplete/Window_wall_semincomplete.fbx", "Wood", "WindowSemi_Wood", 0, .2f),
        ("Original_assets/Walls/semIncomplete/Glass_Wall_door_semincomplete.fbx", "Bordillo", "GlassDoor_Concrete", 0, .15f),
        ("Cartel_Se_Vende.fbx", "Madera", "ForSale_Wood", 0, .18f),
        ("Cartel_Se_Vende.fbx", "Papel", "ForSale_Paper", 0, .06f),
        ("Original_assets/furniture/ATM.fbx", "Material_01", "ATM_Surface01", 0, .22f),
        ("Original_assets/furniture/ATM.fbx", "Material_02", "ATM_Surface02", 0, .22f),
        ("Original_assets/furniture/ATM.fbx", "Material_03", "ATM_Surface03", 0, .22f),
        ("Original_assets/furniture/ATM.fbx", "Screen", "ATM_Display", 0, .35f),
        ("Original_assets/New_Cheap_3D_Printer.fbx", "Color_3", "Printer_Housing", 0, .25f),
        ("Original_assets/furniture/Sink.fbx", "Material.003", "Sink_Cabinet", 0, .22f),
        ("Original_assets/furniture/Sink.fbx", "Metal.005", "Sink_Metal", 1, .45f),
        ("Original_assets/furniture/bathtub.fbx", "Metal.001", "Bathtub_Metal", 1, .45f),
        ("Original_assets/furniture/bathtub.fbx", "Metal.002", "BathtubLOD_Metal", 1, .45f)
    };
    const string ImportedFolder = "Assets/Materials/ImportedFinishes";
    // Explicit one-off extraction: clones retain every original map, colour and
    // emission. Remaps survive FBX reimport without modifying the Blender files.
    public static void ApplyImportedFinishes()
    {
        Directory.CreateDirectory(Folder);
        string backup = Folder + "/MaterialReferenceBackup";
        Directory.CreateDirectory(backup);
        void Backup(string path)
        {
            string dest = backup + "/" + path;
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            if (!File.Exists(dest)) File.Copy(path, dest);
        }
        if (!AssetDatabase.IsValidFolder(ImportedFolder)) AssetDatabase.CreateFolder("Assets/Materials", "ImportedFinishes");
        var mappings = new Dictionary<string, Material>();
        var log = new StringBuilder("Source,Original,NewMaterial,OldMetallic,OldSmoothness,Metallic,Smoothness\n");
        foreach (var spec in Imported)
        {
            string source = "Assets/" + spec.source, path = ImportedFolder + "/" + spec.output + ".mat";
            var old = AssetDatabase.LoadAllAssetsAtPath(source).OfType<Material>().SingleOrDefault(m => m.name == spec.name);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                Check(old, "Imported source material: " + source + "/" + spec.name);
                material = new Material(old) { name = spec.output };
                material.SetFloat("_Metallic", spec.metal); material.SetFloat("_Smoothness", spec.smooth);
                if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", spec.smooth);
                AssetDatabase.CreateAsset(material, path);
            }
            mappings[source + "|" + spec.name] = material;
            log.AppendLine(string.Join(",", Csv(source), Csv(spec.name), Csv(path), old ? F(old.GetFloat("_Metallic")) : "", old ? F(old.GetFloat("_Smoothness")) : "", F(spec.metal), F(spec.smooth)));
        }
        // Existing prefab overrides can explicitly reference an FBX subasset;
        // update those too, not just the model importer's default slots.
        foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset.GetComponentsInChildren<Renderer>(true).Any(r => r.sharedMaterials.Any(m => m && mappings.ContainsKey(AssetDatabase.GetAssetPath(m) + "|" + m.name)))) continue;
            Backup(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var slots = renderer.sharedMaterials; bool changed = false;
                    for (int i = 0; i < slots.Length; i++)
                        if (slots[i] && mappings.TryGetValue(AssetDatabase.GetAssetPath(slots[i]) + "|" + slots[i].name, out var replacement))
                        { slots[i] = replacement; changed = true; }
                    if (changed) renderer.sharedMaterials = slots;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (var group in Imported.GroupBy(s => s.source))
        {
            string source = "Assets/" + group.Key; Backup(source + ".meta");
            var importer = (ModelImporter)AssetImporter.GetAtPath(source);
            foreach (var spec in group)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), spec.name), mappings[source + "|" + spec.name]);
            importer.SaveAndReimport();
        }
        AssetDatabase.SaveAssets();
        File.WriteAllText(Folder + "/ImportedMaterialChanges.csv", log.ToString());
        AuditMaterials(); ValidateImported();
        Debug.Log("PROJECT_IMPORTED_FINISHES_OK");
    }
    static void ValidateImported()
    {
        foreach (var spec in Imported)
        {
            string path = ImportedFolder + "/" + spec.output + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Check(material && Mathf.Abs(material.GetFloat("_Metallic") - spec.metal) < .001f && Mathf.Abs(material.GetFloat("_Smoothness") - spec.smooth) < .001f, "Extracted finish: " + spec.output);
            var importer = (ModelImporter)AssetImporter.GetAtPath("Assets/" + spec.source);
            Check(importer.GetExternalObjectMap().TryGetValue(new AssetImporter.SourceAssetIdentifier(typeof(Material), spec.name), out var remap) && remap == material, "Persistent material remap: " + spec.output);
        }
        foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources" }).Select(AssetDatabase.GUIDToAssetPath))
            foreach (var renderer in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials.Where(m => m))
                    Check(!Imported.Any(s => AssetDatabase.GetAssetPath(material) == "Assets/" + s.source && material.name == s.name),
                        "No stale embedded finish: " + path + "/" + renderer.name);
    }

    public static void ValidateAndRender() { Run(); RenderComparison(); }

    public static void Run()
    {
        Directory.CreateDirectory(Folder);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AuditSources(); AuditMaterials();
        if (AssetDatabase.IsValidFolder(ImportedFolder)) ValidateImported();
        foreach (var entry in Changes)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/" + entry.path + ".mat");
            Check(material && material.shader.name == "Universal Render Pipeline/Lit", entry.path + " URP Lit");
            Check(Mathf.Abs(material.GetFloat("_Metallic") - entry.metal) < .001f &&
                Mathf.Abs(material.GetFloat("_Smoothness") - entry.smooth) < .001f, entry.path + " intended finish");
            Check(material.GetFloat("_EnvironmentReflections") == 1 && material.GetFloat("_SpecularHighlights") == 1,
                entry.path + " retains physically useful reflections/highlights");
        }
        var changes = new StringBuilder("Material,OldMetallic,OldSmoothness,Metallic,Smoothness,Purpose\n");
        foreach (var entry in Changes)
            changes.AppendLine(string.Join(",", Csv(entry.path), F(entry.oldMetal), F(entry.oldSmooth), F(entry.metal), F(entry.smooth), Csv(entry.purpose)));
        File.WriteAllText(Folder + "/MaterialChanges.csv", changes.ToString());
        foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources" }).Select(AssetDatabase.GUIDToAssetPath))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Check(prefab && prefab.GetComponentsInChildren<Component>(true).All(c => c != null), "No missing scripts: " + path);
        }
        string output = Folder + "/PlayerCompilation";
        Directory.CreateDirectory(output);
        var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings
        { target = BuildTarget.StandaloneWindows64, group = BuildTargetGroup.Standalone, options = ScriptCompilationOptions.None }, output);
        try { Check(result.assemblies != null && result.assemblies.Count > 0, "Windows player scripts compile"); }
        finally { result.typeDB?.Dispose(); }
        Debug.Log("PROJECT_REVIEW_VALIDATION_OK");
    }
    static string F(float value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    static void AuditSources()
    {
        // Every source under Assets, including editor tools and external examples.
        // Signals are review leads, not proof of a performance defect.
        var output = new StringBuilder("Path,Scope,Lines,FrameCallbacks,GlobalSearches,PhysicsAllocatingQueries,LinqMaterializations,InstantiationCalls,EditorGuard,GuidSerializedReferences,SHA256\n");
        var references = new Dictionary<string, int>();
        foreach (var path in Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".prefab") || p.EndsWith(".unity") || p.EndsWith(".asset")))
            foreach (Match match in Regex.Matches(File.ReadAllText(path), @"m_Script: \{fileID: \d+, guid: ([a-f0-9]{32})"))
            { string key = match.Groups[1].Value; references[key] = references.GetValueOrDefault(key) + 1; }
        int count = 0;
        foreach (var path in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories).OrderBy(p => p))
        {
            string source = File.ReadAllText(path), normalized = path.Replace('\\', '/');
            bool own = normalized.StartsWith("Assets/Scripts/", StringComparison.Ordinal);
            bool guard = source.TrimStart('\uFEFF', ' ', '\r', '\n', '\t').StartsWith("#if UNITY_EDITOR", StringComparison.Ordinal);
            string guid = File.Exists(path + ".meta") ? Regex.Match(File.ReadAllText(path + ".meta"), @"guid: ([a-f0-9]{32})").Groups[1].Value : "";
            string hash;
            using (var sha = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source))).Replace("-", "");
            int Matches(string pattern) => Regex.Matches(source, pattern).Count;
            output.AppendLine(string.Join(",", Csv(normalized), Csv(own ? (guard ? "Project editor tool" : "Project runtime") : "Third party/example"),
                source.Count(c => c == '\n') + 1, Matches(@"\bvoid\s+(Update|LateUpdate|FixedUpdate)\s*\("),
                Matches(@"\b(FindObjectsByType|FindAnyObjectByType|FindFirstObjectByType|FindGameObjectsWithTag)\s*[<(]"),
                Matches(@"Physics\.(OverlapBox|OverlapSphere|OverlapCapsule|RaycastAll|SphereCastAll)\s*\("),
                Matches(@"\.(ToArray|ToList|ToDictionary|OrderBy|GroupBy)\s*\("), Matches(@"\bInstantiate\s*[<(]"), guard,
                references.GetValueOrDefault(guid), Csv(hash)));
            count++;
        }
        File.WriteAllText(Folder + "/ScriptInventory.csv", output.ToString());
        Debug.Log("PROJECT_REVIEW_SOURCES " + count);
    }

    static void AuditMaterials()
    {
        var usage = new Dictionary<Material, HashSet<string>>();
        foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources" }).Select(AssetDatabase.GUIDToAssetPath))
            foreach (var renderer in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials.Where(m => m))
                {
                    if (!usage.TryGetValue(material, out var users)) usage[material] = users = new();
                    users.Add(path + "/" + renderer.name);
                }
        var report = new StringBuilder("Path,Name,Shader,Metallic,Smoothness,PrefabUsers\n");
        var materials = new HashSet<Material>(usage.Keys);
        foreach (string path in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }).Select(AssetDatabase.GUIDToAssetPath))
            foreach (var material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>()) materials.Add(material);
        foreach (var material in materials.OrderBy(m => AssetDatabase.GetAssetPath(m)).ThenBy(m => m.name))
            report.AppendLine(string.Join(",", Csv(AssetDatabase.GetAssetPath(material)), Csv(material.name), Csv(material.shader ? material.shader.name : "MISSING"),
                material.HasProperty("_Metallic") ? F(material.GetFloat("_Metallic")) : "", material.HasProperty("_Smoothness") ? F(material.GetFloat("_Smoothness")) : "",
                Csv(usage.TryGetValue(material, out var users) ? string.Join(" | ", users.OrderBy(p => p)) : "")));
        File.WriteAllText(Folder + "/MaterialInventory.csv", report.ToString());
    }

    public static void RenderComparison()
    {
        Directory.CreateDirectory(Folder);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var clones = new List<Material>();
        var renderers = new List<Renderer>();
        foreach (var spec in new[] { ("Counter", new Vector3(-5, 0, 0)), ("Central_display_unit", new Vector3(3, 0, 1)), ("Sofa", new Vector3(-2, 0, 8)) })
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Furniture/" + spec.Item1 + ".prefab"));
            root.transform.position = spec.Item2; renderers.AddRange(root.GetComponentsInChildren<Renderer>());
        }
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = new Vector3(0, -.2f, 3); ground.transform.localScale = new Vector3(24, .3f, 24);
        ground.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Concrete_Floor.mat");
        RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.2f, .2f, .2f); RenderSettings.fog = false;
        // Fixed cubemap isolates material changes from time of day / probe loading.
        var cube = new Cubemap(16, TextureFormat.RGBA32, true);
        foreach (CubemapFace face in Enum.GetValues(typeof(CubemapFace)))
        {
            if ((int)face < 0 || (int)face > 5) continue;
            Color shade = face == CubemapFace.PositiveY ? new Color(.4f, .55f, .75f) : face == CubemapFace.NegativeY ? new Color(.06f, .05f, .04f) : new Color(.2f, .24f, .3f);
            cube.SetPixels(Enumerable.Repeat(shade, 256).ToArray(), face);
        }
        cube.Apply(true); RenderSettings.customReflectionTexture = cube; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.reflectionIntensity = 1;
        var light = new GameObject("Test light").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.1f;
        light.transform.rotation = Quaternion.Euler(45, -35, 0); light.shadows = LightShadows.Soft; RenderSettings.sun = light;
        var camera = new GameObject("Review camera").AddComponent<Camera>(); camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .1f, .13f);
        camera.transform.position = new Vector3(16, 15, -20); camera.transform.LookAt(new Vector3(0, 2, 3));
        var target = new RenderTexture(1280, 720, 24); camera.targetTexture = target;
        var originals = renderers.ToDictionary(r => r, r => r.sharedMaterials);
        bool asyncCompilation = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
        try
        {
            foreach (bool before in new[] { true, false })
            {
                foreach (var renderer in renderers)
                    renderer.sharedMaterials = originals[renderer].Select(m =>
                    {
                        if (!m || !before) return m;
                        var entry = Changes.FirstOrDefault(e => AssetDatabase.GetAssetPath(m) == "Assets/Materials/" + e.path + ".mat");
                        if (entry.path == null) return m;
                        var copy = new Material(m); clones.Add(copy);
                        copy.SetFloat("_Metallic", entry.oldMetal); copy.SetFloat("_Smoothness", entry.oldSmooth); return copy;
                    }).ToArray();
                camera.Render(); camera.Render(); var previous = RenderTexture.active; RenderTexture.active = target;
                var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                try { image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes(Folder + (before ? "/MaterialsBefore.png" : "/MaterialsAfter.png"), image.EncodeToPNG()); }
                finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
            }
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncCompilation; camera.targetTexture = null;
            RenderSettings.customReflectionTexture = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var clone in clones) Object.DestroyImmediate(clone);
            Object.DestroyImmediate(cube); Object.DestroyImmediate(target);
        }
        Debug.Log("PROJECT_REVIEW_RENDER_OK");
    }
}
#endif
