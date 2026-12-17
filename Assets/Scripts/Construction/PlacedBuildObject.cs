using System;
using UnityEngine;
namespace JuegoCriminal.Construction
{
    [Serializable] public sealed class BuildRecord
    {
        public string id, definitionId, sceneName;
        public int propertyId, finish;
        public bool deleted;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 scale = Vector3.one;
        public Vector3 cellCenter;
        public Vector3[] floorTriangles;
        public bool hasFloorPatch;
        public bool allowAutomaticRebuild;
        public PropertyEntranceRecord entrance;
        public bool hasPropertyEntrance;
    }
    public sealed class PlacedBuildObject : MonoBehaviour
    {
        public string persistentId, definitionId;
        public int propertyId, finish;
        public Vector3 cellCenter;
        public bool runtimePlaced;
        public bool deleted;
        public BuildRecord Capture() => new BuildRecord { id=persistentId,definitionId=definitionId,propertyId=propertyId,finish=finish,
            position=transform.position,rotation=transform.rotation,scale=transform.lossyScale,cellCenter=cellCenter,sceneName=gameObject.scene.name,deleted=deleted,
            floorTriangles=GetComponent<RoomFloorPatch>() is RoomFloorPatch patch?patch.triangles:null,
            hasFloorPatch=GetComponent<RoomFloorPatch>(),
            hasPropertyEntrance=GetComponent<PropertyEntrance>(),
            entrance=GetComponent<PropertyEntrance>() is PropertyEntrance entrance?entrance.Capture():null };
        // Nested floor landings belong to Stairs, not to a separately editable tile.
        public bool ProtectedFloor=>GetComponent<BuildFloorCoverage>();
        public void Demolish(bool allowAutomaticRebuild=false)
        {
            if(deleted || (ProtectedFloor && !FloorEditing.CanRemove(this)))return;
            if(string.IsNullOrEmpty(persistentId))persistentId=Guid.NewGuid().ToString("N");
            var record=Capture();record.deleted=true;record.allowAutomaticRebuild=allowAutomaticRebuild;BuildDeletionLedger.RemoveObject(this,record);
        }
        public void Restore(BuildRecord r, BuildCatalog catalog)
        {
            if(r.deleted){BuildDeletionLedger.RemoveObject(this,r);return;}
            persistentId=r.id; definitionId=r.definitionId; propertyId=r.propertyId; finish=r.finish; cellCenter=r.cellCenter;
            deleted=r.deleted;gameObject.SetActive(!deleted);
            // Records use world transforms, including old saves whose objects were roots.
            transform.SetParent(null,true);
            transform.SetPositionAndRotation(r.position,r.rotation); transform.localScale=r.scale;
            ConstructionPersistence.ParentToPlot(this);
            // Saved construction uses automatic skins, including legacy prefabs
            // which were authored with the incomplete variant pinned manually.
            foreach(var topology in GetComponentsInChildren<WallTopology>(true))
            {
                topology.automaticVariants=true;
                foreach(var box in topology.GetComponentsInChildren<BoxCollider>(true))if(!box.isTrigger)box.enabled=true;
            }
            if(r.hasPropertyEntrance&&r.entrance!=null)
            {
                var entrance=GetComponent<PropertyEntrance>();
                if(!entrance)entrance=gameObject.AddComponent<PropertyEntrance>();
                entrance.Restore(r.entrance);
            }
            else if(GetComponent<PropertyEntrance>() is PropertyEntrance entrance)entrance.EnsureIdentity();
            var plot=GetComponentInParent<BuildPlot>();if(plot)BuildDeletionLedger.For(plot).Forget(r.id);
            // hasFloorPatch preserves deliberately empty/sanitised patches;
            // legacy nonempty triangle arrays remain supported as well.
            // Unity's JSON round-trip can turn a null array into an empty array.
            // Only floor entries may restore a patch: otherwise loading a wall
            // creates an empty floor mesh and disables its real mesh/colliders.
            if(FloorEditing.IsFloor(catalog.Find(r.definitionId)) &&
                (r.hasFloorPatch || r.floorTriangles!=null && r.floorTriangles.Length>0))
            {
                var patch=GetComponent<RoomFloorPatch>();
                if(!patch)
                {
                    var renderer=GetComponentInChildren<MeshRenderer>(true);
                    var mats=renderer?renderer.sharedMaterials:System.Array.Empty<Material>();
                    patch=gameObject.AddComponent<RoomFloorPatch>();patch.materials=mats;
                }
                patch.triangles=r.floorTriangles;patch.Rebuild();
            }
            else if(GetComponent<RoomFloorPatch>() is RoomFloorPatch oldPatch)
            {
                oldPatch.enabled=false;
                foreach(var renderer in GetComponentsInChildren<Renderer>(true))if(renderer.gameObject.hideFlags==HideFlags.None)renderer.enabled=true;
                foreach(var collider in GetComponentsInChildren<Collider>(true))if(collider.gameObject.hideFlags==HideFlags.None)collider.enabled=true;
                if(Application.isPlaying)Destroy(oldPatch);else DestroyImmediate(oldPatch);
            }
            WallTopology.MarkDirty();
            ApplyFinish(catalog,finish);
        }
        internal void ApplyFinish(BuildCatalog catalog,int value)
        {
            finish=value;
            if(finish>=0 && finish<catalog.finishes.Length)
                foreach(var surface in GetComponentsInChildren<BuildSurface>(true))surface.Apply(catalog.finishes[finish]);
        }
    }
}
