using System;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;
using JuegoCriminal.Environment;
using JuegoCriminal.Localization;
using JuegoCriminal.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.UI
{
    public enum TabletSection { Contacts,LegalAffairs,BlackMarket,Properties,Research,Map }

    // The same three readouts travel with the tablet: no duplicate HUD values.
    // All layout references are serialized so the generated prefab remains editable.
    public sealed class TabletView : MonoBehaviour
    {
        public RectTransform body,dataPanel;
        public CanvasGroup chrome;
        public Button[] navigation=Array.Empty<Button>();
        public GameObject[] pages=Array.Empty<GameObject>();
        public Image[] selectionMarks=Array.Empty<Image>();
        public TMP_Text pageTitle,bankText,timeText,notificationText,closeHint,propertyName,propertyPrice,propertyState;
        public TMP_Text propertyAddress;
        public TMP_InputField propertyNicknameInput;
        public TMP_Text description;
        public RawImage propertyPhoto;
        public GameObject photoPlaceholder;
        public Button purchaseButton;
        public PropertyListView propertyList;
        public Button buttonTemplate;
        public Color accent=new(.82f,.61f,.31f,1);
        [Min(.05f)] public float slideDuration=.35f;
        [Min(0)] public float dockMargin=22;
        [Header("Reserved for future notifications")]
        [SerializeField,Min(0)] int notificationCount;
        public bool IsOpen {get;private set;}
        public TabletSection SelectedSection {get;private set;}
        public BuildPlot SelectedProperty {get;private set;}
        float progress;
        DayNightCycle clock;
        EconomyService economy;
        PropertyService properties;
        bool wired;
        int nicknamePropertyId=int.MinValue;
        int selectedUnitId=-1,offerIndex;
        float nextDetails;
        TMP_Text offersText;
        TMP_Text roomStatus;
        float nextRoomStatus;
        ConstructionController roomController;
        Button acceptOffer,rejectOffer,nextOffer;
        string visibleOffer;
        PropertyListing SelectedListing=>SelectedProperty?PropertyMarket.Find(selectedUnitId>=0?selectedUnitId:SelectedProperty.propertyId):null;

        void Awake()
        {
            Initialize();
        }
        public void Initialize()
        {
            TabletLayout.ConfigureInput(propertyList?propertyList.searchInput:null);
            TabletLayout.ConfigureInput(propertyNicknameInput);
            if(wired || navigation.Length!=6)return;wired=true;
            for(int i=0;i<navigation.Length;i++){var section=(TabletSection)i;navigation[i].onClick.AddListener(()=>Select(section));}
            if(purchaseButton)purchaseButton.onClick.AddListener(BuySelected);
            if(propertyNicknameInput)propertyNicknameInput.onValueChanged.AddListener(UpdateNickname);
            Select(TabletSection.Contacts);SetOpen(false,true);
        }
        void OnEnable(){GameLanguage.Changed+=RefreshLanguage;RefreshLanguage();}
        void OnDisable()=>GameLanguage.Changed-=RefreshLanguage;
        public void SetNotificationCount(int value){notificationCount=Math.Max(0,value);RefreshReadouts();}
        public void SetOpen(bool open,bool immediate=false)
        {
            // Button visibility feedback also observes CanvasGroup slides;
            // do not play a second cue here when those controls appear/hide.
            IsOpen=open;if(immediate)progress=open?1:0;UpdatePose();
        }
        public void OpenProperty(BuildPlot target)
        {SelectProperty(target);SetOpen(true);}
        public void SelectProperty(BuildPlot target)
        {SelectedProperty=target;selectedUnitId=-1;nicknamePropertyId=int.MinValue;Select(TabletSection.Properties);RefreshProperty();}
        public void SelectListing(PropertyListing listing)
        {SelectedProperty=listing.plot;selectedUnitId=listing.unit!=null?listing.Id:-1;nicknamePropertyId=int.MinValue;Select(TabletSection.Properties);RefreshProperty();}
        public void Select(TabletSection section)
        {
            SelectedSection=section;
            for(int i=0;i<pages.Length;i++)if(pages[i])pages[i].SetActive(i==(int)section);
            for(int i=0;i<selectionMarks.Length;i++)if(selectionMarks[i]){selectionMarks[i].color=accent;selectionMarks[i].enabled=i==(int)section;}
            if(section==TabletSection.Properties && !SelectedProperty)
                SelectedProperty=BuildPlot.Active.FirstOrDefault(p=>p && p.gameObject.scene==gameObject.scene);
            if(section==TabletSection.Properties)nicknamePropertyId=int.MinValue;
            RefreshLanguage();
        }
        void LateUpdate()
        {
            progress=Mathf.MoveTowards(progress,IsOpen?1:0,Time.unscaledDeltaTime/Mathf.Max(.05f,slideDuration));
            UpdatePose();RefreshReadouts();
            RefreshRoomStatus();
            if(IsOpen&&Time.unscaledTime>=nextDetails)
            {nextDetails=Time.unscaledTime+.5f;if(SelectedSection==TabletSection.Properties)RefreshProperty();if(SelectedSection==TabletSection.Contacts)RefreshOffers();}
        }
        public void UpdatePose()
        {
            if(!body || !dataPanel || !chrome || !(body.parent is RectTransform parent))return;
            float scale=Mathf.Min(1,Mathf.Min((parent.rect.width-40)/body.sizeDelta.x,(parent.rect.height-40)/body.sizeDelta.y));scale=Mathf.Max(.1f,scale);
            body.localScale=Vector3.one*scale;
            // Place precisely the data block inside the top-right safe area.
            var dataCenter=(Vector2)dataPanel.localPosition+new Vector2((.5f-dataPanel.pivot.x)*dataPanel.rect.width,(.5f-dataPanel.pivot.y)*dataPanel.rect.height);
            var target=new Vector2(parent.rect.width*.5f-dockMargin-dataPanel.rect.width*scale*.5f,parent.rect.height*.5f-dockMargin-dataPanel.rect.height*scale*.5f);
            float eased=Mathf.SmoothStep(0,1,progress);
            body.anchoredPosition=Vector2.Lerp(target-dataCenter*scale,Vector2.zero,eased);
            chrome.alpha=eased;chrome.interactable=IsOpen;chrome.blocksRaycasts=IsOpen;
        }
        void RefreshRoomStatus()
        {
            if(!roomController)
            {
                var owner=JuegoCriminal.Player.PlayerContext.For(this);
                if(owner)roomController=owner.GetComponentInChildren<ConstructionController>();
            }
            var plot=roomController?roomController.VisiblePlot:null;
            bool visible=!IsOpen && plot && dataPanel;
            if(roomStatus)roomStatus.transform.parent.gameObject.SetActive(visible);
            if(!visible)return;
            if(!roomStatus)roomStatus=TabletLayout.CreateRoomAnnex(dataPanel);
            if(Time.unscaledTime<nextRoomStatus)return;
            nextRoomStatus=Time.unscaledTime+.2f;
            var point=plot.Grid.InverseTransformPoint(roomController.transform.position);
            var rooms=plot.GetComponent<RoomConstruction>();
            var room=rooms?rooms.rooms.FirstOrDefault(r=>r.shape!=null && point.y>=r.floor-.25f && point.y<r.ceiling && r.shape.Contains(new Vector2(point.x,point.z))):null;
            roomStatus.text=plot.IsRooftop(roomController.transform.position)?T("Rooftop","Azotea"):room==null?T("Outside an enclosed room","Fuera de una habitación cerrada"):RoomUseAnalysis.StatusLabel(room.type);
        }
        static string Title(TabletSection section)=>section switch {
            TabletSection.Contacts=>T("Contacts","Contactos"),TabletSection.LegalAffairs=>T("Legal affairs","Asuntos legales"),
            TabletSection.BlackMarket=>T("Black market","Mercado negro"),TabletSection.Properties=>T("Properties","Propiedades"),
            TabletSection.Research=>T("Research","Investigación"),_=>T("Map","Mapa")};
        public void RefreshLanguage()
        {
            if(pageTitle)pageTitle.text=Title(SelectedSection);
            if(closeHint)closeHint.text=T("{0} · Close tablet","{0} · Cerrar tablet",GameInput.GetBindingDisplayString(GameInputAction.Construction,0));
            RefreshReadouts();RefreshProperty();
        }
        void RefreshReadouts()
        {
            if(!economy)economy=JuegoCriminal.Player.PlayerContext.EconomyFor(this);
            if(bankText)bankText.text=T("Bank balance  ${0:N0}","Dinero bancario  ${0:N0}",economy?economy.BankMoney:0);
            if(!properties)properties=JuegoCriminal.Player.PlayerContext.PropertiesFor(this);
            if(notificationText)notificationText.text=T("Notifications  {0}","Notificaciones  {0}",notificationCount+(properties?properties.IncomingOffers.Length:0));
            if(!clock)clock=FindObjectsByType<DayNightCycle>(FindObjectsSortMode.None).FirstOrDefault(c=>c.gameObject.scene==gameObject.scene);
            float hour=clock?clock.CurrentHour:0;
            if(timeText)timeText.text=T("Time  {0:00}:{1:00}","Hora  {0:00}:{1:00}",Mathf.FloorToInt(hour),Mathf.FloorToInt(hour*60)%60);
        }
        public void RefreshProperty()
        {
            if(!propertyName || !purchaseButton)return;
            if(!economy)economy=JuegoCriminal.Player.PlayerContext.EconomyFor(this);
            if(!properties)properties=JuegoCriminal.Player.PlayerContext.PropertiesFor(this);
            var p=SelectedProperty;
            var listing=SelectedListing;int id=listing?.Id??-1;
            int price=listing!=null&&properties?properties.GetPurchasePrice(id,listing.BasePrice):0;
            string nickname=listing!=null&&properties?properties.GetNickname(id):string.Empty;
            propertyName.richText=false;
            propertyName.text=listing!=null?(string.IsNullOrWhiteSpace(nickname)?listing.Name:nickname):T("Select a property","Selecciona una propiedad");
            if(propertyAddress)propertyAddress.text=listing!=null?p.Address+" · "+(listing.unit==null?T("Whole building","Edificio completo"):listing.Category==PropertyCategory.Housing?T("Housing","Vivienda"):T("Commercial","Comercial")):"";
            propertyPrice.text=listing!=null?T("Price: ${0:N0}","Precio: ${0:N0}",price):"";
            bool owned=listing!=null&&properties&&properties.IsOwned(id);
            bool taken=listing!=null&&properties&&properties.HasForeignOwner(id);
            bool unique=listing!=null;
            bool affordable=listing!=null&&economy&&economy.BankMoney>=price;
            propertyState.text=!p?"":owned?T("Owned","En propiedad"):!unique?T("Property unavailable","Propiedad no disponible"):!affordable?T("Insufficient bank balance","Saldo bancario insuficiente"):T("Paid from bank account","Pago desde la cuenta bancaria");
            if(taken)propertyState.text=T("Another owner must accept your offer","Otro propietario debe aceptar tu oferta");
            else if(!owned&&listing!=null&&properties&&!properties.IsListed(id))propertyState.text=T("Off market · NPC premium included (+50%)","Fuera de venta · Incluye sobreprecio NPC (+50 %)");
            purchaseButton.interactable=unique&&properties&&(taken||(!owned&&affordable));
            if(propertyNicknameInput)
            {
                if(nicknamePropertyId!=id)
                {
                    nicknamePropertyId=id;
                    propertyNicknameInput.SetTextWithoutNotify(listing!=null&&properties?properties.GetNickname(id):string.Empty);
                }
                propertyNicknameInput.interactable=p&&owned&&properties;
                var placeholder=propertyNicknameInput.placeholder as TMP_Text;
                if(placeholder)placeholder.text=owned?T("Add a nickname","Añade un apodo"):T("Buy to set a nickname","Compra para poner un apodo");
            }
            var label=purchaseButton.GetComponentInChildren<TMP_Text>();if(label)label.text=taken?T("Send purchase offer","Enviar oferta de compra"):owned?T("Owned","En propiedad"):T("Buy property","Comprar propiedad");
        }
        void UpdateNickname(string value)
        {
            if(!properties)properties=JuegoCriminal.Player.PlayerContext.PropertiesFor(this);
            var listing=SelectedListing;if(listing==null||!properties||!properties.IsOwned(listing.Id))return;
            if(properties.SetNickname(listing.Id,value)&&propertyList)propertyList.Refresh();
        }
        public void BuySelected()
        {
            RefreshProperty();
            if(!purchaseButton.interactable || !SelectedProperty || SelectedProperty.gameObject.scene!=gameObject.scene)return;
            var listing=SelectedListing;if(listing==null)return;
            if(properties.HasForeignOwner(listing.Id))properties.RequestOffers(listing.Id);
            else properties.TryBuy(listing.Id,properties.GetPurchasePrice(listing.Id,listing.BasePrice));
            RefreshProperty();if(propertyList)propertyList.Refresh();
        }
        void RefreshOffers()
        {
            if(pages.Length==0||!pages[0])return;
            if(!properties)properties=JuegoCriminal.Player.PlayerContext.PropertiesFor(this);
            if(!offersText)
            {
                foreach(Transform child in pages[0].transform)child.gameObject.SetActive(false);
                offersText=BuildMenuView.Text("",pages[0].transform);offersText.fontSize=20;offersText.richText=false;offersText.raycastTarget=false;
                var r=offersText.rectTransform;r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(20,-25);r.sizeDelta=new Vector2(650,180);
                acceptOffer=TabletLayout.CreateButton(pages[0].transform,"AcceptOffer","Accept","Aceptar",new Vector2(20,-235),new Vector2(195,45),buttonTemplate);
                rejectOffer=TabletLayout.CreateButton(pages[0].transform,"RejectOffer","Reject","Rechazar",new Vector2(240,-235),new Vector2(195,45),buttonTemplate);
                nextOffer=TabletLayout.CreateButton(pages[0].transform,"NextOffer","Next","Siguiente",new Vector2(460,-235),new Vector2(195,45),buttonTemplate);
                acceptOffer.onClick.AddListener(()=>Reply(true));rejectOffer.onClick.AddListener(()=>Reply(false));nextOffer.onClick.AddListener(()=>{offerIndex++;RefreshOffers();});
            }
            var offers=properties?properties.IncomingOffers:Array.Empty<PropertyOffer>();
            if(offers.Length==0){visibleOffer=null;offersText.text=T("No pending property offers","No hay ofertas inmobiliarias pendientes");}
            else
            {
                offerIndex%=offers.Length;var offer=offers[offerIndex];visibleOffer=offer.id;var listing=PropertyMarket.Find(offer.propertyId);
                offersText.text=T("Property offers ({0}/{1})\n{2}\nFrom: {3}\nOffer: ${4:N0}","Ofertas inmobiliarias ({0}/{1})\n{2}\nDe: {3}\nOferta: ${4:N0}",offerIndex+1,offers.Length,listing?.Name??offer.propertyId.ToString(),offer.buyerId,offer.price);
            }
            acceptOffer.interactable=rejectOffer.interactable=offers.Length>0;nextOffer.interactable=offers.Length>1;
        }
        void Reply(bool accept)
        {
            if(properties&&visibleOffer!=null&&!properties.ReplyToOffer(visibleOffer,accept))
            {offersText.text=T("Offer could not complete: check ownership and buyer funds","No se pudo completar: revisa la propiedad y el saldo del comprador");nextDetails=Time.unscaledTime+4;return;}
            RefreshOffers();RefreshProperty();if(propertyList)propertyList.Refresh();
        }
    }
}
