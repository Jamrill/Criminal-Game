using System.Linq;
using UnityEngine;

namespace JuegoCriminal.Construction
{
    // Storey rule: removing the last wall removes everything above its top.
    // Shared by preview and host transactions; never mutates the scene itself.
    public static class StructuralDemolition
    {
        public static void Expand(WallChangePlan plan,BuildCatalog catalog)
        {
            if(plan==null || !plan.plot || !string.IsNullOrEmpty(plan.error))return;
            var plot=plan.plot;
            var items=plot.GetComponentsInChildren<PlacedBuildObject>()
                .Where(p=>!p.deleted && p.GetComponentInParent<BuildPlot>()==plot).ToArray();
            float cutoff=float.PositiveInfinity;
            foreach(var removed in plan.removed.ToArray())
            {
                var wall=removed?removed.GetComponent<WallTopology>():null;if(!wall)continue;
                float bottom=plot.Grid.InverseTransformPoint(wall.Bottom).y;
                bool remains=items.Any(p=>!plan.removed.Contains(p) && p.GetComponent<WallTopology>() is WallTopology w &&
                    Mathf.Abs(plot.Grid.InverseTransformPoint(w.Bottom).y-bottom)<.06f);
                if(remains)continue;
                remains=plan.added.Any(r=>catalog.Find(r.definitionId)?.prefab.GetComponent<WallTopology>() is WallTopology w &&
                    Mathf.Abs(plot.Grid.InverseTransformPoint(r.position+r.rotation*Vector3.Scale(w.bottomCenter,r.scale)).y-bottom)<.06f);
                if(!remains)cutoff=Mathf.Min(cutoff,plot.Grid.InverseTransformPoint(wall.Bottom+wall.transform.up*wall.WorldHeight).y);
            }
            if(float.IsPositiveInfinity(cutoff))return;
            foreach(var item in items)
            {
                if(plan.removed.Contains(item))continue;
                var entry=catalog.Find(item.definitionId);if(entry==null)continue;
                if(StairConstruction.IsStairs(entry) && StairConstruction.Passage(catalog,plot,item.Capture(),out _,out float top) && top>=cutoff-.06f)
                {plan.removed.Add(item);continue;}
                float bottom=plot.Grid.InverseTransformPoint(item.transform.TransformPoint(new Vector3(entry.bounds.center.x,entry.bounds.min.y,entry.bounds.center.z))).y;
                // Floor pivots can lie beneath their top surface.
                if(item.ProtectedFloor){StairConstruction.Tile(item,plot.Grid,out float surface);bottom=surface;}
                if(bottom>=cutoff-.06f && bottom>plot.foundationHeight+.06f)plan.removed.Add(item);
            }
        }
    }
}
