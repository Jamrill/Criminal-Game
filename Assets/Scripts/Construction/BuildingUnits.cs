using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace JuegoCriminal.Construction
{
    [DisallowMultipleComponent,RequireComponent(typeof(BuildPlot))]
    public sealed class BuildingUnits : MonoBehaviour
    {
        public sealed class Unit
        {
            public PropertyEntrance entrance;
            public readonly List<RoomConstruction.Room> rooms=new();
            bool geometryValid;
            // Room rebuilding is incremental. A sold/replaced entrance can go
            // away before the next room snapshot is published: fail closed.
            public bool valid { get=>geometryValid && entrance && entrance.IsPlaced; set=>geometryValid=value; }
            public int Id=>entrance?entrance.unitId:0;
            public RoomUse Missing=>RoomUseAnalysis.MissingHousingUses(rooms);
            public bool Contains(Vector3 world)
            {
                if(!valid || !entrance.Plot)return false;
                var p=entrance.Plot.Grid.InverseTransformPoint(world);
                return valid&&rooms.Any(r=>p.y>=r.floor-.1f&&p.y<r.ceiling-.1f&&r.shape.Contains(new Vector2(p.x,p.z)));
            }
        }
        public readonly List<Unit> units=new();
        public BuildPlot Plot=>GetComponent<BuildPlot>();
        public void Refresh(IReadOnlyList<RoomConstruction.Room> rooms)
        {
            units.Clear();var plot=Plot;
            var allEntrances=FindObjectsByType<PropertyEntrance>(FindObjectsSortMode.None).Where(e=>e.IsPlaced).ToArray();
            var entrances=allEntrances.Where(e=>e.Plot==plot).ToArray();
            var identityCounts=allEntrances.GroupBy(e=>e.unitId).ToDictionary(g=>g.Key,g=>g.Count());
            var plotIds=new HashSet<int>(BuildPlot.Active.Where(p=>p).Select(p=>p.propertyId));
            var links=rooms.ToDictionary(r=>r.key,r=>new HashSet<string>());
            RoomConstruction.Room At(Vector3 world)
            {
                var p=plot.Grid.InverseTransformPoint(world);
                return rooms.FirstOrDefault(r=>r.shape!=null&&p.y>=r.floor-.15f&&p.y<r.ceiling-.15f&&r.shape.Contains(new Vector2(p.x,p.z)));
            }
            foreach(var item in GetComponentsInChildren<PlacedBuildObject>())
            {
                var entry=plot.catalog?plot.catalog.Find(item.definitionId):null;
                if(item.GetComponentInParent<BuildPlot>()!=plot||item.deleted||entry==null||entry.mount!=BuildMount.Doorway||
                    (item.TryGetComponent<PropertyEntrance>(out var main)&&main.isActiveAndEnabled))continue;
                var center=item.transform.TransformPoint(entry.bounds.center);
                var normal=item.transform.TransformDirection(entry.bounds.size.x<entry.bounds.size.z?Vector3.right:Vector3.forward);
                var a=At(center+normal*.6f);var b=At(center-normal*.6f);
                if(a==null||b==null||a==b)continue;
                links[a.key].Add(b.key);links[b.key].Add(a.key);
            }
            foreach(var entrance in entrances)
            {
                var unit=new Unit{entrance=entrance};units.Add(unit);
                var first=At(entrance.InteriorWorld);
                if(first==null||entrance.unitId<1||plotIds.Contains(entrance.unitId)||identityCounts[entrance.unitId]!=1)continue;
                var visited=new HashSet<string>();var queue=new Queue<string>();queue.Enqueue(first.key);
                while(queue.Count>0)
                {
                    var key=queue.Dequeue();if(!visited.Add(key))continue;
                    unit.rooms.Add(rooms.First(r=>r.key==key));
                    foreach(var next in links[key])queue.Enqueue(next);
                }
                // An alternate internal door must not bypass the entrance and
                // silently turn the shared hall into part of this home.
                var outside=At(entrance.ExteriorWorld);
                unit.valid=outside==null||!visited.Contains(outside.key);
            }
            // Ambiguous entrances must never grant access to overlapping homes.
            foreach(var unit in units)
                if(units.Any(other=>other!=unit&&other.rooms.Any(r=>unit.rooms.Contains(r))))unit.valid=false;
            ShopEmployee.Reconcile(this);
        }
        public Unit At(Vector3 world)=>units.FirstOrDefault(u=>u.Contains(world));
    }
}
