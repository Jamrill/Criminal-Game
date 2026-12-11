using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using JuegoCriminal.Core;
using JuegoCriminal.Services;
using JuegoCriminal.Player;
using JuegoCriminal.Construction;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.Networking
{
    public sealed class SteamCoopSession : MonoBehaviour
    {
        public const uint DevelopmentAppId=480;
        const string GameTag="criminal-game-coop-v1";
        const string Protocol="1";
        public static SteamCoopSession Instance {get;private set;}
        public static bool IsGuest=>Instance&&Instance.Active&&!Instance.IsHost;
        public static SteamCoopSession Get()
        {
            if(Instance)return Instance;
            var root=Bootstrapper.Instance?Bootstrapper.Instance.gameObject:new GameObject("Coop services");
            return root.AddComponent<SteamCoopSession>();
        }
        public bool Active=>lobby.m_SteamID!=0;
        public bool IsHost=>Active&&owner==local;
        public bool InWorld {get;private set;}
        public bool Busy {get;private set;}
        public bool Initialized {get;private set;}
        public bool Hidden {get;set;}=true;
        public string Error {get;private set;}="";
        public string Code=>Active?EncodeCode(lobby.m_SteamID):"";
        public string DisplayCode=>Hidden?new string('*',Code.Length):Code;
        public string LocalName=>Initialized?SteamFriends.GetPersonaName():T("Player","Jugador");
        public bool CharacterReady=>Active&&SteamMatchmaking.GetLobbyMemberData(lobby,local,"ready")=="1";
        public bool CanResume=>PlayerPrefs.HasKey("Coop.LastWorld");
        public event Action Changed;
        CSteamID lobby,owner,local;
        double deadline;
        float nextSnapshot,nextPose,nextAvatars,lastHostMessage;
        readonly Dictionary<string,PlayerContext> actorsById=new();
        bool leaving,searching,quitting,returnToMenu;
        SaveService Save=>Bootstrapper.Instance.SaveService;
        Callback<LobbyCreated_t> created;
        Callback<LobbyEnter_t> entered;
        Callback<LobbyChatUpdate_t> members;
        Callback<LobbyDataUpdate_t> dataChanged;
        Callback<GameLobbyJoinRequested_t> invited;
        Callback<LobbyMatchList_t> results;
        Callback<SteamNetworkingMessagesSessionRequest_t> requests;
        readonly IntPtr[] messages=new IntPtr[32];
        readonly Dictionary<ulong,float> rates=new();
        readonly Dictionary<ulong,int> commands=new();
        int commandSequence;
        readonly CoopSnapshotAssembler assembler=new();
        readonly Queue<(CSteamID peer,byte[] bytes)> outgoing=new();
        readonly Dictionary<string,string> appliedBuildings=new();
        public static string EncodeCode(ulong id)=>"CG-"+id.ToString("X16");
        public static bool DecodeCode(string value,out ulong id)=>ulong.TryParse((value??"").Trim().Replace("CG-","",StringComparison.OrdinalIgnoreCase),System.Globalization.NumberStyles.HexNumber,null,out id)&&id!=0;
        void Awake(){Instance=this;DontDestroyOnLoad(gameObject);}
        public bool InitializeSteam()
        {
            if(Initialized)return true;
            try
            {
                System.Environment.SetEnvironmentVariable("SteamAppId",DevelopmentAppId.ToString());
                System.Environment.SetEnvironmentVariable("SteamGameId",DevelopmentAppId.ToString());
                if(SteamAPI.InitEx(out var detail)!=ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {Fail(T("Open Steam and sign in before playing co-op.","Abre Steam e inicia sesión antes de jugar en cooperativo."));Debug.LogWarning("Steam initialization: "+detail);return false;}
                Initialized=true;local=SteamUser.GetSteamID();
                created=Callback<LobbyCreated_t>.Create(OnCreated);
                entered=Callback<LobbyEnter_t>.Create(OnEntered);
                members=Callback<LobbyChatUpdate_t>.Create(OnMembers);
                dataChanged=Callback<LobbyDataUpdate_t>.Create(_=>Changed?.Invoke());
                invited=Callback<GameLobbyJoinRequested_t>.Create(e=>Join(EncodeCode(e.m_steamIDLobby.m_SteamID)));
                results=Callback<LobbyMatchList_t>.Create(OnResults);
                requests=Callback<SteamNetworkingMessagesSessionRequest_t>.Create(e=>
                {if(IsMember(e.m_identityRemote.GetSteamID()))SteamNetworkingMessages.AcceptSessionWithUser(ref e.m_identityRemote);});
                SteamNetworkingUtils.InitRelayNetworkAccess();return true;
            }
            catch(Exception e) when(e is DllNotFoundException||e is EntryPointNotFoundException||e is BadImageFormatException)
            {Fail(T("Steam native library is unavailable.","No se encuentra la biblioteca de Steam."));return false;}
        }
        public void HostNew(string name)
        {
            if(Busy||Active||!InitializeSteam())return;
            Save.SetLocalPlayer(SaveService.HostPlayerId);
            Save.SetCurrent(Save.CreateNewData(Save.GetFirstFreeSlotId(),string.IsNullOrWhiteSpace(name)?T("Co-op world","Mundo cooperativo"):name,"Coop"));
            HostLoaded();
        }
        public void HostLoaded()
        {
            if(Busy||Active||!InitializeSteam())return;
            if(Save.Current?.gameMode!="Coop")return;
            if(!string.IsNullOrEmpty(Save.Current.hostSteamId)&&Save.Current.hostSteamId!=local.ToString())
            {Fail(T("This world belongs to another Steam host.","Este mundo pertenece a otro anfitrión de Steam."));return;}
            Save.SetLocalPlayer(SaveService.HostPlayerId);Save.Current.hostSteamId=local.ToString();
            Begin();SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic,SaveData.MaxPlayers);
        }
        public void Join(string code)
        {
            if(Busy||Active||!InitializeSteam())return;
            if(!DecodeCode(code,out var id)){Fail(T("Invalid session code.","Código de sesión incorrecto."));return;}
            Begin();SteamMatchmaking.JoinLobby(new CSteamID(id));
        }
        public void ResumeLast()
        {
            if(Busy||Active||!InitializeSteam())return;
            if(!CanResume){Fail(T("No previous session.","No hay una partida anterior."));return;}
            Begin();searching=true;
            SteamMatchmaking.AddRequestLobbyListStringFilter("game",GameTag,ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter("world",PlayerPrefs.GetString("Coop.LastWorld"),ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListStringFilter("host",PlayerPrefs.GetString("Coop.LastHost"),ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.RequestLobbyList();
        }
        void OnResults(LobbyMatchList_t e)
        {
            if(!searching)return;searching=false;
            if(e.m_nLobbiesMatching==0){Fail(T("The host has not opened that world, or it is full.","El anfitrión no ha abierto ese mundo o está lleno."));return;}
            SteamMatchmaking.JoinLobby(SteamMatchmaking.GetLobbyByIndex(0));
        }
        void Begin(){Error="";Busy=true;deadline=Time.realtimeSinceStartupAsDouble+25;Changed?.Invoke();}
        void OnCreated(LobbyCreated_t e)
        {
            if(!Busy){if(e.m_eResult==EResult.k_EResultOK)SteamMatchmaking.LeaveLobby(new CSteamID(e.m_ulSteamIDLobby));return;}
            if(e.m_eResult!=EResult.k_EResultOK){Fail(T("Could not create lobby.","No se pudo crear el lobby."));return;}
            lobby=new CSteamID(e.m_ulSteamIDLobby);owner=local;
            SteamMatchmaking.SetLobbyData(lobby,"game",GameTag);SteamMatchmaking.SetLobbyData(lobby,"protocol",Protocol);
            SteamMatchmaking.SetLobbyData(lobby,"world",Save.Current.worldId);SteamMatchmaking.SetLobbyData(lobby,"host",local.ToString());
            SteamMatchmaking.SetLobbyData(lobby,"started","0");SteamMatchmaking.SetLobbyMemberLimit(lobby,SaveData.MaxPlayers);
            Busy=false;SteamMatchmaking.SetLobbyMemberData(lobby,"ready",Save.GetPlayerData().characterCreated?"1":"0");Changed?.Invoke();
        }
        void OnEntered(LobbyEnter_t e)
        {
            var joined=new CSteamID(e.m_ulSteamIDLobby);
            if(e.m_EChatRoomEnterResponse!=(uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {Fail(T("Could not join: lobby closed, full, or inaccessible.","No se pudo entrar: lobby cerrado, lleno o inaccesible."));return;}
            // Steam can deliver LobbyEnter before LobbyCreated for the creator.
            if(Busy&&SteamMatchmaking.GetLobbyOwner(joined)==local)return;
            if(Active&&lobby==joined&&IsHost)return;
            if(!Busy){SteamMatchmaking.LeaveLobby(joined);return;}
            if(SteamMatchmaking.GetLobbyData(joined,"game")!=GameTag||SteamMatchmaking.GetLobbyData(joined,"protocol")!=Protocol)
            {SteamMatchmaking.LeaveLobby(joined);Fail(T("Incompatible game or version.","Juego o versión incompatible."));return;}
            lobby=joined;owner=SteamMatchmaking.GetLobbyOwner(lobby);
            lastHostMessage=Time.realtimeSinceStartup;
            SteamMatchmaking.SetLobbyMemberData(lobby,"ready","0");Send(owner,new CoopMessage{kind="hello"});Changed?.Invoke();
        }
        public (string name,bool ready)[] Members()
        {
            if(!Active)return Array.Empty<(string,bool)>();
            return Enumerable.Range(0,SteamMatchmaking.GetNumLobbyMembers(lobby)).Select(i=>SteamMatchmaking.GetLobbyMemberByIndex(lobby,i))
                .Select(id=>(SteamFriends.GetFriendPersonaName(id),SteamMatchmaking.GetLobbyMemberData(lobby,id,"ready")=="1")).ToArray();
        }
        bool IsMember(CSteamID id)=>Active&&Enumerable.Range(0,Math.Min(4,SteamMatchmaking.GetNumLobbyMembers(lobby)))
            .Any(i=>SteamMatchmaking.GetLobbyMemberByIndex(lobby,i)==id);
        string PlayerId(CSteamID id)=>id==owner?SaveService.HostPlayerId:id.ToString();
        void OnMembers(LobbyChatUpdate_t e)
        {
            if(!Active||e.m_ulSteamIDLobby!=lobby.m_SteamID)return;
            if(!IsMember(owner)||SteamMatchmaking.GetLobbyOwner(lobby)!=owner)
            {Leave(false);Fail(T("The host ended the session.","El anfitrión ha cerrado la sesión."));return;}
            foreach(var id in commands.Keys.Where(id=>!IsMember(new CSteamID(id))).ToArray()){commands.Remove(id);rates.Remove(id);}
            Changed?.Invoke();
        }
        public void ConfirmCharacter()
        {
            if(!Active||Busy)return;
            if(IsHost){Save.GetPlayerData().characterCreated=true;Save.SaveCurrentSlot();}
            else Send(owner,new CoopMessage{kind="ready"});
            SteamMatchmaking.SetLobbyMemberData(lobby,"ready","1");Changed?.Invoke();
        }
        public void StartWorld()
        {
            if(!IsHost||!CharacterReady||InWorld)return;
            InWorld=true;SteamMatchmaking.SetLobbyData(lobby,"started","1");
            Save.SaveCurrentSlot();BroadcastSnapshot();Bootstrapper.Instance.SceneLoader.LoadScene(Save.CurrentSceneName);Changed?.Invoke();
        }
        public void CopyCode(){if(Active)GUIUtility.systemCopyBuffer=Code;}
        public void Leave(bool saveWorld=true)
        {
            if(leaving)return;leaving=true;
            if(IsHost&&saveWorld&&InWorld){Bootstrapper.Instance.WorldSaveService.CaptureCurrentWorld(Save);Save.SaveCurrentSlot();}
            bool wasWorld=InWorld,wasGuest=IsGuest;
            if(Active)
            {
                foreach(var id in Peers()){var identity=new SteamNetworkingIdentity();identity.SetSteamID(id);SteamNetworkingMessages.CloseSessionWithUser(ref identity);}
                SteamMatchmaking.LeaveLobby(lobby);
            }
            lobby=default;owner=default;Busy=false;InWorld=false;searching=false;outgoing.Clear();assembler.Clear();appliedBuildings.Clear();commands.Clear();rates.Clear();
            Save.SetLocalPlayer(SaveService.HostPlayerId);Time.timeScale=1;
            if(wasGuest)Save.InitEmptyInMemory();
            if(wasWorld&&!quitting)returnToMenu=true;
            actorsById.Clear();commandSequence=0;
            leaving=false;Changed?.Invoke();
        }
        void Fail(string message){Error=message;Busy=false;Changed?.Invoke();}
        IEnumerable<CSteamID> Peers()=>!Active?Enumerable.Empty<CSteamID>():Enumerable.Range(0,SteamMatchmaking.GetNumLobbyMembers(lobby))
            .Select(i=>SteamMatchmaking.GetLobbyMemberByIndex(lobby,i)).Where(id=>id!=local);
        void Send(CSteamID peer,CoopMessage message)
        {
            var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            if(bytes.Length>50000)return;
            var identity=new SteamNetworkingIdentity();identity.SetSteamID(peer);
            var handle=GCHandle.Alloc(bytes,GCHandleType.Pinned);
            try{SteamNetworkingMessages.SendMessageToUser(ref identity,handle.AddrOfPinnedObject(),(uint)bytes.Length,Constants.k_nSteamNetworkingSend_Reliable,0);}
            finally{handle.Free();}
        }
        public bool Request(string action,int id=0,int amount=0,string text=null)
        {
            if(!IsGuest||!InWorld||Busy)return false;
            Send(owner,new CoopMessage{kind="command",action=action,id=id,amount=amount,text=text,sequence=++commandSequence});return true;
        }
        void SendSnapshot(CSteamID peer)
        {
            var json=JsonUtility.ToJson(Save.Current);
            foreach(var chunk in CoopSnapshotAssembler.Split(json))outgoing.Enqueue((peer,Encoding.UTF8.GetBytes(JsonUtility.ToJson(new CoopMessage{kind="snapshot",chunk=chunk,started=InWorld}))));
        }
        void BroadcastSnapshot()
        {
            if(!IsHost||outgoing.Count>0)return;
            if(InWorld&&!Bootstrapper.Instance.SceneLoader.IsLoading)Bootstrapper.Instance.WorldSaveService.CaptureCurrentWorld(Save);
            foreach(var peer in Peers())SendSnapshot(peer);
        }
        void Update()
        {
            if(returnToMenu&&!Bootstrapper.Instance.SceneLoader.IsLoading)
            {returnToMenu=false;Bootstrapper.Instance.SceneLoader.LoadScene("01_MainMenu");}
            if(!Initialized)return;
            SteamAPI.RunCallbacks();
            if(Busy&&Time.realtimeSinceStartupAsDouble>deadline){Leave(false);Fail(T("Connection timed out.","Tiempo de conexión agotado."));}
            if(!Active)return;
            if(!IsHost&&Time.realtimeSinceStartup-lastHostMessage>40){Leave(false);Fail(T("Lost connection to host.","Se perdió la conexión con el anfitrión."));return;}
            int received=SteamNetworkingMessages.ReceiveMessagesOnChannel(0,messages,messages.Length);
            for(int i=0;i<received;i++)
            {
                try
                {
                    var packet=SteamNetworkingMessage_t.FromIntPtr(messages[i]);var peer=packet.m_identityPeer.GetSteamID();
                    if(!IsMember(peer)||packet.m_cbSize<=0||packet.m_cbSize>50000||(!IsHost&&peer!=owner))continue;
                    var bytes=new byte[packet.m_cbSize];Marshal.Copy(packet.m_pData,bytes,0,bytes.Length);
                    Receive(peer,JsonUtility.FromJson<CoopMessage>(Encoding.UTF8.GetString(bytes)));
                }
                catch(Exception e){Debug.LogWarning("Rejected coop packet: "+e.GetType().Name);}
                finally{SteamNetworkingMessage_t.Release(messages[i]);}
            }
            for(int i=0;i<4&&outgoing.Count>0;i++)
            {
                var entry=outgoing.Dequeue();if(!IsMember(entry.peer))continue;
                var identity=new SteamNetworkingIdentity();identity.SetSteamID(entry.peer);var pin=GCHandle.Alloc(entry.bytes,GCHandleType.Pinned);
                try{SteamNetworkingMessages.SendMessageToUser(ref identity,pin.AddrOfPinnedObject(),(uint)entry.bytes.Length,Constants.k_nSteamNetworkingSend_Reliable,0);}finally{pin.Free();}
            }
            if(IsHost&&Time.unscaledTime>=nextSnapshot){nextSnapshot=Time.unscaledTime+5;BroadcastSnapshot();}
            if(InWorld&&!Bootstrapper.Instance.SceneLoader.IsLoading)
            {
                if(Time.unscaledTime>=nextAvatars){nextAvatars=Time.unscaledTime+.5f;SyncAvatars();}
                if(Time.unscaledTime>=nextPose&&PlayerContext.Local)
                {
                    nextPose=Time.unscaledTime+.1f;var actor=PlayerContext.Local;
                    var animator=actor.GetComponentInChildren<Animator>();var state=animator?animator.GetCurrentAnimatorStateInfo(0):default;
                    var pose=new CoopMessage{kind="pose",player=PlayerId(local),position=actor.transform.position,yaw=actor.transform.eulerAngles.y,animation=state.fullPathHash,animationTime=state.normalizedTime};
                    if(IsHost)foreach(var peer in Peers())Send(peer,pose);else Send(owner,pose);
                }
            }
        }
        void Receive(CSteamID peer,CoopMessage msg)
        {
            if(msg==null)return;
            if(!IsHost)lastHostMessage=Time.realtimeSinceStartup;
            if(IsHost)
            {
                string id=PlayerId(peer);
                if(msg.kind=="hello")
                {Save.GetPlayerData(id);if(outgoing.Count==0){if(InWorld&&!Bootstrapper.Instance.SceneLoader.IsLoading)Bootstrapper.Instance.WorldSaveService.CaptureCurrentWorld(Save);SendSnapshot(peer);}return;}
                if(msg.kind=="ready"){Save.GetPlayerData(id).characterCreated=true;if(outgoing.Count==0)SendSnapshot(peer);return;}
                if(msg.kind=="command")
                {
                    if(!InWorld||!Save.GetPlayerData(id).characterCreated||msg.sequence<=commands.GetValueOrDefault(peer.m_SteamID))return;
                    commands[peer.m_SteamID]=msg.sequence;
                    // Allow short bursts (dragging inventory), but bound sustained request spam.
                    float queuedUntil=Mathf.Max(Time.unscaledTime,rates.GetValueOrDefault(peer.m_SteamID));
                    if(queuedUntil-Time.unscaledTime>1)
                    {Send(peer,new CoopMessage{kind="result",text=T("Too many requests. Please try again.","Demasiadas peticiones. Inténtalo de nuevo.")});return;}
                    rates[peer.m_SteamID]=queuedUntil+.05f;
                    bool ok=msg.action switch
                    {
                        "buy"=>PropertyMarket.TryBuy(Save,id,msg.id),
                        "deposit"=>Save.TryDepositCash(msg.amount,id),
                        "nickname"=>Save.IsPropertyOwned(msg.id,id)&&Save.SetPropertyNickname(msg.id,msg.text,id),
                        "construction"=>CoopWorldCommands.Execute(msg.text,actorsById.GetValueOrDefault(id)),
                        "inventory"=>CoopInventoryCommands.Execute(msg.text,actorsById.GetValueOrDefault(id)),
                        "printer"=>CoopPrinterCommands.Execute(msg.text,actorsById.GetValueOrDefault(id)),
                        _=>false
                    };
                    Send(peer,new CoopMessage{kind="result",text=ok?"":T("Action rejected by host.","El anfitrión ha rechazado la acción.")});nextSnapshot=0;return;
                }
                if(msg.kind=="pose"){msg.player=id;ApplyPose(msg);foreach(var other in Peers().Where(p=>p!=peer))Send(other,msg);}
            }
            else
            {
                if(msg.kind=="snapshot"&&assembler.Add(msg.chunk,out var json))ApplySnapshot(json,msg.started);
                if(msg.kind=="pose")ApplyPose(msg);
                if(msg.kind=="result"){Error=msg.text??"";Changed?.Invoke();}
            }
        }
        void ApplySnapshot(string json,bool started)
        {
            var data=JsonUtility.FromJson<SaveData>(json);
            if(data==null||data.gameMode!="Coop"||data.worldId!=SteamMatchmaking.GetLobbyData(lobby,"world")||data.hostSteamId!=owner.ToString()||data.players==null||!data.players.Any(p=>p.playerId==local.ToString()))throw new InvalidOperationException("Invalid world snapshot");
            Save.SetCurrent(data);Save.SetLocalPlayer(local.ToString());Busy=false;
            PlayerPrefs.SetString("Coop.LastWorld",data.worldId);PlayerPrefs.SetString("Coop.LastHost",owner.ToString());PlayerPrefs.Save();
            SteamMatchmaking.SetLobbyMemberData(lobby,"ready",Save.GetPlayerData().characterCreated?"1":"0");
            if(started&&Save.GetPlayerData().characterCreated&&!InWorld)
            {InWorld=true;Bootstrapper.Instance.SceneLoader.LoadScene("10_World_City");}
            else if(InWorld&&!Bootstrapper.Instance.SceneLoader.IsLoading)
            {
                var changed=data.buildings.Where(r=>r!=null&&(!appliedBuildings.TryGetValue(r.id,out var old)||old!=JsonUtility.ToJson(r))).ToArray();
                if(changed.Length>0)
                {
                    var delta=new SaveData{buildings=changed};
                    foreach(var persistence in FindObjectsByType<ConstructionPersistence>(FindObjectsSortMode.None))persistence.RestoreScene(delta,SceneManager.GetActiveScene());
                    foreach(var record in changed)appliedBuildings[record.id]=JsonUtility.ToJson(record);
                }
                foreach(var economy in FindObjectsByType<EconomyService>(FindObjectsSortMode.None))economy.SyncFromSave();
                foreach(var inventory in FindObjectsByType<JuegoCriminal.Inventory.PlayerInventory>(FindObjectsSortMode.None))inventory.SyncFromNetwork();
                foreach(var printer in FindObjectsByType<JuegoCriminal.Printing.Printer3DController>(FindObjectsSortMode.None))printer.SyncFromNetwork();
            }
            Changed?.Invoke();
        }
        void SyncAvatars()
        {
            var spawner=FindAnyObjectByType<JuegoCriminal.Scenes.PlayerSpawner>();var ctx=Bootstrapper.Instance.GameStateMachine.CurrentSceneContext;if(!spawner||!ctx)return;
            var expected=Peers().Where(p=>SteamMatchmaking.GetLobbyMemberData(lobby,p,"ready")=="1").Select(PlayerId).Append(PlayerId(local)).ToArray();
            var actors=FindObjectsByType<PlayerContext>(FindObjectsSortMode.None);
            foreach(var actor in actors.Where(a=>!expected.Contains(a.PlayerId)))Destroy(actor.gameObject);
            foreach(var id in expected.Where(id=>!actors.Any(a=>a.PlayerId==id)))
                spawner.SpawnOne(ctx,ctx.playerSpawn.position,ctx.playerSpawn.rotation,Array.IndexOf(expected,id),playerId:id);
            actorsById.Clear();foreach(var actor in FindObjectsByType<PlayerContext>(FindObjectsSortMode.None))if(expected.Contains(actor.PlayerId))actorsById[actor.PlayerId]=actor;
        }
        void ApplyPose(CoopMessage msg)
        {
            if(!InWorld||Bootstrapper.Instance.SceneLoader.IsLoading||msg.player==PlayerId(local)||!float.IsFinite(msg.position.x)||!float.IsFinite(msg.position.y)||!float.IsFinite(msg.position.z)||!float.IsFinite(msg.yaw)||msg.position.sqrMagnitude>1e10f)return;
            if(!actorsById.TryGetValue(msg.player,out var actor)||!actor)return;
            actor.transform.SetPositionAndRotation(msg.position,Quaternion.Euler(0,msg.yaw,0));
            var animator=actor.GetComponentInChildren<Animator>();
            if(animator&&float.IsFinite(msg.animationTime)&&animator.HasState(0,msg.animation)&&animator.GetCurrentAnimatorStateInfo(0).fullPathHash!=msg.animation)animator.CrossFade(msg.animation,.1f,0,msg.animationTime%1);
        }
        void OnApplicationQuit(){quitting=true;if(Active)Leave();}
        void OnDestroy()
        {
            created?.Dispose();entered?.Dispose();members?.Dispose();dataChanged?.Dispose();invited?.Dispose();results?.Dispose();requests?.Dispose();
            if(Initialized)SteamAPI.Shutdown();if(Instance==this)Instance=null;
        }
    }
    [Serializable] public sealed class CoopMessage
    {
        public string kind,action,text,player;public int id,amount,sequence,animation;public bool started;public Vector3 position;public float yaw,animationTime;public CoopSnapshotChunk chunk;
    }
}
