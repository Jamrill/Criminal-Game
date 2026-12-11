#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;
using JuegoCriminal.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class BuildingStartupValidation
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Key = "BuildingStartupValidation.Running";
    static int phase, startFrame, stableRevision;
    static double deadline;
    static readonly System.Collections.Generic.List<float> frameTimes=new();
    static int sampledFrame=-1;
    static int maxLiveZones,maxSelectedZones;
    public static void Performance()
    {
        ShopEmployeeSetup.Apply();
        SessionState.SetBool(Key+".performance",true);Play();
    }
    static BuildingStartupValidation() { if (SessionState.GetBool(Key, false)) Hook(); }
    static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("BUILD_STARTUP FAIL: " + description);
        Debug.Log("BUILD_STARTUP PASS: " + description);
    }
    public static void Measure()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var walls = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<WallTopology>()).ToArray();
        var floors = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BuildFloorCoverage>()).ToArray();
        Debug.Log($"BUILD_STARTUP walls={walls.Length} floors={floors.Length} changedFloors={floors.Count(f => f.transform.hasChanged)}");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        WallTopology.RefreshScene(scene);
        Debug.Log($"BUILD_STARTUP refreshMs={watch.ElapsedMilliseconds}");
        // A few alternating callbacks reproduce the first-frame ordering without
        // running hundreds of full-building refreshes in the baseline version.
        var floorCallback = typeof(BuildFloorCoverage).GetMethod("LateUpdate", Private);
        var wallCallback = typeof(WallTopology).GetMethod("LateUpdate", Private);
        if (floorCallback != null)
        {
            watch.Restart();
            foreach (var floor in floors.Take(3))
            {
                floor.transform.hasChanged = true;
                floorCallback.Invoke(floor, null);
                wallCallback.Invoke(walls[0], null);
            }
            Debug.Log($"BUILD_STARTUP threeInterleavedRefreshMs={watch.ElapsedMilliseconds}");
        }
        else
        {
            var floorUpdate = typeof(BuildFloorCoverage).GetMethod("Update", Private);
            var wallUpdate = typeof(WallTopology).GetMethod("Update", Private);
            var dirty = typeof(WallTopology).GetField("dirty", BindingFlags.Static | BindingFlags.NonPublic);
            watch.Restart();
            // Emulate a changed parent on every object, without saving the scene.
            foreach (var floor in floors)
            {
                var position = floor.transform.position;
                floor.transform.position += Vector3.up * .01f;
                floorUpdate.Invoke(floor, null);
                CheckDirty();
                floor.transform.position = position;
                floorUpdate.Invoke(floor, null);
            }
            foreach (var wall in walls) wallUpdate.Invoke(wall, null);
            Check((bool)dirty.GetValue(null), "All transform changes remain queued until LateUpdate");
            foreach (var wall in walls) wallCallback.Invoke(wall, null);
            Check(!(bool)dirty.GetValue(null), "One LateUpdate flush handles the complete building");
            Debug.Log($"BUILD_STARTUP batchedTransformChangesMs={watch.ElapsedMilliseconds}");
            foreach (var floor in floors) floorUpdate.Invoke(floor, null);
            foreach (var wall in walls) wallUpdate.Invoke(wall, null);
            Check(!(bool)dirty.GetValue(null), "Stationary building does not request another refresh");
            void CheckDirty()
            {
                if (!(bool)dirty.GetValue(null)) throw new Exception("Transform update flushed the queue prematurely");
            }
        }
        var parcel = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BuildPlot>()).Single(p => p.propertyId == 1);
        var manager = parcel.GetComponent<RoomConstruction>();
        manager.RefreshForEditing();
        SessionState.SetInt(Key + ".rooms", manager.rooms.Count);
        SessionState.SetFloat(Key + ".floor", manager.rooms.Sum(r => r.missingFloorArea));
        SessionState.SetFloat(Key + ".roof", manager.rooms.Sum(r => r.missingCeilingArea));
        Debug.Log($"BUILD_STARTUP editor rooms={manager.rooms.Count} missingFloor={manager.rooms.Sum(r => r.missingFloorArea)} missingRoof={manager.rooms.Sum(r => r.missingCeilingArea)} warning={manager.Warning}");
        foreach (var level in parcel.GetComponentsInChildren<BuildFloorCoverage>().GroupBy(f => Mathf.Round(parcel.Grid.InverseTransformPoint(f.transform.position).y * 100) / 100))
            Debug.Log($"BUILD_STARTUP editor floorY={level.Key} count={level.Count()}");
    }

    public static void InspectFoundation()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var plot = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BuildPlot>()).Single(p => p.propertyId == 1);
        foreach (var floor in plot.GetComponentsInChildren<BuildFloorCoverage>().Where(f => Mathf.Abs(plot.Grid.InverseTransformPoint(f.transform.position).y) < .1f).Take(2))
        {
            Debug.Log($"FOUNDATION {floor.name} enabled={floor.enabled} local={plot.Grid.InverseTransformPoint(floor.transform.position)} patch={floor.GetComponent<RoomFloorPatch>()} marker={floor.GetComponentInParent<PlacedBuildObject>()?.deleted}");
            foreach (var box in floor.GetComponentsInChildren<BoxCollider>(true))
                Debug.Log($"FOUNDATION BOX {box.name} enabled={box.enabled} active={box.gameObject.activeInHierarchy} trigger={box.isTrigger} center={box.center} size={box.size} low={plot.Grid.InverseTransformPoint(box.transform.TransformPoint(box.center-box.size*.5f))} high={plot.Grid.InverseTransformPoint(box.transform.TransformPoint(box.center+box.size*.5f))}");
            foreach (var renderer in floor.GetComponentsInChildren<Renderer>(true))
                Debug.Log($"FOUNDATION RENDER {renderer.name} enabled={renderer.enabled} bounds={renderer.bounds}");
        }
    }

    public static void Play()
    {
        Measure();
        SessionState.SetBool(Key, true);
        SessionState.SetInt(Key + ".result", 1);
        Hook();
        EditorApplication.EnterPlaymode();
    }
    static void Hook()
    {
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged -= State; EditorApplication.playModeStateChanged += State;
    }
    static void State(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        { phase = 0; deadline = EditorApplication.timeSinceStartup + 120; }
        if (state != PlayModeStateChange.EnteredEditMode) return;
        SessionState.SetBool(Key, false);
        SessionState.SetBool(Key+".performance",false);
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= State;
        Debug.Log("BUILD_STARTUP_PLAY finished, returned to Edit mode; result=" + SessionState.GetInt(Key + ".result", 1));
        EditorApplication.Exit(SessionState.GetInt(Key + ".result", 1));
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || phase == 99) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Building startup validation exceeded 120 seconds");
            var app = Bootstrapper.Instance;
            if (!app) return;
            switch (phase)
            {
                case 0:
                    if (app.GameStateMachine.CurrentState != GameState.Menu || app.SceneLoader.IsLoading) return;
                    Check(!app.SaveService.HasCurrentGame, "Boot from the full building reaches the menu without loading a save");
                    app.SceneLoader.LoadScene("10_World_City");
                    phase = 1;
                    break;
                case 1:
                    if (!UnityEngine.Object.FindAnyObjectByType<LocalPlayerMarker>()) return;
                    var parcel = UnityEngine.Object.FindObjectsByType<BuildPlot>(FindObjectsSortMode.None).SingleOrDefault(p => p.propertyId == 1);
                    var manager = parcel ? parcel.GetComponent<RoomConstruction>() : null;
                    if (!manager || manager.rooms.Count == 0 || manager.rooms.Any(r => r.shape == null)) return;
                    foreach (var room in manager.rooms.Where(r => !r.floorComplete || !r.ceilingComplete))
                        Debug.Log($"BUILD_STARTUP incomplete floor={room.floor} missingFloor={room.missingFloorArea} missingRoof={room.missingCeilingArea} warning={manager.Warning}");
                    Check(manager.rooms.Count == SessionState.GetInt(Key + ".rooms", -1) &&
                        Mathf.Abs(manager.rooms.Sum(r => r.missingFloorArea) - SessionState.GetFloat(Key + ".floor", -1)) < .01f &&
                        Mathf.Abs(manager.rooms.Sum(r => r.missingCeilingArea) - SessionState.GetFloat(Key + ".roof", -1)) < .01f,
                        "Runtime rooms and floor/ceiling coverage match the current authored scene");
                    Debug.Log($"BUILD_STARTUP_PLAY world rooms={manager.rooms.Count} frame={Time.frameCount}");
                    if(SessionState.GetBool(Key+".performance",false))
                    {
                        var player=UnityEngine.Object.FindAnyObjectByType<LocalPlayerMarker>();
                        var body=player.GetComponent<CharacterController>();if(body)body.enabled=false;
                        player.transform.position=parcel.Grid.TransformPoint(new Vector3(4,1,0));
                        if(body)body.enabled=true;
                        QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
                        frameTimes.Clear();sampledFrame=-1;maxLiveZones=maxSelectedZones=0;
                    }
                    startFrame = Time.frameCount;
                    phase = 2;
                    break;
                case 2:
                    if (Time.frameCount - startFrame < (SessionState.GetBool(Key+".performance",false)?180:30)) return;
                    stableRevision = RoomConstruction.Revision;
                    startFrame = Time.frameCount;
                    phase = 3;
                    break;
                case 3:
                    if(SessionState.GetBool(Key+".performance",false))
                    {
                        if(sampledFrame!=Time.frameCount){sampledFrame=Time.frameCount;frameTimes.Add(Time.unscaledDeltaTime*1000);}
                        foreach(var controller in UnityEngine.Object.FindObjectsByType<ReflectionQualityController>(FindObjectsSortMode.None))
                            CheckBudget(controller);
                        if(frameTimes.Count<240)return;
                        var ordered=frameTimes.OrderBy(t=>t).ToArray();
                        Debug.Log($"BUILD_PERF frames={ordered.Length} meanMs={ordered.Average():F2} medianMs={ordered[ordered.Length/2]:F2} p95Ms={ordered[(int)(ordered.Length*.95f)]:F2} rooms={UnityEngine.Object.FindObjectsByType<RoomConstruction>(FindObjectsSortMode.None).Sum(r=>r.rooms.Count)}");
                        Debug.Log($"BUILD_PERF reflectionsQuality={VideoSettings.Reflections} maxLiveZones={maxLiveZones} maxSelectedZones={maxSelectedZones}");
                        if(VideoSettings.Reflections>0)Check(maxSelectedZones>0,"Performance test exercised real room reflections");
                        var employees=UnityEngine.Object.FindObjectsByType<ShopEmployee>(FindObjectsSortMode.None);
                        Check(employees.Length==1,"Exactly one shop employee is assigned behind the counter");
                        Check(employees[0].GetComponentInChildren<PlayerContext>()==null&&employees[0].animator.GetCurrentAnimatorStateInfo(0).shortNameHash==Animator.StringToHash("Standing Idle"),"Employee uses idle animation without player context");
                    }
                    if (Time.frameCount - startFrame < 60) return;
                    Check(RoomConstruction.Revision == stableRevision, "60 stationary gameplay frames do not invalidate building geometry");
                    Check(!app.SaveService.HasCurrentGame, "Validation did not create or alter a save slot");
                    SessionState.SetInt(Key + ".result", 0);
                    phase = 99;
                    EditorApplication.ExitPlaymode();
                    break;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            phase = 99;
            EditorApplication.ExitPlaymode();
        }
    }
    static void CheckBudget(ReflectionQualityController controller)
    {
        maxLiveZones=Math.Max(maxLiveZones,controller.LiveZoneCount);maxSelectedZones=Math.Max(maxSelectedZones,controller.SelectedZoneCount);
        if(controller.SelectedZoneCount>3||controller.LiveZoneCount>4)throw new Exception("Reflection budget exceeded");
    }
}
#endif
