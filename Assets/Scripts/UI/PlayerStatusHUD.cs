using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using System.Linq;
using TMPro;
using UnityEngine;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.UI
{
    public sealed class PlayerStatusHUD : MonoBehaviour
    {
        public TMP_Text cashText;
        public PlayerReticle reticle;
        public TMP_Text housingWarning;
        float nextHousingCheck;
        string housingMessage;
        EconomyService economy;
        Transform owner;
        void Awake(){var controller=GetComponentInParent<ConstructionController>();owner=controller?controller.transform:null;}
        void LateUpdate()
        {
            if(!economy)economy=JuegoCriminal.Player.PlayerContext.EconomyFor(this);
            if(!owner){var controller=GetComponentInParent<ConstructionController>();if(controller)owner=controller.transform;}
            bool inGameplay=Time.timeScale>0 && Cursor.lockState==CursorLockMode.Locked;
            if(cashText)
            {
                cashText.gameObject.SetActive(inGameplay);
                cashText.text=T("Cash  ${0:N0}","En mano  ${0:N0}",economy?economy.Money:0);
            }
            if(reticle){reticle.gameObject.SetActive(inGameplay);if(inGameplay)reticle.RefreshTarget(owner);}
            if(housingWarning)
            {
                if(Time.unscaledTime>=nextHousingCheck)
                {nextHousingCheck=Time.unscaledTime+.5f;housingMessage=HousingMessage();}
                housingWarning.text=housingMessage;
                housingWarning.gameObject.SetActive(inGameplay&&!string.IsNullOrEmpty(housingMessage));
            }
        }
        string HousingMessage()
        {
            if(!owner)return "";
            var plot=BuildPlot.Active.FirstOrDefault(p=>p&&p.gameObject.scene==owner.gameObject.scene&&p.ContainsPlayer(owner,owner.GetComponent<CharacterController>()));
            var manager=plot?plot.GetComponent<RoomConstruction>():null;
            if(!manager)return "";
            var unit=plot.GetComponent<BuildingUnits>()?.At(owner.position+plot.Grid.up*.2f);
            if(unit==null||unit.entrance.category!=PropertyCategory.Housing)return "";
            var missing=unit.Missing;
            return missing==RoomUse.None?"":T("Incomplete home · Missing: {0}","Vivienda incompleta · Falta: {0}",RoomUseAnalysis.Label(missing));
        }
        public static void Ensure(BuildMenuView view)
        {
            var hud=view.GetComponent<PlayerStatusHUD>();if(!hud)hud=view.gameObject.AddComponent<PlayerStatusHUD>();
            if(!hud.cashText)
            {
                var t=BuildMenuView.Text("",view.transform);t.name="CashInHand";t.fontSize=24;t.alignment=TextAlignmentOptions.MidlineRight;
                var r=t.rectTransform;r.anchorMin=r.anchorMax=r.pivot=new Vector2(1,0);r.anchoredPosition=new Vector2(-38,18);r.sizeDelta=new Vector2(400,34);
                t.textWrappingMode=TextWrappingModes.NoWrap;t.overflowMode=TextOverflowModes.Ellipsis;t.raycastTarget=false;hud.cashText=t;
            }
            if(!hud.reticle)
            {
                var go=new GameObject("CenterDot",typeof(RectTransform),typeof(CanvasRenderer),typeof(PlayerReticle));go.transform.SetParent(view.transform,false);
                var r=(RectTransform)go.transform;r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=Vector2.zero;r.sizeDelta=new Vector2(7,7);
                hud.reticle=go.GetComponent<PlayerReticle>();hud.reticle.raycastTarget=false;hud.reticle.color=hud.reticle.neutralColor;
            }
            if(view.contextPrompt)view.contextPrompt.rectTransform.anchoredPosition=new Vector2(-38,62);
            if(!hud.housingWarning)
            {
                var text=BuildMenuView.Text("",view.transform);text.name="HousingRequirements";text.fontSize=18;
                text.alignment=TextAlignmentOptions.Top;text.color=new Color(1,.8f,.35f);text.raycastTarget=false;
                var rect=text.rectTransform;rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.pivot=new Vector2(.5f,1);
                rect.anchoredPosition=new Vector2(0,-26);rect.sizeDelta=new Vector2(640,80);
                text.textWrappingMode=TextWrappingModes.Normal;hud.housingWarning=text;
            }
        }
    }
}
