using UnityEngine;
using System;
using System.Collections.Generic;
using JuegoCriminal.Core;
using JuegoCriminal.Services;

namespace JuegoCriminal.Construction
{
    [Serializable]
    public sealed class PropertyEntranceRecord
    {
        public int unitId;
        public string unitName;
        public PropertyCategory category;
        public Vector3 interiorPoint;
    }
    // The main entrance is an explicit boundary; ordinary internal doors remain
    // traversable when grouping the rooms of a unit.
    [DisallowMultipleComponent]
    public sealed class PropertyEntrance : MonoBehaviour
    {
        [Min(1)] public int unitId;
        public string unitName;
        public PropertyCategory category;
        [Tooltip("Point inside the unit, relative to this door's imported origin.")]
        public Vector3 interiorPoint=new Vector3(0,0,1);
        public Vector3 InteriorWorld=>transform.TransformPoint(interiorPoint);
        public Vector3 ExteriorWorld
        {
            get
            {
                var plot=Plot;var marker=GetComponent<PlacedBuildObject>();
                var entry=plot&&plot.catalog&&marker?plot.catalog.Find(marker.definitionId):null;
                var point=interiorPoint;
                if(entry!=null)
                {
                    // Reflect around the authored door plane, not the Blender
                    // origin, which can be at the edge of the wall module.
                    if(entry.bounds.size.x<entry.bounds.size.z)point.x=2*entry.bounds.center.x-point.x;
                    else point.z=2*entry.bounds.center.z-point.z;
                }
                else {point.x=-point.x;point.z=-point.z;}
                return transform.TransformPoint(point);
            }
        }
        public BuildPlot Plot=>GetComponentInParent<BuildPlot>();
        public bool IsPlaced=>isActiveAndEnabled&&TryGetComponent<PlacedBuildObject>(out var marker)&&!marker.deleted&&
            !string.IsNullOrEmpty(marker.persistentId)&&Plot&&marker.propertyId==Plot.propertyId;
        public PropertyEntranceRecord Capture()=>new(){unitId=unitId,unitName=unitName,category=category,interiorPoint=interiorPoint};
        public void Restore(PropertyEntranceRecord record)
        {
            unitId=record.unitId;unitName=record.unitName;category=record.category;interiorPoint=record.interiorPoint;
            EnsureIdentity();Register();
        }
        void OnEnable()=>Register();
        void Start(){EnsureIdentity();Register();}
        void OnDisable()=>RoomConstruction.MarkDirty();
        void OnValidate()=>RoomConstruction.MarkDirty();
        void Register()
        {
            if(!IsPlaced)return;
            var plot=Plot;
            if(plot&&!plot.GetComponent<BuildingUnits>())plot.gameObject.AddComponent<BuildingUnits>();
            RoomConstruction.MarkDirty();
        }
        public void EnsureIdentity()
        {
            if(unitId>0)return;
            var marker=GetComponent<PlacedBuildObject>();
            if(!Plot||!marker||marker.deleted||string.IsNullOrEmpty(marker.persistentId))return;
            var app=Bootstrapper.Instance;
            if(!app||!app.SaveService||!app.SaveService.HasCurrentGame)return;
            unitId=AllocateIdentity(app.SaveService.Current);
        }
        public static int AllocateIdentity(SaveData save)
        {
            if(save==null)throw new ArgumentNullException(nameof(save));
            var used=new HashSet<int>();
            foreach(var plot in FindObjectsByType<BuildPlot>(FindObjectsInactive.Include,FindObjectsSortMode.None))used.Add(plot.propertyId);
            foreach(var entrance in FindObjectsByType<PropertyEntrance>(FindObjectsInactive.Include,FindObjectsSortMode.None))used.Add(entrance.unitId);
            foreach(var record in save.buildings??Array.Empty<BuildRecord>())
                if(record!=null){used.Add(record.propertyId);if(record.entrance!=null)used.Add(record.entrance.unitId);}
            foreach(var id in save.ownedProperties??Array.Empty<int>())used.Add(id);
            foreach(var id in save.organization?.ownedProperties??Array.Empty<int>())used.Add(id);
            foreach(var player in save.players??Array.Empty<PlayerSaveData>())
                if(player!=null)foreach(var id in player.ownedProperties??Array.Empty<int>())used.Add(id);
            int candidate=Math.Max(1000000,save.nextPropertyUnitId);
            while(used.Contains(candidate)&&candidate<int.MaxValue)candidate++;
            if(candidate==int.MaxValue)throw new InvalidOperationException("Property identity range exhausted.");
            save.nextPropertyUnitId=candidate+1;
            return candidate;
        }
    }
}
