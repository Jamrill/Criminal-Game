using System.Linq;
using JuegoCriminal.Services;
using UnityEngine;

namespace JuegoCriminal.Construction
{
    public static class ConstructionPermissions
    {
        public static bool CanEdit(PlacedBuildObject item,PropertyService owner)=>item&&CanEdit(item.GetComponentInParent<BuildPlot>(),item.Capture(),owner);
        public static bool CanEdit(BuildPlot plot,BuildRecord record,PropertyService owner)
        {
            if(!plot||!owner||!plot.buildable||record==null||record.propertyId!=plot.propertyId)return false;
            var entry=plot.catalog?plot.catalog.Find(record.definitionId):null;if(entry?.prefab==null)return false;
            var building=plot.GetComponent<BuildingUnits>();
            var units=building?building.units.Where(u=>u.valid).ToArray():System.Array.Empty<BuildingUnits.Unit>();
            bool ownsBuilding=owner.IsOwned(plot.propertyId);
            if(ownsBuilding&&(!building||building.units.All(u=>owner.IsOwned(u.Id))))return true;
            if(entry.prefab.GetComponent<PropertyEntrance>()||record.hasPropertyEntrance)return false;
            if(building&&building.units.Any(u=>!u.valid))return false;
            // Updated model bounds are already expressed in placement units,
            // including the prefab's authored scale (e.g. the bed's 0.7 X).
            var matrix=Matrix4x4.TRS(record.position,record.rotation,entry.useAuthoredOrigin?Vector3.one:record.scale);
            var bounds=entry.bounds;
            // Sample throughout the footprint and across structural boundaries.
            bool structural=entry.prefab.GetComponent<WallTopology>()||entry.prefab.GetComponent<BuildFloorCoverage>()||StairConstruction.IsStairs(entry);
            float margin=structural ? .12f : 0;
            int nx=Mathf.Clamp(Mathf.CeilToInt(bounds.size.x),1,64),nz=Mathf.Clamp(Mathf.CeilToInt(bounds.size.z),1,64);
            BuildingUnits.Unit privateUnit=null;bool common=false;
            bool slab=entry.prefab.GetComponent<BuildFloorCoverage>();
            var heights=structural?new[]{bounds.min.y+(slab?-.2f:.2f),bounds.max.y+(slab?.2f:-.2f)}:new[]{bounds.min.y+.2f};
            foreach(float height in heights)for(int x=0;x<=nx;x++)for(int z=0;z<=nz;z++)
            {
                var point=matrix.MultiplyPoint3x4(new Vector3(Mathf.Lerp(bounds.min.x-margin,bounds.max.x+margin,(float)x/nx),
                    height,Mathf.Lerp(bounds.min.z-margin,bounds.max.z+margin,(float)z/nz)));
                var unit=units.FirstOrDefault(u=>u.Contains(point));
                if(unit==null){common=true;if(!ownsBuilding)return false;}
                else
                {
                    if(!owner.IsOwned(unit.Id))return false;
                    if(privateUnit!=null&&privateUnit!=unit&&!ownsBuilding)return false;
                    privateUnit=unit;
                }
            }
            return ownsBuilding||(!common&&privateUnit!=null);
        }
    }
}
