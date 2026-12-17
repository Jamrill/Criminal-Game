using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEngine;

namespace JuegoCriminal.Networking
{
    [Serializable] public sealed class CoopStatePacket
    {
        public long revision,baseRevision;
        public string worldId,hostSteamId,state,printers;
        public bool full,started;
        public BuildRecord[] buildings;
    }

    // Transport-independent replication. Pose messages remain separate. Only
    // joining/recovering peers receive SaveData; normal updates carry changed
    // sections and changed building identities, including demolition tombstones.
    public static class CoopStateSync
    {
        [Serializable] sealed class SharedState
        {
            public string worldId,hostSteamId,lastScene;
            public PlayerSaveData[] players;
            public OrganizationSaveData organization;
            public BankAccountData[] bankAccounts;
            public int nextPropertyUnitId;
            public double propertyMarketHours;
            public PropertyOffer[] propertyOffers;
        }
        [Serializable] sealed class Printers { public PrinterSaveState[] printers; }
        public sealed class Frame
        {
            internal string state,printers;
            internal Dictionary<string,string> buildings;
            internal SaveData source;
            internal bool started;
            string fullState;
            internal string FullState=>fullState??=JsonUtility.ToJson(source);
        }
        public static Frame Capture(SaveData save,bool started,Frame previous=null,bool buildingsChanged=true)
        {
            var frame=new Frame{source=save,started=started,
                state=JsonUtility.ToJson(new SharedState{worldId=save.worldId,hostSteamId=save.hostSteamId,lastScene=save.lastScene,
                    players=save.players,organization=save.organization,bankAccounts=save.bankAccounts,
                    // Listings use whole days, not the continuously advancing
                    // clock. Idle worlds need no state packet every second.
                    nextPropertyUnitId=save.nextPropertyUnitId,propertyMarketHours=Math.Floor(Math.Max(0,save.propertyMarketHours)/24)*24,propertyOffers=save.propertyOffers}),
                printers=JsonUtility.ToJson(new Printers{printers=save.printers})};
            if(previous!=null&&!buildingsChanged)frame.buildings=previous.buildings;
            else
            {
                frame.buildings=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var record in save.buildings??Array.Empty<BuildRecord>())
                    if(record!=null&&!string.IsNullOrEmpty(record.id))frame.buildings.Add(record.id,JsonUtility.ToJson(record));
            }
            return frame;
        }
        public sealed class Sender
        {
            Frame previous;
            long revision;
            public CoopStatePacket Next(Frame frame,bool forceFull=false)
            {
                bool full=forceFull||previous==null;
                var changes=new List<BuildRecord>();
                if(!full&&!ReferenceEquals(previous.buildings,frame.buildings))
                {
                    foreach(var entry in frame.buildings)
                        if(!previous.buildings.TryGetValue(entry.Key,out var old)||old!=entry.Value)
                            changes.Add(JsonUtility.FromJson<BuildRecord>(entry.Value));
                    foreach(var entry in previous.buildings)
                        if(!frame.buildings.ContainsKey(entry.Key))
                        {var removed=JsonUtility.FromJson<BuildRecord>(entry.Value);removed.deleted=true;changes.Add(removed);}
                }
                bool stateChanged=full||previous.state!=frame.state;
                bool printersChanged=full||previous.printers!=frame.printers;
                if(!full&&!stateChanged&&!printersChanged&&changes.Count==0&&previous.started==frame.started)
                {previous=frame;return null;}
                var packet=new CoopStatePacket{worldId=frame.source.worldId,hostSteamId=frame.source.hostSteamId,
                    baseRevision=full?0:revision,revision=++revision,full=full,started=frame.started,
                    state=full?frame.FullState:stateChanged?frame.state:null,
                    printers=!full&&printersChanged?frame.printers:null,buildings=full?null:changes.ToArray()};
                previous=frame;return packet;
            }
        }
        public sealed class Receiver
        {
            public long Revision {get;private set;}
            readonly Dictionary<string,BuildRecord> buildings=new(StringComparer.Ordinal);
            public void Clear(){Revision=0;buildings.Clear();}
            public bool Apply(CoopStatePacket packet,SaveData current,out SaveData data,out BuildRecord[] changed,out bool needsFull)
            {
                data=current;changed=Array.Empty<BuildRecord>();needsFull=false;
                if(packet==null||packet.revision<=Revision)return false;
                if(!packet.full&&(current==null||packet.baseRevision!=Revision||Revision==0))
                {needsFull=true;return false;}
                if(packet.full)
                {
                    var replacement=JsonUtility.FromJson<SaveData>(packet.state);
                    if(replacement==null||replacement.gameMode!="Coop"||replacement.worldId!=packet.worldId||replacement.hostSteamId!=packet.hostSteamId)
                        throw new InvalidDataException("Invalid full cooperative state");
                    var next=(replacement.buildings??Array.Empty<BuildRecord>()).Where(r=>r!=null&&!string.IsNullOrEmpty(r.id)).ToDictionary(r=>r.id);
                    var changes=next.Values.Where(r=>!buildings.TryGetValue(r.id,out var old)||JsonUtility.ToJson(old)!=JsonUtility.ToJson(r)).ToList();
                    foreach(var old in buildings.Values.Where(r=>!next.ContainsKey(r.id)))
                    {var removed=JsonUtility.FromJson<BuildRecord>(JsonUtility.ToJson(old));removed.deleted=true;changes.Add(removed);next.Add(removed.id,removed);}
                    buildings.Clear();foreach(var pair in next)buildings.Add(pair.Key,pair.Value);
                    replacement.buildings=buildings.Values.ToArray();data=replacement;changed=changes.ToArray();
                }
                else
                {
                    if(packet.worldId!=current.worldId||packet.hostSteamId!=current.hostSteamId)throw new InvalidDataException("Delta belongs to another world");
                    if(!string.IsNullOrEmpty(packet.state))JsonUtility.FromJsonOverwrite(packet.state,current);
                    if(!string.IsNullOrEmpty(packet.printers))current.printers=JsonUtility.FromJson<Printers>(packet.printers).printers??Array.Empty<PrinterSaveState>();
                    changed=packet.buildings??Array.Empty<BuildRecord>();
                    foreach(var record in changed)
                    {
                        if(record==null||string.IsNullOrEmpty(record.id))throw new InvalidDataException("Invalid building identity");
                        buildings[record.id]=record;
                    }
                    if(changed.Length>0)current.buildings=buildings.Values.ToArray();
                }
                Revision=packet.revision;return true;
            }
        }
    }
}
