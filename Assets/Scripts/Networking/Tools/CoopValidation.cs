#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using JuegoCriminal.Networking;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using JuegoCriminal.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class CoopValidation
{
    static void Check(bool value,string name){if(!value)throw new Exception(name);Debug.Log("COOP_PASS: "+name);}
    public static void Upgrade()
    {
        Replication();Authority();Transport();CoopInventoryValidation.Run();
        var settings=new UnityEditor.Build.Player.ScriptCompilationSettings
        {target=BuildTarget.StandaloneWindows64,group=BuildTargetGroup.Standalone};
        Directory.CreateDirectory("Library/CoopValidationCompilation");
        var compilation=UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings,"Library/CoopValidationCompilation");
        try{Check(compilation.assemblies!=null&&compilation.assemblies.Count>0,"Windows player scripts compile");}
        finally{compilation.typeDB?.Dispose();}
        Debug.Log("COOP_UPGRADE_OK");
    }
    static void Replication()
    {
        var save=new SaveData{slotId=1,worldId="test-world",hostSteamId="host",gameMode="Coop",
            players=new[]{new PlayerSaveData{playerId="host"},new PlayerSaveData{playerId="guest"}},
            bankAccounts=new[]{new BankAccountData{accountId="shared",balance=100}},
            buildings=Enumerable.Range(0,5000).Select(i=>new BuildRecord{id="piece"+i,definitionId="wall",sceneName="world",propertyId=1,position=new Vector3(i*4,0,0),finish=-1}).ToArray()};
        var sender=new CoopStateSync.Sender();var receiver=new CoopStateSync.Receiver();
        var frame=CoopStateSync.Capture(save,false);var full=sender.Next(frame);
        int fullBytes=System.Text.Encoding.UTF8.GetByteCount(JsonUtility.ToJson(full));
        SaveData client=null;BuildRecord[] changes=null;
        Check(full.full&&receiver.Apply(full,null,out client,out changes,out _)&&changes.Length==5000,"First update restores a complete world");
        var unchanged=client.buildings[99];
        bool idle=true;
        for(int i=0;i<100;i++)
        {save.propertyMarketHours=i*.01;var next=CoopStateSync.Capture(save,false,frame,false);idle&=ReferenceEquals(next.buildings,frame.buildings)&&sender.Next(next)==null;frame=next;}
        Check(idle,"100 idle ticks reuse buildings and send no state despite market clock advancing within a day");
        save.buildings[42].finish=1;
        frame=CoopStateSync.Capture(save,true,frame,true);var delta=sender.Next(frame);
        int deltaBytes=System.Text.Encoding.UTF8.GetByteCount(JsonUtility.ToJson(delta));
        Check(!delta.full&&delta.buildings.Length==1&&delta.buildings[0].id=="piece42"&&string.IsNullOrEmpty(delta.state),"Paint sends one record, not full SaveData");
        Check(deltaBytes<fullBytes/100,"One-piece delta is less than one percent of 5000-piece full state");
        var assembler=new CoopSnapshotAssembler();string wire=null;
        foreach(var chunk in CoopSnapshotAssembler.Split(JsonUtility.ToJson(delta)))if(assembler.Add(chunk,out var complete))wire=complete;
        Check(receiver.Apply(JsonUtility.FromJson<CoopStatePacket>(wire),client,out client,out changes,out _)&&changes.Length==1&&client.buildings.Single(r=>r.id=="piece42").finish==1,"Compressed delta round trip applies paint");
        Check(ReferenceEquals(unchanged,client.buildings.Single(r=>r.id=="piece99")),"Unchanged records are not reparsed or rebuilt");
        Check(!receiver.Apply(delta,client,out _,out _,out bool staleNeedsFull)&&!staleNeedsFull,"Duplicate revision is ignored");
        save.players[1].money=700;save.bankAccounts[0].balance=400;
        frame=CoopStateSync.Capture(save,true,frame,false);delta=sender.Next(frame);
        Check(delta.buildings.Length==0&&!string.IsNullOrEmpty(delta.state)&&string.IsNullOrEmpty(delta.printers),"Money changes send metadata only");
        Check(receiver.Apply(delta,client,out client,out changes,out _)&&client.players[1].money==700&&client.players[0].money==1000&&client.bankAccounts[0].balance==400&&changes.Length==0,"Shared bank and individual cash remain correct");
        save.printers=new[]{new PrinterSaveState{persistenceId="printer",elapsedSeconds=1}};
        frame=CoopStateSync.Capture(save,true,frame,false);delta=sender.Next(frame);
        Check(string.IsNullOrEmpty(delta.state)&&delta.buildings.Length==0&&!string.IsNullOrEmpty(delta.printers),"Printer progress does not resend players or buildings");
        Check(receiver.Apply(delta,client,out client,out _,out _)&&client.printers.Length==1,"Printer update applies");
        save.buildings[42].deleted=true;frame=CoopStateSync.Capture(save,true,frame,true);delta=sender.Next(frame);
        Check(receiver.Apply(delta,client,out client,out changes,out _)&&changes.Single().deleted,"Demolition propagates a tombstone");
        save.buildings=save.buildings.Where(r=>r.id!="piece43").ToArray();frame=CoopStateSync.Capture(save,true,frame,true);delta=sender.Next(frame);
        Check(receiver.Apply(delta,client,out client,out changes,out _)&&changes.Single().id=="piece43"&&changes.Single().deleted,"Removed identities cannot leave ghost objects");
        save.players[1].money=600;frame=CoopStateSync.Capture(save,true,frame,false);sender.Next(frame); // Deliberately lose one update.
        save.players[1].money=500;frame=CoopStateSync.Capture(save,true,frame,false);delta=sender.Next(frame);
        Check(!receiver.Apply(delta,client,out _,out _,out bool needsFull)&&needsFull&&client.players[1].money==700,"Revision gap requests resync without applying partial state");
        full=sender.Next(frame,true);
        Check(receiver.Apply(full,client,out client,out _,out _)&&client.players[1].money==500,"Forced full state recovers a revision gap");
        var newcomer=new CoopStateSync.Receiver();var secondSender=new CoopStateSync.Sender();
        Check(newcomer.Apply(secondSender.Next(frame),null,out var joined,out _,out _)&&joined.buildings.Single(r=>r.id=="piece42").deleted,"Late join includes prior demolition");
        save.propertyMarketHours=24;frame=CoopStateSync.Capture(save,true,frame,false);delta=sender.Next(frame);
        Check(receiver.Apply(delta,client,out client,out _,out _)&&client.propertyMarketHours==24,"Daily market availability follows the host day");
        Directory.CreateDirectory("Documentation");
        File.WriteAllText("Documentation/CoopReplicationMetrics.txt",$"Synthetic fixture: 5000 construction records\nFull state JSON UTF-8 bytes: {fullBytes}\nOne paint delta JSON UTF-8 bytes: {deltaBytes}\nIdle updates: 100, state packets: 0\nNo real Steam latency/FPS measurement.\n");
        Debug.Log($"COOP_REPLICATION_BYTES full={fullBytes} delta={deltaBytes}");
    }
    static void Authority()
    {
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var catalog=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset"));catalog.developmentFreeConstruction=false;
        var root=new GameObject("Isolated coop authority services");var save=root.AddComponent<SaveService>();
        save.SetCurrent(new SaveData{slotId=1,gameMode="Coop",players=new[]{new PlayerSaveData{playerId="host"},new PlayerSaveData{playerId="guest",money=10000}}});
        var actor=new GameObject("Authenticated guest").AddComponent<PlayerContext>();actor.Initialize("guest",false,null);
        var plot=new GameObject("Authority plot").AddComponent<BuildPlot>();plot.propertyId=997;plot.catalog=catalog;plot.buildable=true;plot.Volume.isTrigger=true;plot.Volume.size=new Vector3(80,60,80);
        BuildPlot.Active.Add(plot);
        var wall=catalog.entries.First(e=>e.prefab&&e.prefab.name=="Wall_complete");
        var opening=catalog.entries.First(e=>e.prefab&&e.IsOpening&&!e.hiddenInMenu);
        PlacedBuildObject Spawn(string id,BuildEntry entry,Vector3 position)=>ConstructionPersistence.Spawn(catalog,new BuildRecord{id=id,definitionId=entry.id,propertyId=997,position=position,scale=entry.prefab.transform.localScale,sceneName=scene.name,finish=-1},true,scene);
        bool Execute(CoopBuildCommand command)=>CoopWorldCommands.Execute(JsonUtility.ToJson(command),actor);
        var item=Spawn("paint-target",wall,Vector3.zero);int finish=Array.FindIndex(catalog.finishes,m=>m);
        int balance=actor.Economy.Money;
        Check(!Execute(new(){operation="paint",plot=997,target=item.persistentId,finish=finish})&&item.finish==-1,"Unowned paint rejected");
        Check(save.TryAddOwnedProperty(997,"guest"),"Fixture organization owns plot");
        Check(Execute(new(){operation="paint",plot=997,target=item.persistentId,finish=finish})&&item.finish==finish,"Host applies authorized paint");
        long revision=BuildDeletionLedger.Revision;
        Check(Execute(new(){operation="paint",plot=997,target=item.persistentId,finish=finish})&&BuildDeletionLedger.Revision==revision,"Repeated paint is idempotent");
        var persistence=root.AddComponent<ConstructionPersistence>();persistence.catalog=catalog;
        persistence.RestoreScene(new SaveData{buildings=new[]{item.Capture()}},scene);
        var painted=item.Capture();painted.finish=Array.FindLastIndex(catalog.finishes,m=>m);
        int roomRevision=RoomConstruction.Revision;var identity=item.GetInstanceID();
        persistence.RestoreScene(new SaveData{buildings=new[]{painted}},scene);
        Check(item&&item.GetInstanceID()==identity&&item.finish==painted.finish&&RoomConstruction.Revision==roomRevision,"Applying paint delta keeps geometry and room graph untouched");
        Check(!Execute(new(){operation="paint",plot=997,target=item.persistentId,finish=99999})&&!Execute(new(){operation="paint",plot=997,target="missing",finish=finish}),"Invalid finish and missing target rejected");
        var units=plot.gameObject.AddComponent<BuildingUnits>();units.units.Add(new BuildingUnits.Unit{valid=false});
        Check(!Execute(new(){operation="paint",plot=997,target=item.persistentId,finish=finish})&&!Execute(new(){operation="replace",plot=997,target=item.persistentId,definition=opening.id}),"Unresolved unit ownership fails closed for paint and replacement");
        UnityEngine.Object.DestroyImmediate(units);
        var collector=root.AddComponent<WorldSaveService>();save.Current.buildings=new[]{item.Capture()};var savedBuildings=save.Current.buildings;
        collector.CaptureForReplication(save,false);
        Check(ReferenceEquals(savedBuildings,save.Current.buildings),"Routine replication does not recapture unchanged buildings");
        collector.CaptureForReplication(save,true);
        Check(!ReferenceEquals(savedBuildings,save.Current.buildings)&&save.Current.buildings.Single().finish==item.finish,"Dirty replication captures authoritative construction");
        actor.transform.position=Vector3.one*1000;
        Check(!Execute(new(){operation="replace",plot=997,target=item.persistentId,definition=opening.id}),"Replacement from outside plot rejected");actor.transform.position=Vector3.zero;
        Check(!Execute(new(){operation="replace",plot=997,target=item.persistentId,definition="invalid"}),"Unknown replacement rejected");
        var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.transform.position=item.transform.TransformPoint(wall.bounds.center);blocker.transform.localScale=wall.bounds.size+Vector3.one;
        Physics.SyncTransforms();
        Check(!Execute(new(){operation="replace",plot=997,target=item.persistentId,definition=opening.id})&&item&&!item.deleted&&actor.Economy.Money==balance,"Occupied replacement preserves object and cash");
        UnityEngine.Object.DestroyImmediate(blocker);Physics.SyncTransforms();
        Check(Execute(new(){operation="replace",plot=997,target=item.persistentId,definition=opening.id}),"Valid host replacement succeeds");
        Check(actor.Economy.Money==balance-(catalog.Cost(opening)-catalog.Cost(wall)),"Replacement charges host catalogue difference exactly once");
        Check(!Execute(new(){operation="replace",plot=997,target="paint-target",definition=opening.id}),"Stale replaced identity cannot be sold or converted again");
        var floating=Spawn("unsupported",wall,new Vector3(12,3,12));
        Check(!Execute(new(){operation="replace",plot=997,target=floating.persistentId,definition=opening.id})&&floating&&!floating.deleted,"Unsupported replacement rejected");
        var a=new BuildRecord{definitionId=wall.id,propertyId=997,position=new Vector3(-12,0,-12),scale=wall.prefab.transform.localScale,finish=-1};
        Check(!Execute(new(){operation="wallplan",plot=997,records=new[]{a,a}}),"Overlapping replacement records rejected");
        a.hasFloorPatch=true;Check(!Execute(new(){operation="build",plot=997,records=new[]{a}}),"Guest cannot inject patch metadata");
        Check(!CoopWorldCommands.Execute("{broken",actor),"Malformed command is rejected without mutation");
        UnityEngine.Object.DestroyImmediate(catalog);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        Debug.Log("COOP_AUTHORITY_OK");
    }
    public static void Run()
    {
        Transport();CoopInventoryValidation.Run();PropertyMarketValidation.Run();
        Debug.Log("COOP_VALIDATION_OK");
    }
    static void Transport()
    {
        foreach(ulong id in new[]{1UL,109775241000000000UL,ulong.MaxValue})
            Check(SteamCoopSession.DecodeCode(SteamCoopSession.EncodeCode(id),out var roundTrip)&&roundTrip==id,"Lobby code round trip "+id);
        Check(!SteamCoopSession.DecodeCode("invalid",out _)&&!SteamCoopSession.DecodeCode("CG-0000000000000000",out _),"Invalid and zero lobby codes rejected");
        string source=string.Join("",Enumerable.Range(0,15000).Select(_=>Guid.NewGuid().ToString("N")))+"áéíóú 世界";
        var chunks=CoopSnapshotAssembler.Split(source).ToArray();Check(chunks.Length>1,"Large world is split into bounded packets");
        var assembler=new CoopSnapshotAssembler();string restored=null;
        Check(!assembler.Add(chunks[0],out _)&&!assembler.Add(chunks[0],out _),"Duplicate chunk does not complete transfer");
        foreach(var chunk in chunks.Skip(1).Reverse())if(assembler.Add(chunk,out var json))restored=json;
        Check(source==restored,"Out-of-order compressed world round trip preserves UTF-8");
        bool rejected=false;try{assembler.Add(new CoopSnapshotChunk{transfer=new string('a',32),count=int.MaxValue,index=0,data=""},out _);}catch(InvalidDataException){rejected=true;}
        Check(rejected,"Oversized transfer rejected before allocation");
    }
}
#endif
