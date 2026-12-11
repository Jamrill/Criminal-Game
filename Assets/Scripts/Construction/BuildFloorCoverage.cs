using System.Collections.Generic;
using UnityEngine;
namespace JuegoCriminal.Construction
{
    // Explicit floor marker: furniture above a wall must not remove its top cap.
    [RequireComponent(typeof(BoxCollider))]
    public sealed class BuildFloorCoverage : MonoBehaviour
    {
        public static readonly HashSet<BuildFloorCoverage> Active=new HashSet<BuildFloorCoverage>();
        Matrix4x4 observedTransform;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry()=>Active.Clear();
        void OnEnable(){ observedTransform=transform.localToWorldMatrix;Active.Add(this);WallTopology.MarkDirty(); }
        void OnDisable(){ Active.Remove(this);WallTopology.MarkDirty(); }
        void Update()
        {
            // A private snapshot also catches parent moves without depending on
            // Transform.hasChanged, which another component can clear.
            var matrix=transform.localToWorldMatrix;
            if(matrix!=observedTransform){observedTransform=matrix;WallTopology.MarkDirty();}
        }

        public static bool Covers(WallTopology wall)
            =>Covers(wall,CaptureCoverage());
        public readonly struct Coverage
        {
            public readonly BuildFloorCoverage floor;
            public readonly Bounds bounds;
            public Coverage(BuildFloorCoverage floor,Bounds bounds){this.floor=floor;this.bounds=bounds;}
        }
        public static List<Coverage> CaptureCoverage()
        {
            var result=new List<Coverage>();
            foreach(var step in CaptureCoverageSteps(result)){}
            return result;
        }
        public static IEnumerable<int> CaptureCoverageSteps(List<Coverage> result)
        {
            var snapshot=new BuildFloorCoverage[Active.Count];Active.CopyTo(snapshot);
            foreach(var floor in snapshot)
            {
                yield return 0;
                if(!floor||!floor.isActiveAndEnabled)continue;
                bool any=false;var bounds=new Bounds();
                void Add(Vector3 point){if(!any){bounds=new Bounds(point,Vector3.zero);any=true;}else bounds.Encapsulate(point);}
                var patch=floor.GetComponent<RoomFloorPatch>();
                if(patch)
                {
                    foreach(var point in patch.triangles??System.Array.Empty<Vector3>())
                    {Add(patch.transform.TransformPoint(point));Add(patch.transform.TransformPoint(point-Vector3.up*RoomFloorPatch.Thickness));yield return 0;}
                }
                else foreach(var box in floor.GetComponentsInChildren<BoxCollider>())
                {
                    yield return 0;
                    if(!box.enabled||box.isTrigger)continue;
                    var low=box.center-box.size*.5f;var high=box.center+box.size*.5f;
                    foreach(float x in new[]{low.x,high.x})foreach(float y in new[]{low.y,high.y})foreach(float z in new[]{low.z,high.z})Add(box.transform.TransformPoint(new Vector3(x,y,z)));
                }
                if(any)result.Add(new Coverage(floor,bounds));
            }
        }
        public static bool Covers(WallTopology wall,IReadOnlyList<Coverage> candidates,bool below=false)
        {
            bool result=false;
            foreach(var step in CoversSteps(wall,candidates,below,value=>result=value)){}
            return result;
        }
        public static IEnumerable<int> CoversSteps(WallTopology wall,IReadOnlyList<Coverage> candidates,bool below,System.Action<bool> result)
        {
            using var work=CoversGeometrySteps(wall,candidates,below,result).GetEnumerator();
            while(true)
            {
                bool more;
                try{more=work.MoveNext();}
                catch(RoomGeometry.GeometryLimitException){result(false);yield break;}
                if(!more)yield break;
                yield return 0;
            }
        }
        static IEnumerable<int> CoversGeometrySteps(WallTopology wall,IReadOnlyList<Coverage> candidates,bool below,System.Action<bool> result)
        {
            bool tested=false;
            foreach(var box in wall.GetComponentsInChildren<BoxCollider>())
            {
                yield return 0;
                if(!box.enabled || box.isTrigger)continue;
                var top=box.transform.TransformPoint(box.center+Vector3.up*box.size.y*(below?-.5f:.5f));
                if(Mathf.Abs(Vector3.Dot(top-wall.Bottom,wall.transform.up)-(below?0:wall.WorldHeight))>.06f)continue;
                tested=true;
                var min=box.center-box.size*.5f;var max=box.center+box.size*.5f;
                if(below)max.y=min.y;
                var contactBounds=new Bounds(top,Vector3.zero);
                foreach(float x in new[]{min.x,max.x})foreach(float z in new[]{min.z,max.z})contactBounds.Encapsulate(box.transform.TransformPoint(new Vector3(x,max.y,z)));
                // Keep the exact polygon test below, but reject distant slabs first.
                contactBounds.Expand(.13f*Mathf.Max(1,box.transform.lossyScale.magnitude));
                var pieces=new List<List<Vector2>>();
                foreach(var candidate in candidates)
                {
                    yield return 0;
                    var floor=candidate.floor;
                    if(!floor || !floor.isActiveAndEnabled || floor.gameObject.scene!=wall.gameObject.scene)continue;
                    if(!candidate.bounds.Intersects(contactBounds))continue;
                    var patch=floor.GetComponent<RoomFloorPatch>();
                    if(patch)
                    {
                        float patchTop=box.transform.InverseTransformPoint(patch.SurfacePoint).y;
                        if(patchTop>=max.y-.06f && patchTop-RoomFloorPatch.Thickness<=max.y+.06f)pieces.AddRange(patch.PlanarPieces(box.transform));
                        continue;
                    }
                    foreach(var slab in floor.GetComponentsInChildren<BoxCollider>())
                    {
                        if(!slab.enabled || slab.isTrigger)continue;
                        var m=box.transform.worldToLocalMatrix*slab.transform.localToWorldMatrix;
                        // Modular floors are aligned with the grid (including quarter turns).
                        var right=m.MultiplyVector(Vector3.right).normalized;
                        var up=m.MultiplyVector(Vector3.up).normalized;
                        if(Mathf.Abs(up.y)<.999f || Mathf.Max(Mathf.Abs(right.x),Mathf.Abs(right.z))<.999f)continue;
                        var low=slab.center-slab.size*.5f;var high=slab.center+slab.size*.5f;
                        var b=new Bounds(m.MultiplyPoint3x4(low),Vector3.zero);
                        foreach(float x in new[]{low.x,high.x})foreach(float y in new[]{low.y,high.y})foreach(float z in new[]{low.z,high.z})b.Encapsulate(m.MultiplyPoint3x4(new Vector3(x,y,z)));
                        if(b.min.y>max.y+.06f || b.max.y<max.y-.06f)continue;
                        pieces.Add(new List<Vector2>{new Vector2(b.min.x,b.min.z),new Vector2(b.max.x,b.min.z),new Vector2(b.max.x,b.max.z),new Vector2(b.min.x,b.max.z)});
                    }
                }
                var region=new RoomGeometry.Region{min=new Vector2(min.x,min.z),max=new Vector2(max.x,max.z),outline=new List<Vector2>{new Vector2(min.x,min.z),new Vector2(max.x,min.z),new Vector2(max.x,max.z),new Vector2(min.x,max.z)}};
                var missing=new List<List<Vector2>>();
                foreach(var step in RoomGeometry.MissingSteps(region,pieces,missing))yield return step;
                if(missing.Count>0){result(false);yield break;}
            }
            result(tested);
        }
    }
}
