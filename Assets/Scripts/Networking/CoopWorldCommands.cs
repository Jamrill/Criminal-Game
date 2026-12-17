using System;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Player;
using JuegoCriminal.Services;
using UnityEngine;
namespace JuegoCriminal.Networking
{
    [Serializable] public sealed class CoopBuildCommand
    {
        public string operation,target,definition;public int plot,finish=-1;
        public BuildRecord[] records;public string[] removed;
        public Vector3 first,last;
    }
    public static class CoopWorldCommands
    {
        public static bool Send(CoopBuildCommand command)=>SteamCoopSession.Instance && SteamCoopSession.Instance.Request("construction",text:JsonUtility.ToJson(command));
        public static bool Execute(string json,PlayerContext actor)
        {
            if(!actor||json==null||json.Length>40000)return false;
            try{return ExecuteValidated(json,actor);}
            catch(ArgumentException){return false;}
            catch(InvalidOperationException){return false;}
        }
        static bool ExecuteValidated(string json,PlayerContext actor)
        {
            var command=JsonUtility.FromJson<CoopBuildCommand>(json);if(command==null)return false;
            var plot=BuildPlot.Active.SingleOrDefault(p=>p&&p.propertyId==command.plot);
            if(!plot||!plot.CanBuild(actor.Properties)||!plot.Contains(actor.transform.position))return false;
            var catalog=plot.catalog;var money=actor.Economy;
            if(!catalog || !money)return false;
            var existing=plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted && p.GetComponentInParent<BuildPlot>()==plot && !string.IsNullOrEmpty(p.persistentId)).ToDictionary(p=>p.persistentId);
            PlacedBuildObject target=null;if(command.target!=null)existing.TryGetValue(command.target,out target);
            var records=command.records??Array.Empty<BuildRecord>();
            if(records.Length>128||(command.removed?.Length??0)>128)return false;
            foreach(var record in records)
            {
                var entry=record==null?null:catalog.Find(record.definitionId);
                if(entry?.prefab==null||record.propertyId!=plot.propertyId||record.deleted||record.hasPropertyEntrance||record.entrance!=null||record.hasFloorPatch||record.allowAutomaticRebuild||record.floorTriangles?.Length>0||!Finite(record.cellCenter)||
                    !Finite(record.position)||!Finite(record.scale)||!float.IsFinite(record.rotation.x)||!float.IsFinite(record.rotation.y)||!float.IsFinite(record.rotation.z)||!float.IsFinite(record.rotation.w)||
                    Mathf.Abs(Quaternion.Dot(record.rotation,record.rotation)-1f)>.001f || record.finish < -1 || record.finish>=catalog.finishes.Length ||
                    record.scale!=entry.prefab.transform.localScale||!BuildPlacement.FitsPlot(entry,plot,record.position,record.rotation))return false;
                record.id=Guid.NewGuid().ToString("N");record.sceneName=plot.gameObject.scene.name;
            }
            switch(command.operation)
            {
                case "build":
                    if(records.Length!=1)return false;
                    var buildEntry=catalog.Find(records[0].definitionId);
                    if(!StairConstruction.IsStairs(buildEntry)&&!buildEntry.prefab.GetComponent<WallTopology>()&&
                        !BuildPlacement.IsValid(buildEntry,plot,records[0].position,records[0].rotation,records[0].cellCenter))return false;
                    return ConstructionEconomy.Build(catalog,records[0],plot,money);
                case "walls":return !OverlappingWalls(records,catalog)&&ConstructionEconomy.BuildWalls(catalog,records,plot,money);
                case "sell":return records.Length==0&&target&&ConstructionEconomy.Sell(catalog,target,money);
                case "replace":return records.Length==0&&target&&ConstructionEconomy.Replace(catalog,target,catalog.Find(command.definition),money);
                case "paint":return records.Length==0 && target&&ConstructionEconomy.Paint(catalog,target,command.finish,money);
                case "floor":
                    var floor=catalog.Find(command.definition);
                    return floor!=null&&FloorEditing.IsFloor(floor)&&Finite(command.first)&&Finite(command.last)&&FloorConstruction.Build(FloorConstruction.Plan(floor,plot,command.first,command.last),catalog,money);
                case "wallplan":
                    if(records.Length==0&&(command.removed?.Length??0)==0)return false;
                    if(OverlappingWalls(records,catalog))return false;
                    var plan=new WallChangePlan{plot=plot};
                    foreach(var id in command.removed??Array.Empty<string>())
                    {if(!existing.TryGetValue(id,out var wall)||!wall.GetComponent<WallTopology>()||plan.removed.Contains(wall))return false;plan.removed.Add(wall);}
                    if(records.Any(r=>!catalog.Find(r.definitionId).prefab.GetComponent<WallTopology>()))return false;
                    plan.added.AddRange(records);return WallReconfiguration.Apply(plan,catalog,money,out _);
                default:return false;
            }
        }
        // Validate the batch against itself too, not only against the old world
        // whose replaced colliders are temporarily disabled during validation.
        static bool OverlappingWalls(BuildRecord[] records,BuildCatalog catalog)
        {
            var spans=new System.Collections.Generic.List<WallGeometry.Span>();
            foreach(var record in records)
            {
                var wall=catalog.Find(record.definitionId)?.prefab.GetComponent<WallTopology>();
                if(!wall)return true;
                foreach(var span in WallGeometry.At(wall,record.position,record.rotation,record.scale))
                {
                    var direction=(span.b-span.a).normalized;
                    foreach(var old in spans)
                    {
                        if(Mathf.Abs(Vector3.Dot(direction,(old.b-old.a).normalized))<.999f || Vector3.Cross(old.a-span.a,direction).magnitude>.01f)continue;
                        float a=Vector3.Dot(old.a-span.a,direction),b=Vector3.Dot(old.b-span.a,direction);
                        if(Mathf.Min(a,b)<span.Length-.01f && Mathf.Max(a,b)>.01f)return true;
                    }
                    spans.Add(span);
                }
            }
            return false;
        }
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&p.sqrMagnitude<1e10f;
    }
}
