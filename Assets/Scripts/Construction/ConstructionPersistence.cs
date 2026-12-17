using System.Collections;
using System.Linq;
using JuegoCriminal.Core;
using UnityEngine;
using System.Collections.Generic;
using JuegoCriminal.Services;
using UnityEngine.SceneManagement;
namespace JuegoCriminal.Construction
{
    public sealed class ConstructionPersistence : MonoBehaviour
    {
        public BuildCatalog catalog;
        private static readonly Dictionary<int, SaveData> Restored = new Dictionary<int, SaveData>();
        // Scoped to one restore, never retained across scene reloads or edits.
        sealed class RestoreIndex
        {
            public readonly Scene scene;
            public readonly BuildPlot[] plots;
            public readonly Dictionary<int,BuildPlot[]> byProperty;
            public readonly Dictionary<string,List<PlacedBuildObject>> objects=new();
            public RestoreIndex(Scene scene)
            {
                this.scene=scene;
                plots=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>(true)).ToArray();
                byProperty=plots.GroupBy(p=>p.propertyId).ToDictionary(g=>g.Key,g=>g.ToArray());
            }
            public void CaptureObjects()
            {
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var item in root.GetComponentsInChildren<PlacedBuildObject>(true))
                        if(!item.deleted && !string.IsNullOrEmpty(item.persistentId))
                        {
                            if(!objects.TryGetValue(item.persistentId,out var list))objects[item.persistentId]=list=new();
                            list.Add(item);
                        }
            }
        }
        static RestoreIndex restoring;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            Restored.Clear();
            restoring=null;
            SceneManager.sceneUnloaded -= ForgetScene;
            SceneManager.sceneUnloaded += ForgetScene;
        }
        private static void ForgetScene(Scene scene) => Restored.Remove(scene.handle);
        private IEnumerator Start()
        {
            while(!Bootstrapper.Instance || !Bootstrapper.Instance.SaveService || !Bootstrapper.Instance.SaveService.HasCurrentGame) yield return null;
            RestoreScene(Bootstrapper.Instance.SaveService.Current,gameObject.scene);
        }
        public void RestoreScene(SaveData data, Scene scene)
        {
            if (!catalog || data==null || !scene.IsValid() || !scene.isLoaded) return;
            if (Restored.TryGetValue(scene.handle,out var previous) && ReferenceEquals(previous,data)) return;
            var previousIndex=restoring;
            var index=new RestoreIndex(scene);restoring=index;
            try
            {
            foreach(var plot in index.plots)BuildDeletionLedger.Migrate(plot);
            index.CaptureObjects();
            foreach(var record in (data.buildings ?? System.Array.Empty<BuildRecord>()).Where(r=>r!=null && r.sceneName==scene.name))
            {
                var matches=!string.IsNullOrEmpty(record.id) && index.objects.TryGetValue(record.id,out var indexed)
                    ?indexed.Where(p=>p && !p.deleted).ToArray():System.Array.Empty<PlacedBuildObject>();
                var existing=matches.FirstOrDefault();
                // One saved identity represents one object. Legacy duplicate
                // instances must not leave invisible colliders after a sale.
                foreach(var duplicate in matches.Skip(1))
                {
                    duplicate.persistentId=string.Empty;duplicate.deleted=true;duplicate.gameObject.SetActive(false);
                    if(Application.isPlaying)Destroy(duplicate.gameObject);else DestroyImmediate(duplicate.gameObject);
                }
                if(record.deleted)
                {
                    RememberDeletion(record,scene);
                    if(existing)BuildDeletionLedger.RemoveObject(existing);
                    if(!string.IsNullOrEmpty(record.id))index.objects.Remove(record.id);
                    continue;
                }
                if(existing && existing.definitionId!=record.definitionId && !record.deleted)
                {
                    var replacement=Spawn(catalog,record,true,scene);
                    if(replacement)
                    {
                        existing.persistentId=string.Empty;existing.deleted=true;existing.gameObject.SetActive(false);
                        if(Application.isPlaying)Destroy(existing.gameObject);else DestroyImmediate(existing.gameObject);
                        existing=replacement;
                    }
                }
                else if(existing)
                {if(!RestoreFinishOnly(existing,record))existing.Restore(record,catalog);}
                else
                {
                    existing=Spawn(catalog,record,true,scene);
                }
                if(!string.IsNullOrEmpty(record.id))index.objects[record.id]=existing?new(){existing}:new();
            }
            // Repair legacy stair ceilings once after the complete world is in
            // place, not on every cooperative delta or construction transaction.
            if(!Restored.ContainsKey(scene.handle))
                foreach(var plot in index.plots)
                    StairConstruction.RefreshExistingOpenings(plot);
            Restored[scene.handle]=data;
            }
            finally {restoring=previousIndex;}
        }
        bool RestoreFinishOnly(PlacedBuildObject item,BuildRecord record)
        {
            if(record.finish<0 || record.finish>=catalog.finishes.Length || item.finish==record.finish)return false;
            var previous=item.Capture();previous.finish=record.finish;
            if(JsonUtility.ToJson(previous)!=JsonUtility.ToJson(record))return false;
            // Painting does not change walls, colliders, rooms or floor patches.
            item.ApplyFinish(catalog,record.finish);BuildDeletionLedger.MarkChanged();return true;
        }
        static BuildPlot[] Plots(Scene scene,int propertyId)
        {
            if(restoring!=null && restoring.scene==scene)
                return restoring.byProperty.TryGetValue(propertyId,out var plots)?plots:System.Array.Empty<BuildPlot>();
            return scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BuildPlot>(true)).Where(p=>p.propertyId==propertyId).ToArray();
        }
        public static void ParentToPlot(PlacedBuildObject marker)
        {
            var plots=Plots(marker.gameObject.scene,marker.propertyId);
            if(plots.Length==1) marker.transform.SetParent(plots[0].transform,true);
            else Debug.LogWarning("Construction requires a unique solar for property "+marker.propertyId,marker);
        }
        public static PlacedBuildObject Spawn(BuildCatalog catalog,BuildRecord record,bool runtime,Scene scene=default)
        {
            if(!scene.IsValid() && !string.IsNullOrEmpty(record.sceneName))scene=SceneManager.GetSceneByName(record.sceneName);
            if(!scene.IsValid())scene=SceneManager.GetActiveScene();
            if(record.deleted){RememberDeletion(record,scene);return null;}
            var entry=catalog.Find(record.definitionId);
            if(entry==null || !entry.prefab) { Debug.LogWarning("Unknown building: "+record.definitionId); return null; }
            var go=Instantiate(entry.prefab,record.position,record.rotation);
            if(!scene.IsValid() && !string.IsNullOrEmpty(record.sceneName))scene=SceneManager.GetSceneByName(record.sceneName);
            if(scene.IsValid() && scene.isLoaded && go.scene!=scene)SceneManager.MoveGameObjectToScene(go,scene);
            var marker=go.GetComponent<PlacedBuildObject>(); if(!marker) marker=go.AddComponent<PlacedBuildObject>();
            marker.runtimePlaced=runtime; marker.Restore(record,catalog); return marker;
        }
        static void RememberDeletion(BuildRecord record,Scene scene)
        {
            var plots=Plots(scene,record.propertyId);
            if(plots.Length==1)BuildDeletionLedger.For(plots[0]).Remember(record);
        }
    }
}
