using UnityEngine;

namespace JuegoCriminal.Construction
{
    public static class BuildFootprint
    {
        public static bool Uses(BuildEntry entry)=>entry!=null && entry.prefab && entry.category==BuildCategory.Furniture && entry.mount!=BuildMount.Doorway;
        public static Vector2Int Cells(BuildEntry entry)=>new Vector2Int(Mathf.Max(1,entry.footprintCells.x),Mathf.Max(1,entry.footprintCells.y));
        public static Vector3 Anchor(BuildEntry entry,Vector3 position,Quaternion rotation)
            =>entry.useAuthoredOrigin?position:position+rotation*new Vector3(entry.bounds.center.x,entry.mount==BuildMount.Ceiling?entry.bounds.max.y:entry.bounds.min.y,entry.bounds.center.z);
        public static Vector2 SizeOnGrid(BuildEntry entry,BuildPlot plot,Quaternion rotation)
        {
            var cells=Cells(entry);var relative=Quaternion.Inverse(plot.Grid.rotation)*rotation;
            var x=relative*Vector3.right*(cells.x*BuildPlot.CellSize);
            var z=relative*Vector3.forward*(cells.y*BuildPlot.CellSize);
            return new Vector2(Mathf.Abs(x.x)+Mathf.Abs(z.x),Mathf.Abs(x.z)+Mathf.Abs(z.z));
        }
        public static Vector3 SnapAnchor(BuildEntry entry,BuildPlot plot,Vector3 point,Quaternion rotation)
        {
            if(entry.useAuthoredOrigin)
            {
                var p=plot.Grid.InverseTransformPoint(point);var offset=plot.FurnitureGridOffset;
                float step=entry.modular?1:BuildPlot.CellSize;
                p.x=offset.x+Mathf.Round((p.x-offset.x)/step)*step;
                p.z=offset.y+Mathf.Round((p.z-offset.y)/step)*step;
                return plot.Grid.TransformPoint(p);
            }
            if(!Uses(entry) && !FloorEditing.IsFloor(entry))return plot.SnapOrigin(point);
            var local=plot.Grid.InverseTransformPoint(point);var half=SizeOnGrid(entry,plot,rotation)*.5f;
            var origin=plot.FurnitureGridOffset;
            float x=Mathf.Round((local.x-origin.x-half.x)/BuildPlot.CellSize);
            float z=Mathf.Round((local.z-origin.y-half.y)/BuildPlot.CellSize);
            if(plot.TryFurnitureGridLayout(out _,out var count) && plot.Contains(point))
            {
                x=Mathf.Clamp(x,0,Mathf.Max(0,count.x-Mathf.RoundToInt(half.x*2/BuildPlot.CellSize)));
                z=Mathf.Clamp(z,0,Mathf.Max(0,count.y-Mathf.RoundToInt(half.y*2/BuildPlot.CellSize)));
            }
            local.x=origin.x+x*BuildPlot.CellSize+half.x;
            local.z=origin.y+z*BuildPlot.CellSize+half.y;
            return plot.Grid.TransformPoint(local);
        }
        public static Rect RectOnGrid(BuildEntry entry,BuildPlot plot,Vector3 position,Quaternion rotation)
        {
            if(entry.useAuthoredOrigin)
            {
                var b=entry.bounds;var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);var max=-min;
                foreach(float x in new[]{b.min.x,b.max.x})foreach(float z in new[]{b.min.z,b.max.z})
                {var p=plot.Grid.InverseTransformPoint(position+rotation*new Vector3(x,0,z));min=Vector2.Min(min,new Vector2(p.x,p.z));max=Vector2.Max(max,new Vector2(p.x,p.z));}
                return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            }
            var center=plot.Grid.InverseTransformPoint(Anchor(entry,position,rotation));var size=SizeOnGrid(entry,plot,rotation);
            return new Rect(new Vector2(center.x,center.z)-size*.5f,size);
        }
        public static bool Overlap(Rect a,Rect b)=>a.xMin<b.xMax-.01f && a.xMax>b.xMin+.01f && a.yMin<b.yMax-.01f && a.yMax>b.yMin+.01f;
        public static bool SameSurface(BuildEntry a,Vector3 anchorA,BuildEntry b,Vector3 anchorB,BuildPlot plot)
            =>a.mount==b.mount && Mathf.Abs(Vector3.Dot(anchorA-anchorB,plot.Grid.up))<.12f;
        public static bool IsAvailable(BuildEntry entry,BuildPlot plot,Vector3 position,Quaternion rotation,System.Collections.Generic.ICollection<Collider> blockers=null)
        {
            if(!Uses(entry) || entry.modular)return true;
            var anchor=Anchor(entry,position,rotation);var local=plot.Grid.InverseTransformPoint(anchor);
            var rect=RectOnGrid(entry,plot,position,rotation);
            foreach(float x in new[]{rect.xMin+.01f,rect.xMax-.01f})foreach(float z in new[]{rect.yMin+.01f,rect.yMax-.01f})
                if(!plot.Contains(plot.Grid.TransformPoint(new Vector3(x,local.y,z))))return false;
            var catalog=plot.catalog;if(!catalog)return true;
            bool available=true;
            foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>())
            {
                if(item.deleted || item.propertyId!=plot.propertyId || item.GetComponentInParent<BuildPlot>()!=plot)continue;
                var other=catalog.Find(item.definitionId);if(!Uses(other) || other.modular)continue;
                var otherAnchor=Anchor(other,item.transform.position,item.transform.rotation);
                if(SameSurface(entry,anchor,other,otherAnchor,plot) && Overlap(rect,RectOnGrid(other,plot,item.transform.position,item.transform.rotation)))
                {
                    available=false;if(blockers==null)return false;
                    foreach(var collider in item.GetComponentsInChildren<Collider>())if(collider.enabled&&!collider.isTrigger)blockers.Add(collider);
                }
            }
            return available;
        }
        static BuildPlot modulePlot;
        static int moduleRevision=-1;
        static PlacedBuildObject[] moduleItems=System.Array.Empty<PlacedBuildObject>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetModules(){modulePlot=null;moduleRevision=-1;moduleItems=System.Array.Empty<PlacedBuildObject>();}
        public static Vector3 SnapModule(BuildEntry entry,BuildPlot plot,Vector3 fallback,Quaternion rotation,Vector3 pointer)
        {
            if(!entry.modular || entry.connectionPoints==null || entry.connectionDirections==null)return fallback;
            if(modulePlot!=plot || moduleRevision!=RoomConstruction.Revision)
            {modulePlot=plot;moduleRevision=RoomConstruction.Revision;moduleItems=plot.GetComponentsInChildren<PlacedBuildObject>();}
            float best=.85f*.85f;var result=fallback;
            foreach(var item in moduleItems)
            {
                if(!item || item.deleted || !item.isActiveAndEnabled || item.GetComponentInParent<BuildPlot>()!=plot)continue;
                var other=plot.catalog.Find(item.definitionId);
                if(other==null || !other.modular || other.connectionPoints==null || other.connectionDirections==null)continue;
                for(int a=0;a<Mathf.Min(entry.connectionPoints.Length,entry.connectionDirections.Length);a++)
                    for(int b=0;b<Mathf.Min(other.connectionPoints.Length,other.connectionDirections.Length);b++)
                    {
                        if(Vector3.Dot(rotation*entry.connectionDirections[a],item.transform.TransformDirection(other.connectionDirections[b]))>-.99f)continue;
                        var candidate=item.transform.TransformPoint(other.connectionPoints[b])-rotation*entry.connectionPoints[a];
                        if(Mathf.Abs(Vector3.Dot(candidate-fallback,plot.Grid.up))>.08f)continue;
                        float distance=(candidate-pointer).sqrMagnitude;
                        if(distance>=best || !BuildPlacement.FitsPlot(entry,plot,candidate,rotation))continue;
                        best=distance;result=candidate;
                    }
            }
            return result;
        }
    }
}
