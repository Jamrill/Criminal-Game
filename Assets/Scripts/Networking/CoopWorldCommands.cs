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
        public string operation,target,definition;public int plot;
        public BuildRecord[] records;public string[] removed;
        public Vector3 first,last;
    }
    public static class CoopWorldCommands
    {
        public static bool Send(CoopBuildCommand command)=>SteamCoopSession.Instance.Request("construction",text:JsonUtility.ToJson(command));
        public static bool Execute(string json,PlayerContext actor)
        {
            if(!actor||json==null||json.Length>40000)return false;
            var command=JsonUtility.FromJson<CoopBuildCommand>(json);if(command==null)return false;
            var plot=BuildPlot.Active.SingleOrDefault(p=>p&&p.propertyId==command.plot);
            if(!plot||!plot.CanBuild(actor.Properties)||!plot.Contains(actor.transform.position))return false;
            var catalog=plot.catalog;var money=actor.Economy;
            if(!catalog || !money)return false;
            var existing=plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted).ToDictionary(p=>p.persistentId);
            PlacedBuildObject target=null;if(command.target!=null)existing.TryGetValue(command.target,out target);
            var records=command.records??Array.Empty<BuildRecord>();
            if(records.Length>128||(command.removed?.Length??0)>128)return false;
            foreach(var record in records)
            {
                var entry=record==null?null:catalog.Find(record.definitionId);
                if(entry?.prefab==null||record.propertyId!=plot.propertyId||record.deleted||record.hasPropertyEntrance||record.floorTriangles?.Length>0||!Finite(record.cellCenter)||
                    !Finite(record.position)||!Finite(record.scale)||!float.IsFinite(record.rotation.x)||!float.IsFinite(record.rotation.y)||!float.IsFinite(record.rotation.z)||!float.IsFinite(record.rotation.w)||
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
                case "walls":return ConstructionEconomy.BuildWalls(catalog,records,plot,money);
                case "sell":return target&&ConstructionEconomy.Sell(catalog,target,money);
                case "replace":return target&&ConstructionEconomy.Replace(catalog,target,catalog.Find(command.definition),money);
                case "floor":
                    var floor=catalog.Find(command.definition);
                    return floor!=null&&FloorEditing.IsFloor(floor)&&Finite(command.first)&&Finite(command.last)&&FloorConstruction.Build(FloorConstruction.Plan(floor,plot,command.first,command.last),catalog,money);
                case "wallplan":
                    var plan=new WallChangePlan{plot=plot};
                    foreach(var id in command.removed??Array.Empty<string>())
                    {if(!existing.TryGetValue(id,out var wall)||!wall.GetComponent<WallTopology>()||plan.removed.Contains(wall))return false;plan.removed.Add(wall);}
                    if(records.Any(r=>!catalog.Find(r.definitionId).prefab.GetComponent<WallTopology>()))return false;
                    plan.added.AddRange(records);return WallReconfiguration.Apply(plan,catalog,money,out _);
                default:return false;
            }
        }
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&p.sqrMagnitude<1e10f;
    }
}
