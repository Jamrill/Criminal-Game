using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace JuegoCriminal.Construction
{
    // Swap only the wall skin: preserve colliders, doors, object identity and saved finish.
    public sealed class WallTopology : MonoBehaviour
    {
        public MeshFilter wall;
        public Mesh[] variants = new Mesh[3];
        [Serializable] public class Materials { public Material[] values; }
        public Materials[] variantMaterials = new Materials[3];
        public Vector3[] connections;
        [Tooltip("Pares inicio/fin de cada brazo de la pared, en coordenadas locales.")]
        public Vector3[] segmentPoints;
        public Vector3 bottomCenter;
        public float height=7;
        public int currentVariant;
        public bool automaticVariants=true;
        private static readonly HashSet<WallTopology> active=new HashSet<WallTopology>();
        private static bool dirty;
        static IEnumerator<int> pendingRefresh;
        static int refreshFrame=-1;
        public static int Revision {get;private set;}
        private Matrix4x4 observedTransform;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetRegistry() { pendingRefresh?.Dispose();pendingRefresh=null;refreshFrame=-1;active.Clear(); dirty=true; Revision=0; }
        private void OnEnable()
        {
            if(Application.isPlaying && GetComponentInParent<PlacedBuildObject>())
            {
                automaticVariants=true;
                foreach(var box in GetComponentsInChildren<BoxCollider>(true))if(!box.isTrigger)box.enabled=true;
            }
            observedTransform=transform.localToWorldMatrix;active.Add(this);MarkDirty();
        }
        private void OnDisable() { active.Remove(this); MarkDirty(); }
        private void Update()
        {
            // Inspector moves/scales and parent transforms must invalidate rooms too.
            // Keep our own snapshot: other components may clear Transform.hasChanged.
            var matrix=transform.localToWorldMatrix;
            if(matrix!=observedTransform){observedTransform=matrix;MarkDirty();}
        }
        // All wall/floor Update callbacks collect changes before any LateUpdate
        // flushes them. Interleaving invalidation and refresh in LateUpdate used
        // to rebuild the entire building once per changed floor on startup.
        private void LateUpdate()
        {
            if(refreshFrame==Time.frameCount)return;
            refreshFrame=Time.frameCount;
            if(dirty)
            {
                pendingRefresh?.Dispose();pendingRefresh=RefreshSteps().GetEnumerator();dirty=false;
            }
            if(pendingRefresh==null)return;
            if(ConstructionWork.AdvanceFrame(pendingRefresh)){pendingRefresh.Dispose();pendingRefresh=null;}
        }
        public Vector3 Bottom => transform.TransformPoint(bottomCenter);
        public float WorldHeight => height*Mathf.Abs(transform.lossyScale.y);
        public static void MarkDirty() { dirty=true;unchecked{Revision++;}RoomConstruction.MarkDirty(); }
        public bool JoinsAt(Vector3 position, Quaternion rotation, Vector3 scale, WallTopology other)
        {
            if(!other || connections==null || other.connections==null) return false;
            int matches=0;
            foreach(var local in WallGeometry.Contacts(this).Distinct())
                foreach(var end in WallGeometry.Contacts(other).Distinct())
                    if(Vector3.Distance(position+rotation*Vector3.Scale(local,scale),other.transform.TransformPoint(end))<.06f) { matches++; break; }
            return matches==1;
        }
        public static int ChooseVariant(bool closedSides,bool coveredAbove) => closedSides ? coveredAbove ? 2 : 1 : 0;
        public static void RefreshAll()
        {
            pendingRefresh?.Dispose();pendingRefresh=null;
            foreach(var step in RefreshSteps()){}
        }
        static IEnumerable<int> RefreshSteps()
        {
            dirty=false;
            active.RemoveWhere(item=>!item || !item.isActiveAndEnabled);
            var contacts=new Dictionary<Vector3Int,List<(WallTopology wall,Vector3 point)>>();
            var levels=new Dictionary<int,List<WallTopology>>();
            var tops=new Dictionary<int,List<WallTopology>>();
            var snapshot=active.ToArray();
            foreach(var item in snapshot)
            {
                yield return 0;
                int level=Mathf.FloorToInt(item.Bottom.y/.06f);
                if(!levels.TryGetValue(level,out var atLevel))levels[level]=atLevel=new List<WallTopology>();atLevel.Add(item);
                int topLevel=Mathf.FloorToInt((item.Bottom+item.transform.up*item.WorldHeight).y/.06f);
                if(!tops.TryGetValue(topLevel,out var atTop))tops[topLevel]=atTop=new List<WallTopology>();atTop.Add(item);
                if(item.connections==null)continue;
                foreach(var local in WallGeometry.Contacts(item).Distinct())
                {
                    var point=item.transform.TransformPoint(local);var cell=ContactCell(point);
                    if(!contacts.TryGetValue(cell,out var bucket))contacts[cell]=bucket=new List<(WallTopology,Vector3)>();
                    bucket.Add((item,point));
                }
            }
            var floors=new List<BuildFloorCoverage.Coverage>();
            foreach(var step in BuildFloorCoverage.CaptureCoverageSteps(floors))yield return step;
            // Snapshot because sales can invalidate the registry between frames.
            foreach(var item in snapshot)
            {
                if(item && item.isActiveAndEnabled)
                    foreach(var step in item.RefreshVariantSteps(contacts,levels,tops,floors,snapshot))yield return step;
                yield return 0;
            }
        }
        public static void RefreshScene(UnityEngine.SceneManagement.Scene scene)
        {
            foreach(var root in scene.GetRootGameObjects())
                foreach(var wall in root.GetComponentsInChildren<WallTopology>()) if(wall.isActiveAndEnabled) active.Add(wall);
            RefreshAll();
        }
        static Vector3Int ContactCell(Vector3 point)=>new Vector3Int(Mathf.FloorToInt(point.x/.06f),Mathf.FloorToInt(point.y/.06f),Mathf.FloorToInt(point.z/.06f));
        private IEnumerable<int> RefreshVariantSteps(Dictionary<Vector3Int,List<(WallTopology wall,Vector3 point)>> contacts,Dictionary<int,List<WallTopology>> levels,Dictionary<int,List<WallTopology>> tops,IReadOnlyList<BuildFloorCoverage.Coverage> floors,WallTopology[] snapshot)
        {
            if(!automaticVariants) yield break;
            if(!wall || connections==null || connections.Length<2) yield break;
            bool closed=true, above=false;
            foreach(var local in connections)
            {
                var point=transform.TransformPoint(local); bool joined=false;
                var cell=ContactCell(point);
                for(int x=-1;x<=1&&!joined;x++)for(int y=-1;y<=1&&!joined;y++)for(int z=-1;z<=1&&!joined;z++)
                {
                    if(!contacts.TryGetValue(cell+new Vector3Int(x,y,z),out var bucket))continue;
                    foreach(var contact in bucket)
                        if(contact.wall!=this && contact.wall.gameObject.scene==gameObject.scene && (point-contact.point).sqrMagnitude<.06f*.06f){joined=true;break;}
                }
                if(!joined) { closed=false; break; }
            }
            if((transform.up-Vector3.up).sqrMagnitude<1e-12f)
            {
                var candidates=new List<WallTopology>();int level=Mathf.FloorToInt((Bottom.y+WorldHeight)/.06f);
                for(int i=level-1;i<=level+1;i++)if(levels.TryGetValue(i,out var atLevel))candidates.AddRange(atLevel);
                foreach(var step in WallGeometry.CoveredAboveSteps(this,candidates,false,value=>above=value))yield return step;
            }
            else foreach(var step in WallGeometry.CoveredAboveSteps(this,snapshot,false,value=>above=value))yield return step;
            if(closed && !above)
                foreach(var step in BuildFloorCoverage.CoversSteps(this,floors,false,value=>above=value))yield return step;
            // Some authored semi-complete T/cross meshes also omit the bottom.
            // A covered roof or joined ends do not prove the underside is hidden.
            // Use the closed complete mesh whenever the base is exposed.
            if(closed)
            {
                IEnumerable<WallTopology> below=snapshot;
                if((transform.up-Vector3.up).sqrMagnitude<1e-12f)
                {
                    var candidates=new List<WallTopology>();int level=Mathf.FloorToInt(Bottom.y/.06f);
                    for(int i=level-1;i<=level+1;i++)if(tops.TryGetValue(i,out var atLevel))candidates.AddRange(atLevel);
                    below=candidates;
                }
                bool supported=false;
                foreach(var step in WallGeometry.CoveredAboveSteps(this,below,true,value=>supported=value))yield return step;
                if(!supported)
                    foreach(var step in BuildFloorCoverage.CoversSteps(this,floors,true,value=>supported=value))yield return step;
                if(!supported){above=false;closed=false;}
            }
            SetVariant(ChooseVariant(closed,above));
        }
        public void SetVariant(int index)
        {
            if(!wall || variants==null || index>=variants.Length || !variants[index]) return;
            if(wall.sharedMesh==variants[index]) { currentVariant=index; return; }
            var renderer=wall.GetComponent<MeshRenderer>();
            // Preserve a painted finish; glass/frame slots keep their own materials.
            Material finish=null;
            var surface=GetComponent<BuildSurface>();
            if(surface) foreach(var slot in surface.slots)
                if(slot.renderer==renderer && slot.index<renderer.sharedMaterials.Length) { finish=renderer.sharedMaterials[slot.index]; break; }
            wall.sharedMesh=variants[index]; currentVariant=index;
            if(renderer && variantMaterials.Length>index)
            {
                var materials=(Material[])variantMaterials[index].values.Clone();
                if(finish && surface) foreach(var slot in surface.slots)
                    if(slot.renderer==renderer && slot.index<materials.Length) materials[slot.index]=finish;
                renderer.sharedMaterials=materials;
            }
        }
    }
}
