using System;
using System.Linq;
using JuegoCriminal.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static JuegoCriminal.Localization.GameLanguage;
namespace JuegoCriminal.Construction
{
    public sealed class PropertyListView : MonoBehaviour
    {
        public Transform content;
        public TMP_Text message;
        public JuegoCriminal.UI.TabletView tablet;
        public Button housingButton,commercialButton;
        public TMP_InputField searchInput;
        PropertyService properties;
        PropertyListing[] listings=Array.Empty<PropertyListing>();
        Button[] rows=Array.Empty<Button>();
        TMP_Text[] labels=Array.Empty<TMP_Text>();
        PropertyCategory category=PropertyCategory.Housing;
        string query="";
        float nextRefresh;
        void OnEnable()
        {
            if(housingButton)housingButton.onClick.AddListener(SelectHousing);
            if(commercialButton)commercialButton.onClick.AddListener(SelectCommercial);
            if(searchInput)searchInput.onValueChanged.AddListener(SetSearch);
            Refresh();
        }
        void OnDisable()
        {
            if(housingButton)housingButton.onClick.RemoveListener(SelectHousing);
            if(commercialButton)commercialButton.onClick.RemoveListener(SelectCommercial);
            if(searchInput)searchInput.onValueChanged.RemoveListener(SetSearch);
        }
        void SelectHousing()=>SetCategory(PropertyCategory.Housing);
        void SelectCommercial()=>SetCategory(PropertyCategory.Commercial);
        void Update(){if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.5f;Refresh();}}
        public void SetCategory(PropertyCategory value){category=value;Refresh();}
        public void SetSearch(string value){query=(value??"").Trim();Refresh();}
        public void Refresh()
        {
            if(!content||!message)return;
            if(!properties)properties=JuegoCriminal.Player.PlayerContext.PropertiesFor(this);
            var current=PropertyMarket.Listings().Where(p=>p.plot.gameObject.scene==gameObject.scene)
                .OrderBy(p=>p.plot.propertyId).ThenBy(p=>p.unit==null?0:1).ThenBy(p=>p.Id).ToArray();
            bool changed=!current.Select(p=>p.Id).SequenceEqual(listings.Select(p=>p.Id));listings=current;
            if(changed)
            {
                foreach(Transform child in content){child.gameObject.SetActive(false);Destroy(child.gameObject);}
                rows=new Button[listings.Length];labels=new TMP_Text[listings.Length];
                for(int i=0;i<listings.Length;i++)
                {
                    int id=listings[i].Id;
                    rows[i]=tablet?JuegoCriminal.UI.TabletLayout.CreateButton(content,"Property_"+id,"","",Vector2.zero,new Vector2(235,95),tablet.buttonTemplate):BuildMenuView.Button("",content);
                    labels[i]=rows[i].GetComponentInChildren<TMP_Text>();labels[i].fontSize=15;labels[i].textWrappingMode=TextWrappingModes.Normal;
                    labels[i].richText=false;rows[i].GetComponent<LayoutElement>().preferredHeight=95;
                    rows[i].onClick.AddListener(()=>{var item=PropertyMarket.Find(id);if(item==null)return;if(tablet)tablet.SelectListing(item);});
                }
            }
            int visible=0;
            for(int i=0;i<listings.Length;i++)
            {
                var item=listings[i];bool show=Matches(item);rows[i].gameObject.SetActive(show);if(!show)continue;visible++;
                bool owned=properties&&properties.IsOwned(item.Id);string nickname=properties?properties.GetNickname(item.Id):"";
                int price=properties?properties.GetPurchasePrice(item.Id,item.BasePrice):item.BasePrice;
                string state=owned?T("Owned","En propiedad"):properties&&properties.HasForeignOwner(item.Id)?T("Offer required","Requiere oferta"):
                    properties&&properties.IsListed(item.Id)?T("For sale","En venta"):T("Off market (+50% NPC)","Fuera de venta (+50% NPC)");
                labels[i].text=(item.unit==null?T("Building · ","Edificio · "):"↳ ")+(string.IsNullOrWhiteSpace(nickname)?item.Name:nickname)+"\n"+item.plot.Address+"\n"+T("${0:N0} · {1}","${0:N0} · {1}",price,state);
                rows[i].interactable=PropertyMarket.Find(item.Id)!=null;
            }
            SetButtonState(housingButton,category==PropertyCategory.Housing);SetButtonState(commercialButton,category==PropertyCategory.Commercial);
            message.text=visible==0?T("No matching properties","No hay propiedades coincidentes"):T("{0} properties / sections","{0} inmuebles / secciones",visible);
        }
        bool Matches(PropertyListing item)
        {
            if(item.unit!=null&&item.Category!=category)return false;
            string search=string.Join(" ",properties?properties.GetNickname(item.Id):"",item.Name,item.plot.DisplayName,item.plot.Address,item.Id.ToString());
            return query.Split((char[])null,StringSplitOptions.RemoveEmptyEntries).All(t=>search.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
        }
        static void SetButtonState(Button button,bool selected)
        {
            if(!button)return;var colors=button.colors;colors.normalColor=selected?new Color(.36f,.26f,.12f):new Color(.055f,.075f,.08f);
            colors.highlightedColor=new Color(.42f,.31f,.16f);button.colors=colors;
        }
    }
}
