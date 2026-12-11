#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;
using JuegoCriminal.Player;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad] public static class BuildingSalePlayValidation
{
    const string Key="BuildingSalePlayValidation";
    static int phase,frame,geometry,revision;
    static double deadline,next;
    static BuildPlot plot;static PlayerContext actor;static SaveService save;
    static readonly List<float> frames=new();
    static BuildingSalePlayValidation(){if(SessionState.GetBool(Key,false))Hook();}
    static void Hook(){EditorApplication.update-=Tick;EditorApplication.update+=Tick;EditorApplication.playModeStateChanged-=State;EditorApplication.playModeStateChanged+=State;}
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        new GameObject("Isolated sale test - no saves").AddComponent<StandalonePreviewScene>();
        SessionState.SetBool(Key,true);SessionState.SetInt(Key+".result",1);Hook();EditorApplication.EnterPlaymode();
    }
    static void State(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode){deadline=EditorApplication.timeSinceStartup+120;next=EditorApplication.timeSinceStartup+3;phase=0;}
        if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key,false))
        {SessionState.SetBool(Key,false);EditorApplication.Exit(SessionState.GetInt(Key+".result",1));}
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);Debug.Log("SALE_PLAY_PASS "+message);}
    static void Tick()
    {
        if(!EditorApplication.isPlaying||EditorApplication.isCompiling||phase==99)return;
        if(deadline==0){deadline=EditorApplication.timeSinceStartup+120;next=EditorApplication.timeSinceStartup+3;}
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException();
            if(EditorApplication.timeSinceStartup<next||frame==Time.frameCount)return;
            frame=Time.frameCount;
            if(phase==0)
            {
                save=Bootstrapper.Instance.SaveService;
                Check(!save.HasCurrentGame&&DevelopmentPropertyTools.Grant(save,new[]{1})==0,"Ownership tool refuses to invent an unloaded game");
                save.SetCurrent(new SaveData{slotId=1,players=new[]{new PlayerSaveData{playerId="host",money=5000000}}});
                actor=new GameObject("Sale validation actor").AddComponent<PlayerContext>();actor.Initialize("host",true,Camera.main);
                plot=BuildPlot.Active.Single(p=>p&&p.propertyId==1);
                var ids=new[]{1}.Concat(plot.GetComponentsInChildren<PropertyEntrance>().Select(e=>e.unitId)).ToArray();
                int cash=actor.Economy.Money,bank=actor.Economy.BankMoney;
                Check(DevelopmentPropertyTools.Grant(save,ids)>0&&ids.All(id=>actor.Properties.IsOwned(id)),"Tool grants building and all units");
                Check(DevelopmentPropertyTools.Grant(save,ids)==0&&cash==actor.Economy.Money&&bank==actor.Economy.BankMoney,"Tool is idempotent and leaves cash/bank unchanged");
                next=EditorApplication.timeSinceStartup+3;phase=1;return;
            }
            if(phase==1||phase==3||phase==5)
            {
                string kind=phase==1?"furniture":phase==3?"wall":"floor";
                var item=plot.GetComponentsInChildren<PlacedBuildObject>().First(p=>!p.deleted&&
                    (kind=="wall"?p.GetComponent<WallTopology>()!=null:kind=="floor"?p.ProtectedFloor&&FloorEditing.CanRemove(p):!p.ProtectedFloor&&!p.GetComponent<WallTopology>()&&plot.catalog.Find(p.definitionId)?.category==BuildCategory.Furniture));
                geometry=WallTopology.Revision;
                var transaction=System.Diagnostics.Stopwatch.StartNew();
                Check(ConstructionEconomy.Sell(plot.catalog,item,actor.Economy),"Sell "+kind);
                Debug.Log($"SALE_CLICK_TIMING kind={kind} ms={transaction.Elapsed.TotalMilliseconds:F2}");
                if(kind=="furniture")Check(geometry==WallTopology.Revision,"Furniture sale does not invalidate wall topology");
                frames.Clear();revision=-1;phase++;next=0;return;
            }
            frames.Add(Time.unscaledDeltaTime*1000);
            if(revision<0)revision=RoomConstruction.Revision;
            // Include the sale frame and deferred rebuilding, not only steady state.
            // Automatic floor completion can legitimately invalidate topology here.
            if(frames.Count>30)CheckStable();else revision=RoomConstruction.Revision;
            if(frames.Count<90)return;
            var ordered=frames.OrderBy(v=>v).ToArray();Debug.Log($"SALE_PLAY_TIMING phase={phase} meanMs={frames.Average():F2} p95Ms={ordered[(int)(ordered.Length*.95)]:F2} maxMs={ordered.Last():F2}");
            if(phase<6){phase++;return;}
            Check(!BuildDeletionLedger.Deleted(plot).GroupBy(r=>r.id).Any(g=>g.Count()>1),"Deleted identities remain unique");
            save.SetCurrent(new SaveData{slotId=1,gameMode="Coop",players=new[]{new PlayerSaveData{playerId="host"},new PlayerSaveData{playerId="friend"}}});
            Check(DevelopmentPropertyTools.Grant(save,new[]{1})>0&&save.IsPropertyOwned(1,"host")&&save.IsPropertyOwned(1,"friend"),"Coop ownership tool grants the shared organization");
            Debug.Log("BUILDING_SALE_PLAY_OK");SessionState.SetInt(Key+".result",0);phase=99;EditorApplication.ExitPlaymode();
        }
        catch(Exception e){Debug.LogException(e);phase=99;EditorApplication.ExitPlaymode();}
    }
    static void CheckStable(){if(RoomConstruction.Revision!=revision)throw new Exception("Sale triggers recurring room invalidation while stationary");}
}
#endif
