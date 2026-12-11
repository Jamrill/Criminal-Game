using JuegoCriminal.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static JuegoCriminal.Localization.GameLanguage;
namespace JuegoCriminal.Networking
{
    public sealed class CoopPauseCode : MonoBehaviour
    {
        TMP_Text text;Button hide,copy;
        public static void Attach(Transform panel)
        {
            if(!panel||panel.GetComponentInChildren<CoopPauseCode>(true))return;
            var root=TabletLayout.Rect("Coop session",panel,Vector2.zero,new Vector2(650,85));root.anchorMin=root.anchorMax=new Vector2(.5f,0);root.pivot=new Vector2(.5f,0);root.anchoredPosition=new Vector2(0,18);root.gameObject.AddComponent<CoopPauseCode>();
        }
        void Awake()
        {
            var rect=TabletLayout.Rect("Session code",transform,Vector2.zero,new Vector2(650,36));text=rect.gameObject.AddComponent<TextMeshProUGUI>();text.font=TMP_Settings.defaultFontAsset;text.fontSize=22;text.alignment=TextAlignmentOptions.Center;text.richText=false;
            hide=TabletLayout.CreateButton(transform,"Hide code","Show / hide","Mostrar / ocultar",new Vector2(0,-40),new Vector2(310,40));
            copy=TabletLayout.CreateButton(transform,"Copy code","Copy code","Copiar código",new Vector2(340,-40),new Vector2(310,40));
            hide.onClick.AddListener(()=>{if(SteamCoopSession.Instance)SteamCoopSession.Instance.Hidden=!SteamCoopSession.Instance.Hidden;});copy.onClick.AddListener(()=>SteamCoopSession.Instance?.CopyCode());
        }
        void Update()
        {
            var session=SteamCoopSession.Instance;bool active=session&&session.Active;text.enabled=active;hide.gameObject.SetActive(active);copy.gameObject.SetActive(active);
            if(active)text.text=T("Session: ","Sesión: ")+session.DisplayCode;
        }
    }
}
