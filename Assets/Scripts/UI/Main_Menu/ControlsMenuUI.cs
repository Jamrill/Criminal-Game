using TMPro;
using UnityEngine;
using UnityEngine.UI;
using JuegoCriminal.Core;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.UI
{
    public sealed class ControlsMenuUI : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private GameObject optionsPanel;
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private Button backButton;
        [SerializeField] private Button resetButton;
        [SerializeField] private Button buttonTemplate;

        private void Awake()
        {
            if (panelRoot == null)
                panelRoot = gameObject;

            if (backButton != null)
                backButton.onClick.AddListener(Close);

            if (resetButton != null)
                resetButton.onClick.AddListener(ResetBindings);

            EnsureRuntimeBindingRow("Crouch", GameInputAction.Crouch, 1);
            EnsureRuntimeBindingRow("Rotate Inventory Item", GameInputAction.RotateInventory, 0);
            EnsureRuntimeBindingRow("Camera Zoom", GameInputAction.CameraZoom, 0);
            EnsureTabletBinding();
            EnsureRuntimeBindingRow("Rotate Building", GameInputAction.BuildRotate, 0);
            OrganizeSections();

            panelRoot.SetActive(false);
        }

        private void EnsureRuntimeBindingRow(string displayName, GameInputAction action, int bindingIndex)
        {
            if (contentRoot == null)
                return;

            string objectName = "Binding_" + displayName.Replace(" ", string.Empty);
            if (contentRoot.Find(objectName) != null)
                return;

            var rowObject = new GameObject(objectName, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowObject.transform.SetParent(contentRoot, false);
            ((RectTransform)rowObject.transform).sizeDelta = new Vector2(600f, 48f);

            LayoutElement element = rowObject.GetComponent<LayoutElement>();
            element.preferredHeight = 48f;
            element.minHeight = 48f;

            HorizontalLayoutGroup layout = rowObject.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 20f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;

            TMP_Text actionText = CreateRuntimeText("Action", rowObject.transform, displayName);
            Button button=ButtonTemplate.Create(buttonTemplate,rowObject.transform,"RebindButton",out TMP_Text bindingText);
            bindingText.text="Unassigned";
            bindingText.alignment = TextAlignmentOptions.Center;
            RectTransform textRect = bindingText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var row = rowObject.AddComponent<ControlRebindButtonUI>();
            row.Configure(action, bindingIndex, displayName, actionText, bindingText, button);
        }

        private void EnsureTabletBinding()
        {
            if(!contentRoot)return;
            var old=contentRoot.Find("Binding_ConstructionMenu");
            var tablet=contentRoot.Find("Binding_Tablet");
            if(old && !tablet) { old.name="Binding_Tablet";tablet=old; }
            else if(old)old.gameObject.SetActive(false);
            EnsureRuntimeBindingRow("Tablet",GameInputAction.Construction,0);
            tablet=contentRoot.Find("Binding_Tablet");
            if(tablet)tablet.GetComponent<ControlRebindButtonUI>().SetDisplayName("Tablet");
        }
        public void OrganizeSections()
        {
            if(!contentRoot) return;
            Transform Header(string name,string label)
            {
                var existing=contentRoot.Find(name); if(existing){existing.GetComponent<TMP_Text>().text=label;return existing;}
                var text=CreateRuntimeText(name,contentRoot,label);
                text.fontStyle=FontStyles.Bold; text.color=new Color(.65f,.85f,1); text.raycastTarget=false;
                var layout=text.gameObject.AddComponent<LayoutElement>(); layout.minHeight=layout.preferredHeight=52;
                return text.transform;
            }
            void Help(string name,string label,float height)
            {
                var item=Header(name,label);item.SetAsLastSibling();
                var text=item.GetComponent<TMP_Text>();text.fontStyle=FontStyles.Normal;text.fontSize=20;
                var layout=item.GetComponent<LayoutElement>();layout.minHeight=layout.preferredHeight=height;
            }
            Header("NormalControlsHeader",T("NORMAL CONTROLS","CONTROLES NORMALES")).SetAsFirstSibling();
            foreach(var name in new[]{"BuildMoveForward","BuildMoveBackward","BuildMoveLeft","BuildMoveRight","BuildJump","BuildSprint"})
            {
                var obsolete=contentRoot.Find("Binding_"+name);if(obsolete)obsolete.gameObject.SetActive(false);
            }
            EnsureTabletBinding();
            contentRoot.Find("Binding_Tablet").SetAsLastSibling();
            Help("NormalPointerHelp",T("Move mouse: camera · Right click: toggle aiming","Mover ratón: cámara · Clic derecho: activar / desactivar apuntado"),60);
            Help("BankInteractionHelp",T("{0} near an ATM: deposit all cash", "{0} cerca de un cajero: ingresar todo el efectivo",GameInput.GetBindingDisplayString(GameInputAction.Interact,0)),48);
            Header("ConstructionControlsHeader",T("CONSTRUCTION","CONSTRUCCIÓN")).SetAsLastSibling();
            void Row(string name,GameInputAction action,int binding)
            {
                EnsureRuntimeBindingRow(name,action,binding);
                contentRoot.Find("Binding_"+name.Replace(" ",string.Empty)).SetAsLastSibling();
            }
            Row("Rotate Building",GameInputAction.BuildRotate,0);
            Row("Build or Buy Property",GameInputAction.BuildOrBuy,0);
            Row("Demolish Building",GameInputAction.BuildDemolish,0);
            Row("Build Cursor (hold)",GameInputAction.SwitchTarget,1);
            Row("Build Preview Distance",GameInputAction.BuildDistance,0);
            Row("Cancel Placement",GameInputAction.BuildCancel,0);
            Help("ConstructionGestureHelp",T("Left click: place / sell\nHold and drag: walls / floor rectangles\nMove back: reduce · Release: build\n{0}: exit construction", "Clic izquierdo: colocar / vender\nArrastrar: paredes / rectángulos de suelo\nRetroceder: reducir · Soltar: construir\n{0}: salir de construcción",GameInput.GetBindingDisplayString(GameInputAction.Pause,0)),132);
            Header("DrivingControlsHeader",T("DRIVING","CONDUCCIÓN")).SetAsLastSibling();
            Help("DrivingControlsHelp",T("Driving controls will be available when driving is added.","Los controles de conducción estarán disponibles al añadir vehículos."),80);
            var help=contentRoot.Find("ConstructionControlsHelp");if(help)help.gameObject.SetActive(false);
            foreach(var row in contentRoot.GetComponentsInChildren<ControlRebindButtonUI>(true))row.RefreshLayout();
        }

        private static TMP_Text CreateRuntimeText(string objectName, Transform parent, string value)
        {
            var textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);
            TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
            text.text = value;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 24f;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.color = Color.white;
            return text;
        }

        private void OnDestroy()
        {
            if (backButton != null)
                backButton.onClick.RemoveListener(Close);

            if (resetButton != null)
                resetButton.onClick.RemoveListener(ResetBindings);
        }
        private void OnEnable()=>JuegoCriminal.Localization.GameLanguage.Changed+=OrganizeSections;
        private void OnDisable()=>JuegoCriminal.Localization.GameLanguage.Changed-=OrganizeSections;

        public void Open()
        {
            OrganizeSections();
            if (transform.parent != null)
            {
                var videoMenu = transform.parent.GetComponentInChildren<VideoMenuUI>(true);
                if (videoMenu != null) videoMenu.Close();
            }
            panelRoot.SetActive(true);
            RefreshRows();
            GetComponentInParent<OptionsPanelNavigation>()?.RaiseNavigation();
        }

        public void Close()
        {
            panelRoot.SetActive(false);
        }

        public void ResetBindings()
        {
            GameInput.ResetBindingOverrides();
            RefreshRows();
        }

        private void RefreshRows()
        {
            ControlRebindButtonUI[] rows = panelRoot.GetComponentsInChildren<ControlRebindButtonUI>(true);

            for (int i = 0; i < rows.Length; i++)
                rows[i].Refresh();
        }

#if UNITY_EDITOR
        [ContextMenu("Create Default Keyboard Binding Rows")]
        private void CreateDefaultKeyboardBindingRows()
        {
            EnsureScrollableContent();
            if (contentRoot == null)
                return;

            EnsureLayout(contentRoot.gameObject);

            CreateRow("Move Forward", GameInputAction.Move, 2);
            CreateRow("Move Backward", GameInputAction.Move, 4);
            CreateRow("Move Left", GameInputAction.Move, 6);
            CreateRow("Move Right", GameInputAction.Move, 8);
            CreateRow("Jump", GameInputAction.Jump, 0);
            CreateRow("Sprint", GameInputAction.Sprint, 0);
            CreateRow("Interact", GameInputAction.Interact, 0);
            CreateRow("Pause", GameInputAction.Pause, 0);
            CreateRow("Switch Target", GameInputAction.SwitchTarget, 1);
            CreateRow("Switch Shoulder", GameInputAction.SwitchShoulder, 1);
            CreateRow("Inventory", GameInputAction.Inventory, 0);
            CreateRow("Crouch", GameInputAction.Crouch, 1);
            CreateRow("Rotate Inventory Item", GameInputAction.RotateInventory, 0);
            CreateRow("Tablet", GameInputAction.Construction, 0);
            CreateRow("Rotate Building", GameInputAction.BuildRotate, 0);
            OrganizeSections();

            UnityEditor.EditorUtility.SetDirty(this);
        }

        private void EnsureScrollableContent()
        {
            RectTransform panel = transform as RectTransform;
            if (panel == null)
                return;

            Transform existingScrollView = panel.Find("ControlsScrollView");
            if (existingScrollView != null)
            {
                ScrollRect existingScrollRect = existingScrollView.GetComponent<ScrollRect>();
                if (existingScrollRect != null && existingScrollRect.content != null)
                {
                    contentRoot = existingScrollRect.content;
                    return;
                }
            }

            var scrollObject = new GameObject(
                "ControlsScrollView",
                typeof(RectTransform),
                typeof(Image),
                typeof(ScrollRect));
            UnityEditor.Undo.RegisterCreatedObjectUndo(scrollObject, "Create controls scroll view");
            scrollObject.transform.SetParent(panel, false);

            RectTransform scrollRectTransform = (RectTransform)scrollObject.transform;
            scrollRectTransform.anchorMin = Vector2.zero;
            scrollRectTransform.anchorMax = Vector2.one;
            scrollRectTransform.offsetMin = new Vector2(30f, 90f);
            scrollRectTransform.offsetMax = new Vector2(-30f, -90f);

            Image background = scrollObject.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.18f);

            var viewportObject = new GameObject(
                "Viewport",
                typeof(RectTransform),
                typeof(Image),
                typeof(RectMask2D));
            viewportObject.transform.SetParent(scrollObject.transform, false);

            RectTransform viewport = (RectTransform)viewportObject.transform;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(10f, 10f);
            viewport.offsetMax = new Vector2(-10f, -10f);

            Image viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.01f);

            RectTransform previousContent = contentRoot;
            bool previousContentIsPanel = previousContent == null || previousContent == panel;

            if (previousContentIsPanel)
            {
                var contentObject = new GameObject("Content", typeof(RectTransform));
                contentObject.transform.SetParent(viewport, false);
                contentRoot = (RectTransform)contentObject.transform;

                for (int i = panel.childCount - 1; i >= 0; i--)
                {
                    Transform child = panel.GetChild(i);
                    if (child != scrollObject.transform && child.name.StartsWith("Binding_"))
                        UnityEditor.Undo.SetTransformParent(child, contentRoot, "Move binding row to scroll view");
                }
            }
            else
            {
                UnityEditor.Undo.SetTransformParent(previousContent, viewport, "Move controls content to scroll view");
                contentRoot = previousContent;
            }

            contentRoot.anchorMin = new Vector2(0f, 1f);
            contentRoot.anchorMax = new Vector2(1f, 1f);
            contentRoot.pivot = new Vector2(0.5f, 1f);
            contentRoot.anchoredPosition = Vector2.zero;
            contentRoot.sizeDelta = Vector2.zero;

            ScrollRect scrollRect = scrollObject.GetComponent<ScrollRect>();
            scrollRect.viewport = viewport;
            scrollRect.content = contentRoot;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 30f;

            UnityEditor.Undo.RecordObject(this, "Assign controls scroll content");
            UnityEditor.EditorUtility.SetDirty(this);
        }

        private void CreateRow(string displayName, GameInputAction action, int bindingIndex)
        {
            string objectName = "Binding_" + displayName.Replace(" ", string.Empty);
            if (contentRoot.Find(objectName) != null)
                return;

            var rowObject = new GameObject(
                objectName,
                typeof(RectTransform),
                typeof(HorizontalLayoutGroup),
                typeof(LayoutElement));
            UnityEditor.Undo.RegisterCreatedObjectUndo(rowObject, "Create control binding row");
            rowObject.transform.SetParent(contentRoot, false);

            var rowRect = (RectTransform)rowObject.transform;
            rowRect.sizeDelta = new Vector2(600f, 48f);

            var layoutElement = rowObject.GetComponent<LayoutElement>();
            layoutElement.preferredHeight = 48f;
            layoutElement.minHeight = 48f;

            var layout = rowObject.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 20f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;

            TMP_Text actionText = CreateText("Action", rowObject.transform, displayName);
            Button button = CreateButton(rowObject.transform, out TMP_Text bindingText);

            var row = rowObject.AddComponent<ControlRebindButtonUI>();
            row.Configure(action, bindingIndex, displayName, actionText, bindingText, button);
        }

        private TMP_Text CreateText(string objectName, Transform parent, string value)
        {
            var textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);

            var text = textObject.GetComponent<TextMeshProUGUI>();
            text.text = value;
            text.fontSize = 24f;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.color = Color.white;
            return text;
        }

        private Button CreateButton(Transform parent, out TMP_Text bindingText)
        {
            var button=ButtonTemplate.Create(buttonTemplate,parent,"RebindButton",out bindingText);
            bindingText.text="Unassigned";
            bindingText.alignment = TextAlignmentOptions.Center;

            RectTransform textRect = bindingText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            return button;
        }

        private void EnsureLayout(GameObject target)
        {
            var layout = target.GetComponent<VerticalLayoutGroup>();
            if (layout == null)
                layout = UnityEditor.Undo.AddComponent<VerticalLayoutGroup>(target);

            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            var fitter = target.GetComponent<ContentSizeFitter>();
            if (fitter == null)
                fitter = UnityEditor.Undo.AddComponent<ContentSizeFitter>(target);

            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ControlRebindButtonUI[] existingRows = target.GetComponentsInChildren<ControlRebindButtonUI>(true);
            for (int i = 0; i < existingRows.Length; i++)
            {
                LayoutElement rowLayout = existingRows[i].GetComponent<LayoutElement>();
                if (rowLayout == null)
                    rowLayout = UnityEditor.Undo.AddComponent<LayoutElement>(existingRows[i].gameObject);

                rowLayout.preferredHeight = 48f;
                rowLayout.minHeight = 48f;
            }
        }
#endif
    }
}
