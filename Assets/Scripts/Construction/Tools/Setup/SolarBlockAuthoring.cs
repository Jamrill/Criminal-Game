#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JuegoCriminal.Construction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SolarBlockAuthoring
{
    private const string ScenePath = "Assets/Scenes/10_World_City.unity";
    private const string GroupName = "Bloque_Mixto_Demo";
    private static BuildPlot plot;
    private static BuildCatalog catalog;
    private static Transform group;
    private static readonly List<BuildRecord> solid = new();
    private static readonly List<BuildRecord> special = new();
    private static readonly List<BuildRecord> doors = new();
    private static int count;

    [MenuItem("Tools/Criminal Game/Construccion/Construir bloque mixto del solar")]
    public static void Apply()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play mode first.");
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        plot = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BuildPlot>(true)).Single(p => p.propertyId == 1);
        catalog = plot.catalog;
        if (plot.transform.Find(GroupName)) throw new InvalidOperationException("The authored block already exists; refusing to overwrite it.");
        if (!catalog || plot.GetComponentsInChildren<PlacedBuildObject>(true).Count(i => !i.deleted && i.GetComponent<BuildFloorCoverage>()) != 121)
            throw new InvalidOperationException("Foundation or catalogue differs from the inspected 11 by 11 parcel.");
        string backup = "Documentation/SolarBlockBackup/10_World_City.before-block.unity";
        Directory.CreateDirectory(Path.GetDirectoryName(backup));
        if (!File.Exists(backup)) File.Copy(ScenePath, backup, false);
        var volume = plot.Volume;
        // Four seven-metre storeys plus the 2 cm roof slab, preserving the base.
        volume.center = new Vector3(volume.center.x, 6.06f, volume.center.z);
        volume.size = new Vector3(volume.size.x, 28.12f, volume.size.z);
        EditorUtility.SetDirty(volume);
        if (!plot.GetComponent<RoomConstruction>()) plot.gameObject.AddComponent<RoomConstruction>();
        group = new GameObject(GroupName).transform;
        group.SetParent(plot.transform, false);
        count = 0;
        BuildGround();
        BuildStair(0, -10, 0, 0);
        for (int floor = 1; floor <= 3; floor++)
        {
            AddStoreyFloor(floor);
            BuildResidence(floor);
            if (floor < 3) BuildStair(floor, floor == 1 ? 10 : -10, floor == 1 ? -14 : 0, 0);
        }
        AddRoof();
        CompletePartialFloors();
        FurnishGround();
        for (int floor = 1; floor <= 3; floor++) FurnishResidence(floor);
        WallTopology.RefreshScene(scene);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"SOLAR_BLOCK_OK objects={count} backup={backup}");
    }

    private static BuildEntry Entry(string title) => catalog.entries.First(e => e.title == title);
    private static Vector3 World(float x, float y, float z) => plot.Grid.TransformPoint(new Vector3(x, y, z));
    private static BuildRecord Record(BuildEntry entry, Vector3 position, Quaternion rotation, string label)
        => new() { id = "solar-block:" + label, definitionId = entry.id, propertyId = plot.propertyId,
            sceneName = plot.gameObject.scene.name, position = position, rotation = rotation,
            scale = entry.prefab.transform.localScale, cellCenter = position, finish = -1 };
    private static PlacedBuildObject Place(BuildRecord record, string label)
    {
        var entry = catalog.Find(record.definitionId);
        if (entry == null || !entry.prefab) throw new InvalidOperationException("Missing prefab " + record.definitionId);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, plot.gameObject.scene);
        var marker = instance.GetComponent<PlacedBuildObject>() ?? instance.AddComponent<PlacedBuildObject>();
        marker.Restore(record, catalog);
        marker.runtimePlaced = false;
        instance.name = label;
        instance.transform.SetParent(group, true);
        Physics.SyncTransforms();
        count++;
        return marker;
    }
    private static void AddWall(string title, float x, float z, float y, int yaw, string label)
    {
        var entry = Entry(title);
        var r = Record(entry, World(x, y, z), plot.Grid.rotation * Quaternion.Euler(0, yaw, 0), y + ":" + label);
        if (title == "Wall_complete") solid.Add(r);
        else special.Add(r);
        if (title == "Wall_door_hole") doors.Add(Record(Entry("Door"), r.position, r.rotation, y + ":" + label + ":door"));
    }
    private static void H(float from, float to, float z, float y, string prefix, Func<float, string> type = null)
    {
        for (float x = from; x < to - .01f; x += 4)
        {
            var title = type?.Invoke(x) ?? "Wall_complete";
            if (!string.IsNullOrEmpty(title)) AddWall(title, x, z, y, 0, prefix + ":" + x + ":" + z);
        }
    }
    private static void V(float x, float from, float to, float y, string prefix, Func<float, string> type = null)
    {
        for (float z = from; z < to - .01f; z += 4)
        {
            var title = type?.Invoke(z) ?? "Wall_complete";
            if (!string.IsNullOrEmpty(title)) AddWall(title, x, z, y, 270, prefix + ":" + x + ":" + z);
        }
    }
    private static void BuildWalls(float y, string label)
    {
        var plan = WallReconfiguration.Enclosure(catalog, plot, solid, plot.Grid.rotation);
        if (!string.IsNullOrEmpty(plan.error)) throw new InvalidOperationException(label + " junctions: " + plan.error);
        // Every solid arm is packed into the same corner/T/+ templates as manual building.
        foreach (var removed in plan.removed) if (removed) UnityEngine.Object.DestroyImmediate(removed.gameObject);
        int i = 0;
        foreach (var wall in plan.added)
        {
            wall.id = "solar-block:" + label + ":joined:" + i++;
            if (!BuildPlacement.FitsPlot(catalog.Find(wall.definitionId), plot, wall.position, wall.rotation))
                throw new InvalidOperationException(label + " wall outside plot: " + wall.position);
            Place(wall, label + " pared " + i);
        }
        foreach (var wall in special)
        {
            if (!BuildPlacement.FitsPlot(catalog.Find(wall.definitionId), plot, wall.position, wall.rotation))
                throw new InvalidOperationException(label + " opening outside plot: " + wall.position);
            Place(wall, label + " hueco/ventana");
        }
        foreach (var door in doors) Place(door, label + " puerta");
        solid.Clear(); special.Clear(); doors.Clear();
    }
    private static void Exterior(float y, bool ground)
    {
        H(-22, 22, -22, y, "south", x => !ground && (x == -14 || x == 2 || x == 14) ? "Window_Wall" : "Wall_complete");
        H(-22, 22, 22, y, "north", x => !ground && (x == -14 || x == 2 || x == 14) ? "Window_Wall" : "Wall_complete");
        V(-22, -22, 22, y, "west", z => !ground && (z == -18 || z == 14) ? "Window_Wall" : "Wall_complete");
        V(22, -22, 22, y, "east", z => ground && (z == -14 || z == -10 || z == -6) ? "" :
            !ground && (z == -18 || z == 14) ? "Window_Wall" : "Wall_complete");
        if (ground) AddWall("Glass_Wall_door_complete", 22, -2, y, 90, "storefront-door");
    }
    private static void BuildGround()
    {
        Exterior(0, true);
        V(-6, -22, -10, 0, "bath-east", z => z == -18 ? "Wall_door_hole" : "Wall_complete");
        H(-22, -6, -10, 0, "bath-north");
        V(-18, -22, -14, 0, "stall-a"); V(-14, -22, -14, 0, "stall-b"); V(-10, -22, -14, 0, "stall-c");
        H(-22, -6, -14, 0, "stall-doors", x => "Wall_door_hole");
        H(-22, 2, 14, 0, "storage-south", x => x == -2 ? "Wall_door_hole" : "Wall_complete");
        V(2, 14, 22, 0, "storage-east", z => z == 14 ? "Wall_door_hole" : "Wall_complete");
        V(-2, -10, 14, 0, "stair-east", z => z == -6 ? "Wall_door_hole" : "Wall_complete");
        BuildWalls(0, "local");
    }
    private static void BuildResidence(int floor)
    {
        float y = floor * 7;
        Exterior(y, false);
        // Two bathrooms to the south-west; the central west bay is the stair hall.
        H(-22, -2, -10, y, "bath-access", x => x == -18 || x == -10 ? "Wall_door_hole" : "Wall_complete");
        V(-10, -22, -10, y, "bath-separator");
        // Two west bedrooms and four east bedrooms, all with external windows.
        H(-22, -2, 14, y, "west-bed-access", x => x == -18 || x == -10 ? "Wall_door_hole" : "Wall_complete");
        V(-10, 14, 22, y, "west-bed-separator");
        V(-2, -22, 22, y, "west-east-divider", z => z == -2 ? "Wall_door_hole" : "Wall_complete");
        if (floor == 3)
        {
            H(-2, 22, -10, y, "south-bed-access", x => x == 2 || x == 14 ? "Wall_door_hole" : "Wall_complete");
            V(10, -22, -10, y, "south-bed-separator");
        }
        else
        {
            H(14, 22, -10, y, "south-bed-access", x => x == 14 ? "Wall_door_hole" : "Wall_complete");
            V(14, -22, -10, y, "south-bed-stair-separator");
        }
        H(-2, 22, 10, y, "north-bed-access", x => x == 2 || x == 14 ? "Wall_door_hole" : "Wall_complete");
        V(10, 10, 22, y, "north-bed-separator");
        BuildWalls(y, "viviendas-" + floor);
    }
    private static void AddStoreyFloor(int floor)
    {
        var entry = Entry("Floor");
        int excluded = 0, placed = 0;
        float holeX = floor == 2 ? 2 : -18, holeZ = floor == 2 ? -18 : -4;
        for (int ix = 0; ix < 11; ix++) for (int iz = 0; iz < 11; iz++)
        {
            float x = -22 + ix * 4, z = -22 + iz * 4, y = floor * 7;
            if (x >= holeX && x < holeX + 12 && z >= holeZ && z < holeZ + 12) { excluded++; continue; }
            bool exists = plot.GetComponentsInChildren<PlacedBuildObject>().Any(p => !p.deleted && p.GetComponent<BuildFloorCoverage>() &&
                (plot.Grid.InverseTransformPoint(p.transform.position) - new Vector3(x, y, z)).sqrMagnitude < .01f);
            if (exists) continue;
            var record = Record(entry, World(x, y, z), plot.Grid.rotation, "floor:" + floor + ":" + ix + ":" + iz);
            if (!BuildPlacement.FitsPlot(entry, plot, record.position, record.rotation)) throw new InvalidOperationException("Floor outside plot " + ix + "/" + iz);
            Place(record, "Planta " + floor + " suelo"); placed++;
        }
        if (excluded != 9) throw new InvalidOperationException("Stair opening is not exactly 3 by 3 cells.");
        Debug.Log($"SOLAR_BLOCK_FLOOR floor={floor} added={placed} opening={excluded}");
    }
    private static void AddRoof()
    {
        var entry = Entry("Floor");
        for (int ix = 0; ix < 11; ix++) for (int iz = 0; iz < 11; iz++)
        {
            float x = -22 + ix * 4, z = -22 + iz * 4;
            var record = Record(entry, World(x, 28, z), plot.Grid.rotation, "roof:" + ix + ":" + iz);
            if (!BuildPlacement.FitsPlot(entry, plot, record.position, record.rotation)) throw new InvalidOperationException("Roof outside plot " + ix + "/" + iz);
            Place(record, "Cubierta");
        }
    }
    private static void CompletePartialFloors()
    {
        var manager = plot.GetComponent<RoomConstruction>();
        manager.RefreshForEditing();
        var entry = Entry("Floor");
        int added = 0;
        foreach (var room in manager.rooms.Where(r => r.missingFloorArea > .01f || r.missingCeilingArea > .01f).ToArray())
        {
            foreach (var level in new[] { room.floor, room.ceiling })
            {
                var pieces = RoomGeometry.Missing(StairConstruction.WithPassages(room.shape, plot, level), manager.SurfacesAt(level, level == room.ceiling));
                if (pieces.Sum(p => Mathf.Abs(RoomGeometry.SignedArea(p))) < .01f) continue;
                foreach (var record in manager.PlanTiles(pieces, level, entry))
                {
                    record.id = "solar-block:floor-patch:" + added++;
                    Place(record, "Cierre parcial de losa " + level);
                }
            }
        }
        Debug.Log("SOLAR_BLOCK_PATCHES added=" + added);
    }
    private static void BuildStair(int floor, float x, float z, int yaw)
    {
        var entry = Entry("Stairs");
        var record = Record(entry, World(x, floor * 7, z), plot.Grid.rotation * Quaternion.Euler(0, yaw, 0), "stair:" + floor);
        var plan = StairConstruction.Plan(catalog, plot, record);
        if (!StairConstruction.Validate(plan, catalog)) throw new InvalidOperationException($"Stair {floor}: {plan.error ?? string.Join(",", plan.blockers.Select(c => c.name))}");
        foreach (var edit in plan.edits)
        {
            if (edit.after.deleted) UnityEngine.Object.DestroyImmediate(edit.item.gameObject);
            else edit.item.Restore(edit.after, catalog);
        }
        Place(record, "Escalera " + (floor + 1));
        int i = 0;
        foreach (var addition in plan.additions)
        {
            addition.id = "solar-block:stair:" + floor + ":extra:" + i++;
            Place(addition, "Escalera " + (floor + 1) + " apoyo/desembarco");
        }
        Debug.Log($"SOLAR_BLOCK_STAIR floor={floor} edits={plan.edits.Count} additions={i}");
    }
    private static void Furniture(string title, int level, float minX, float minZ, int yaw, string label)
    {
        var entry = Entry(title);
        var rotation = plot.Grid.rotation * Quaternion.Euler(0, yaw, 0);
        var size = BuildFootprint.SizeOnGrid(entry, plot, rotation);
        var center = new Vector3(minX + size.x * .5f, level * 7, minZ + size.y * .5f);
        var pivot = World(center.x, center.y, center.z) - rotation * new Vector3(entry.bounds.center.x, entry.bounds.min.y, entry.bounds.center.z);
        if (!BuildPlacement.IsValid(entry, plot, pivot, rotation, World(center.x, center.y, center.z)))
            throw new InvalidOperationException("Furniture blocked/outside: " + label + " at " + center);
        Place(Record(entry, pivot, rotation, "furniture:" + level + ":" + label), label);
    }
    private static void FurnishGround()
    {
        Furniture("Counter", 0, 14, -14, 90, "Mostrador, atención hacia entrada");
        Furniture("Central_display_unit", 0, 2, 2, 0, "Expositor central 1");
        Furniture("Central_display_unit", 0, 2, 10, 0, "Expositor central 2");
        Furniture("Central_display_unit", 0, 14, 10, 0, "Expositor central 3");
        Furniture("Display_shelving_unit", 0, 2, 18, 0, "Expositor pared norte 1");
        Furniture("Display_shelving_unit", 0, 14, 18, 0, "Expositor pared norte 2");
        Furniture("Display_shelving_unit", 0, 2, -22, 0, "Expositor pared sur 1");
        Furniture("Display_shelving_unit", 0, 14, -22, 0, "Expositor pared sur 2");
        Furniture("Display_shelving_unit", 0, -22, 18, 0, "Estante de almacén 1");
        Furniture("Display_shelving_unit", 0, -10, 18, 0, "Estante de almacén 2");
        for (int i = 0; i < 4; i++) Furniture("Toilet", 0, -22 + i * 4, -22, 0, "Aseo comercial váter " + (i + 1));
    }
    private static void FurnishResidence(int level)
    {
        foreach (float x in new[] { -22f, -10f })
            Furniture("Bed", level, x, 18, 0, "Dormitorio oeste " + x);
        foreach (float x in new[] { -2f, 10f })
            Furniture("Bed", level, x, 14, 0, "Dormitorio norte " + x);
        foreach (float x in level == 3 ? new[] { -2f, 10f } : new[] { 14f })
            Furniture("Bed", level, x, -22, 0, "Dormitorio sur " + x);
        Furniture("Toilet", level, -22, -22, 0, "Baño oeste váter");
        Furniture("Toilet", level, -10, -22, 0, "Baño este váter");
        for (int i = 0; i < 4; i++) Furniture("Kitchen cabinet", level, -2 + i * 4, 6, 0, "Cocina mueble " + i);
        Furniture("Table", level, 2, -2, 0, "Comedor mesa");
        Furniture("Chair", level, 2, 2, 0, "Comedor silla 1");
        Furniture("Chair", level, 6, 2, 0, "Comedor silla 2");
        Furniture("Chair", level, 10, -2, 90, "Comedor silla 3");
        Furniture("Sofa", level, 10, 2, 0, "Sala sofá hacia pared norte");
        Furniture("Floor_lamp", level, 18, -2, 0, "Sala lámpara");
    }

    [MenuItem("Tools/Criminal Game/Construccion/Revisar bloque mixto")]
    public static void Review()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var parcel = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BuildPlot>(true)).Single(p => p.propertyId == 1);
        var authored = parcel.transform.Find(GroupName);
        if (!authored) throw new InvalidOperationException("The mixed block is missing.");
        var items = authored.GetComponentsInChildren<PlacedBuildObject>(true).Where(p => !p.deleted).ToArray();
        if (items.Select(i => i.persistentId).Distinct().Count() != items.Length) throw new InvalidOperationException("Duplicate build identities.");
        var invalid = items.Where(i => !BuildPlacement.FitsPlot(parcel.catalog.Find(i.definitionId), parcel, i.transform.position, i.transform.rotation)).Take(8).ToArray();
        if (invalid.Length > 0) throw new InvalidOperationException("Outside plot: " + string.Join(", ", invalid.Select(i => i.name)));
        var manager = parcel.GetComponent<RoomConstruction>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        manager.RefreshForEditing();
        watch.Stop();
        foreach (var floor in new[] { 0f, 7f, 14f, 21f })
        {
            var rooms = manager.rooms.Where(r => Mathf.Abs(r.floor - floor) < .05f).ToArray();
            Debug.Log($"SOLAR_BLOCK_REVIEW level={floor} rooms={rooms.Length} complete={rooms.Count(r => r.floorComplete && r.ceilingComplete)} missingFloor={rooms.Sum(r => r.missingFloorArea):F2} missingRoof={rooms.Sum(r => r.missingCeilingArea):F2}");
        }
        foreach (var room in manager.rooms.Where(r => !r.floorComplete || !r.ceilingComplete))
        {
            Debug.Log($"SOLAR_BLOCK_INCOMPLETE level={room.floor} bounds={room.shape.min}->{room.shape.max} floor={room.missingFloorArea:F2} roof={room.missingCeilingArea:F2}");
            var missing = RoomGeometry.Missing(StairConstruction.WithPassages(room.shape, parcel, room.floor), manager.SurfacesAt(room.floor, false));
            foreach (var piece in missing) Debug.Log("SOLAR_BLOCK_MISSING_FLOOR " + string.Join(" ", piece));
        }
        Debug.Log($"SOLAR_BLOCK_REVIEW objects={items.Length} rooms={manager.rooms.Count} roomRebuildMs={watch.ElapsedMilliseconds} warnings={manager.Warning ?? "none"}");
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            RenderView(parcel, items, 4, "Documentation/SolarBlockOverview.png");
            RenderView(parcel, items, 0, "Documentation/SolarBlockShop.png");
            RenderView(parcel, items, 1, "Documentation/SolarBlockResidence.png");
        }
        else Debug.Log("SOLAR_BLOCK_PREVIEW skipped: graphics device unavailable in batch mode.");
    }
    private static void RenderView(BuildPlot parcel, PlacedBuildObject[] items, int visibleLevel, string path)
    {
        var hidden = new List<GameObject>();
        foreach (var item in items)
            if (parcel.Grid.InverseTransformPoint(item.transform.position).y > visibleLevel * 7 + .1f)
            { item.gameObject.SetActive(false); hidden.Add(item.gameObject); }
        var cameraGo = new GameObject("SolarBlockReviewCamera");
        var camera = cameraGo.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 38;
        camera.aspect = 16f / 9f;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.transform.position = parcel.Grid.TransformPoint(new Vector3(53, 63, -48));
        camera.transform.LookAt(parcel.Grid.TransformPoint(new Vector3(0, 13, 0)));
        var target = new RenderTexture(1600, 900, 24);
        camera.targetTexture = target;
        var old = RenderTexture.active;
        try
        {
            camera.Render(); RenderTexture.active = target;
            var png = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            png.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); png.Apply();
            File.WriteAllBytes(path, png.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(png);
            Debug.Log("SOLAR_BLOCK_PREVIEW " + path);
        }
        finally
        {
            RenderTexture.active = old;
            camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(cameraGo);
            foreach (var item in hidden) if (item) item.SetActive(true);
        }
    }
    [MenuItem("Tools/Criminal Game/Construccion/Inspeccionar bloque del solar")]
    public static void Inspect()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var plot = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BuildPlot>(true)).Single(p => p.propertyId == 1);
        var items = plot.GetComponentsInChildren<PlacedBuildObject>(true).Where(i => !i.deleted).ToArray();
        Debug.Log($"SOLAR_INSPECT plot={plot.transform.position} grid={plot.Grid.position} volume={plot.Volume.center}/{plot.Volume.size} objects={items.Length}");
        foreach (var group in items.GroupBy(i => i.definitionId))
            Debug.Log($"SOLAR_INSPECT_ITEM {plot.catalog.Find(group.Key)?.title ?? group.Key} count={group.Count()} y={string.Join(",", group.Select(i => Mathf.Round(plot.Grid.InverseTransformPoint(i.transform.position).y * 100f) / 100f).Distinct().OrderBy(y => y))}");
        foreach (var item in items.Where(i => !i.GetComponent<BuildFloorCoverage>()))
            Debug.Log($"SOLAR_INSPECT_NONFLOOR {item.definitionId} local={plot.Grid.InverseTransformPoint(item.transform.position)}");
        foreach (var group in items.Where(i => i.GetComponent<BuildFloorCoverage>()).GroupBy(i => Mathf.RoundToInt(plot.Grid.InverseTransformPoint(i.transform.position).y * 100)))
            Debug.Log($"SOLAR_INSPECT_FLOOR y={group.Key / 100f} count={group.Count()} localMin={new Vector2(group.Min(i => plot.Grid.InverseTransformPoint(i.transform.position).x), group.Min(i => plot.Grid.InverseTransformPoint(i.transform.position).z))} localMax={new Vector2(group.Max(i => plot.Grid.InverseTransformPoint(i.transform.position).x), group.Max(i => plot.Grid.InverseTransformPoint(i.transform.position).z))}");
        foreach (var title in new[] { "Wall_complete", "Corner_Wall", "Wall_door_hole", "Window_Wall", "Stairs" })
        {
            var entry = plot.catalog.entries.First(e => e.title == title);
            var wall = entry.prefab.GetComponent<WallTopology>();
            if (wall) Debug.Log($"SOLAR_INSPECT_TOPOLOGY {title} " + string.Join(";", WallGeometry.Local(wall).Select(s => $"{s.a}->{s.b}")));
            else Debug.Log($"SOLAR_INSPECT_PREFAB {title} pos={entry.prefab.transform.position} scale={entry.prefab.transform.localScale} bounds={entry.bounds}");
        }
        var stair = plot.catalog.entries.First(e => e.title == "Stairs");
        foreach (var angle in new[] { 0f, 90f, 180f, 270f })
        {
            var record = new BuildRecord { definitionId = stair.id, propertyId = 1, position = plot.Grid.TransformPoint(new Vector3(-10, 0, 0)), rotation = plot.Grid.rotation * Quaternion.Euler(0, angle, 0), scale = stair.prefab.transform.localScale };
            bool passage = StairConstruction.Passage(plot.catalog, plot, record, out var opening, out var upper);
            bool landing = StairConstruction.Landing(plot.catalog, plot, record, out var exit, out _);
            Debug.Log($"SOLAR_INSPECT_STAIR yaw={angle} passage={passage} opening={opening} upper={upper} landing={landing} exit={exit}");
        }
    }
}
#endif
