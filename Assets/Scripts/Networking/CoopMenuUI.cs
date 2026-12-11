using System;
using System.Linq;
using JuegoCriminal.Core;
using JuegoCriminal.Services;
using JuegoCriminal.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static JuegoCriminal.Localization.GameLanguage;
namespace JuegoCriminal.Networking
{
    public sealed class CoopMenuUI : MonoBehaviour
    {
        static CoopMenuUI instance;
        SteamCoopSession session;GameObject panel;TMP_Text status,roster,code;TMP_InputField input;
        Button host,join,resume,back,submit,hide,copy,ready,start;RectTransform slots;string page="choice";
        float nextRefresh;
        public static void Open(bool loaded=false)
        {
            if(!instance)
            {
                var root=new GameObject("Coop UI",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster),typeof(CanvasGroup));DontDestroyOnLoad(root);
                root.AddComponent<Image>().color=new Color(0,0,0,.65f);
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;root.GetComponent<Canvas>().sortingOrder=250;
                var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1600,900);
                instance=root.AddComponent<CoopMenuUI>();instance.Create();
            }
            instance.panel.SetActive(true);instance.page=loaded?"lobby":"choice";
            if(loaded)instance.session.HostLoaded();instance.Refresh();
        }
        void Create()
        {
            session=SteamCoopSession.Get();session.Changed+=Refresh;
            var rect=TabletLayout.Rect("Coop panel",transform,Vector2.zero,new Vector2(760,720));rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
            panel=rect.gameObject;panel.AddComponent<Image>().color=new Color(.025f,.04f,.045f,.99f);
            var title=Label("Title",35,25,690,45,30);JuegoCriminal.Localization.LocalizedText.Bind(title,"Cooperative game","Partida cooperativa");
            status=Label("Status",35,80,690,90,19);status.textWrappingMode=TextWrappingModes.Normal;
            roster=Label("Players",35,180,690,180,22);
            var fieldRect=TabletLayout.Rect("Entry",rect,new Vector2(35,-180),new Vector2(690,48));var image=fieldRect.gameObject.AddComponent<Image>();image.color=new Color(.08f,.1f,.11f);
            input=fieldRect.gameObject.AddComponent<TMP_InputField>();var text=Label("Entry text",0,0,690,48,23);text.transform.SetParent(fieldRect,false);
            input.textComponent=text;input.targetGraphic=image;TabletLayout.ConfigureInput(input);
            host=Button("Host",35,290,()=>{page="host";Refresh();});join=Button("Join",395,290,()=>{page="join";Refresh();});
            resume=Button("Resume",35,360,()=>session.ResumeLast());
            submit=Button("Submit",35,250,()=>{if(page=="join")session.Join(input.text);else session.HostNew(input.text);});
            slots=TabletLayout.Rect("Saved worlds",rect,new Vector2(35,-320),new Vector2(690,200));
            code=Label("Code",35,530,690,36,24);
            hide=Button("Hide",35,575,()=>{session.Hidden=!session.Hidden;Refresh();});copy=Button("Copy",395,575,()=>session.CopyCode());
            ready=Button("Ready",35,430,()=>session.ConfirmCharacter());start=Button("Start",395,430,()=>session.StartWorld());
            back=Button("Back",35,640,()=>{if(session.Active||session.Busy)session.Leave();else if(page!="choice"){page="choice";Refresh();return;}panel.SetActive(false);});
        }
        TMP_Text Label(string name,float x,float y,float w,float h,int font)
        {
            var rect=TabletLayout.Rect(name,panel.transform,new Vector2(x,-y),new Vector2(w,h));var text=rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font=TMP_Settings.defaultFontAsset;text.fontSize=font;text.color=new Color(.88f,.83f,.7f);text.richText=false;text.raycastTarget=false;return text;
        }
        Button Button(string name,float x,float y,UnityEngine.Events.UnityAction action)
        {var button=TabletLayout.CreateButton(panel.transform,name,name,name,new Vector2(x,-y),new Vector2(325,44));button.onClick.AddListener(action);return button;}
        static void Caption(Button b,string en,string es)=>JuegoCriminal.Localization.LocalizedText.Bind(b.GetComponentInChildren<TMP_Text>(),en,es);
        void Refresh()
        {
            if(!panel)return;if(session.InWorld){panel.SetActive(false);return;}bool lobby=session.Active;
            status.text=!string.IsNullOrEmpty(session.Error)?session.Error:session.Busy?T("Connecting to Steam…","Conectando con Steam…"):
                lobby?(session.CharacterReady?T("Ready. The host can start alone or with friends.","Preparado. El anfitrión puede empezar solo o con amigos."):
                T("First visit. Confirm your character. Appearance customization will be added later.","Primera entrada. Confirma tu personaje. La personalización se añadirá más adelante.")):
                page=="join"?T("Enter the host's session code.","Introduce el código del anfitrión."):
                page=="host"?T("Name a new world or load a co-op save.","Pon nombre al mundo nuevo o carga una partida cooperativa."):T("Host or join. Up to four players.","Crea una partida o únete. Hasta cuatro jugadores.");
            host.gameObject.SetActive(!lobby&&page=="choice");join.gameObject.SetActive(!lobby&&page=="choice");resume.gameObject.SetActive(!lobby&&page=="choice");resume.interactable=session.CanResume&&!session.Busy;
            input.gameObject.SetActive(!lobby&&(page=="join"||page=="host"));input.characterLimit=page=="host"?20:64;
            submit.gameObject.SetActive(input.gameObject.activeSelf);submit.interactable=!session.Busy;
            slots.gameObject.SetActive(!lobby&&page=="host");if(slots.gameObject.activeSelf&&slots.childCount==0)BuildSlots();
            roster.gameObject.SetActive(lobby);roster.text=string.Join("\n",session.Members().Select((p,i)=>$"{i+1}. {p.name} — "+(p.ready?T("Ready","Preparado"):T("Preparing character","Preparando personaje"))));
            code.gameObject.SetActive(lobby);code.text=session.DisplayCode;hide.gameObject.SetActive(lobby);copy.gameObject.SetActive(lobby);
            ready.gameObject.SetActive(lobby&&!session.CharacterReady);ready.interactable=!session.Busy;
            start.gameObject.SetActive(lobby&&session.IsHost);start.interactable=session.CharacterReady&&!session.Busy;
            Caption(host,"Host","Crear partida");Caption(join,"Join","Unirse");Caption(resume,"Last session","Última partida");Caption(submit,page=="join"?"Join":"Create world",page=="join"?"Unirse":"Crear mundo");
            Caption(hide,session.Hidden?"Show code":"Hide code",session.Hidden?"Mostrar código":"Ocultar código");Caption(copy,"Copy code","Copiar código");
            Caption(ready,"Confirm character","Confirmar personaje");Caption(start,"Start","Empezar");Caption(back,lobby?"Leave lobby":"Back",lobby?"Salir del lobby":"Volver");host.interactable=join.interactable=!session.Busy;
        }
        void BuildSlots()
        {
            slots.gameObject.AddComponent<RectMask2D>();var scroll=slots.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.viewport=slots;
            var content=TabletLayout.Rect("Content",slots,Vector2.zero,new Vector2(690,0));scroll.content=content;
            var saves=Bootstrapper.Instance.SaveService.ListExistingSlots().Where(s=>s.gameMode=="Coop").ToArray();content.sizeDelta=new Vector2(690,Mathf.Max(200,saves.Length*48));
            for(int i=0;i<saves.Length;i++)
            {
                int slot=saves[i].slotId;var button=TabletLayout.CreateButton(content,"Load "+slot,saves[i].displayName,saves[i].displayName,new Vector2(0,-48*i),new Vector2(660,44));
                button.onClick.AddListener(()=>{if(session.Busy)return;if(Bootstrapper.Instance.SaveService.LoadSlot(slot))session.HostLoaded();Refresh();});
            }
        }
        void Update(){var group=GetComponent<CanvasGroup>();group.alpha=panel&&panel.activeSelf?1:0;group.blocksRaycasts=group.interactable=panel&&panel.activeSelf;if(panel&&panel.activeSelf){Cursor.lockState=CursorLockMode.None;Cursor.visible=true;if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.25f;Refresh();}}}
        void OnDestroy(){if(session)session.Changed-=Refresh;if(instance==this)instance=null;}
    }
}
