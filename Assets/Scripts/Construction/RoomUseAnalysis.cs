using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.Construction
{
    [Flags]
    public enum RoomUse { None=0, Bathroom=1, Bedroom=2, Living=4, Dining=8, Kitchen=16, Shop=32, Indeterminate=64, Storage=128, Business=256 }

    public static class RoomUseAnalysis
    {
        public const RoomUse HousingRequirements=RoomUse.Bathroom|RoomUse.Bedroom|RoomUse.Living|RoomUse.Dining|RoomUse.Kitchen;
        public static RoomUse MissingHousingUses(IEnumerable<RoomConstruction.Room> rooms)
        {
            var available=RoomUse.None;
            foreach(var room in rooms)if(room.floorComplete && room.ceilingComplete)available|=room.type;
            return HousingRequirements & ~available;
        }
        static readonly RoomUse[] uses={RoomUse.Bathroom,RoomUse.Bedroom,RoomUse.Living,RoomUse.Dining,RoomUse.Kitchen,RoomUse.Shop,RoomUse.Storage,RoomUse.Business};
        public static string StatusLabel(RoomUse use)=>use switch {
            RoomUse.None=>T("Empty room","Habitación vacía"),
            RoomUse.Indeterminate=>T("Indeterminate room","Habitación indeterminada"),
            RoomUse.Storage=>T("Storage room","Almacén"),RoomUse.Business=>T("Business","Negocio"),
            RoomUse.Shop=>T("Shop","Tienda"),
            _=>Label(use).Replace(" / "," ")};
        public static string Label(RoomUse use)=>use==RoomUse.Indeterminate?T("Indeterminate room","Habitación indeterminada"):string.Join(" / ",uses.Where(u=>(use&u)!=0).Select(u=>u switch {
            RoomUse.Bathroom=>T("Bathroom","Baño"),RoomUse.Bedroom=>T("Bedroom","Dormitorio"),
            RoomUse.Living=>T("Living room","Salón"),RoomUse.Dining=>T("Dining room","Comedor"),
            RoomUse.Kitchen=>T("Kitchen","Cocina"),RoomUse.Storage=>T("Storage room","Almacén"),
            RoomUse.Business=>T("Business","Negocio"),_=>T("Shop","Comercio")}));

        // Shared living/dining/kitchen spaces may satisfy several uses. A more
        // prevalent private/commercial use wins instead of counting stray furniture.
        public static RoomUse Classify(IReadOnlyDictionary<RoomUse,int> scores)
        {
            int Score(RoomUse use)=>scores.TryGetValue(use,out var value)?Mathf.Max(0,value):0;
            var shared=RoomUse.None;int sharedWeight=0;
            foreach(var use in new[]{RoomUse.Living,RoomUse.Dining,RoomUse.Kitchen})
                if(Score(use)>0){shared|=use;sharedWeight+=Score(use);}
            var dominant=RoomUse.None;int weight=0;
            foreach(var use in new[]{RoomUse.Bathroom,RoomUse.Bedroom,RoomUse.Shop,RoomUse.Storage,RoomUse.Business})
                if(Score(use)>weight){dominant=use;weight=Score(use);}
            int total=uses.Sum(Score);
            if(total==0)return RoomUse.None;
            // Only compatible shared spaces combine. Require a clear majority
            // before ignoring furniture belonging to an incompatible room type.
            if(weight>0 && weight>=2*(total-weight))return dominant;
            if(sharedWeight>0 && sharedWeight>=2*(total-sharedWeight))return shared;
            return RoomUse.Indeterminate;
        }

        public static Dictionary<string,RoomUse> Analyze(BuildPlot plot,IReadOnlyList<RoomConstruction.Room> rooms)
        {
            var result=new Dictionary<string,RoomUse>();
            var scores=rooms.ToDictionary(r=>r.key,r=>new Dictionary<RoomUse,int>());
            if(!plot || !plot.catalog)return result;
            foreach(var item in plot.GetComponentsInChildren<PlacedBuildObject>())
            {
                if(item.deleted || item.GetComponentInParent<BuildPlot>()!=plot)continue;
                var entry=plot.catalog.Find(item.definitionId);
                if(entry==null || entry.roomUse==RoomUse.None)continue;
                var center=plot.Grid.InverseTransformPoint(entry.useAuthoredOrigin?item.transform.position+item.transform.rotation*entry.bounds.center:item.transform.TransformPoint(entry.bounds.center));
                // Authored origins remain the supporting storey even for raised
                // sinks and upper kitchen cabinets; their mesh bottom is not a floor.
                float bottom=plot.Grid.InverseTransformPoint(entry.useAuthoredOrigin?item.transform.position:item.transform.TransformPoint(new Vector3(entry.bounds.center.x,entry.bounds.min.y,entry.bounds.center.z))).y;
                var room=rooms.FirstOrDefault(r=>r.shape!=null && Mathf.Abs(r.floor-bottom)<.25f && r.shape.Contains(new Vector2(center.x,center.z)));
                if(room==null)continue;
                foreach(var use in uses)
                    if((entry.roomUse&use)!=0){scores[room.key].TryGetValue(use,out int old);scores[room.key][use]=old+Mathf.Max(1,entry.roomUseWeight);}
            }
            foreach(var room in rooms)result[room.key]=Classify(scores[room.key]);
            return result;
        }
    }
}
