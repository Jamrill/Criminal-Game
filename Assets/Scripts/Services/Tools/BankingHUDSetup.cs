#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;
using JuegoCriminal.Interaction;
using JuegoCriminal.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class BankingHUDSetup
{
    public const string ATMPath="Assets/Prefabs/Interaction/ATM.prefab",PromptPath="Assets/Prefabs/UI/ATM_Prompt.prefab";
    const string UIPath="Assets/Prefabs/UI/ConstructionUI.prefab",World="Assets/Scenes/10_World_City.unity";
    public static void Apply()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Close Play first");
        string backup="Documentation/BankingHUDBackup/"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");Directory.CreateDirectory(backup);
        foreach(string path in new[]{UIPath,World})File.Copy(path,backup+"/"+Path.GetFileName(path));
        Directory.CreateDirectory("Assets/Prefabs/Interaction");Directory.CreateDirectory("Assets/Materials/ATM");AssetDatabase.Refresh();
        var root=PrefabUtility.LoadPrefabContents(UIPath);
        try{root.GetComponent<BuildMenuView>().EnsureTablet();PrefabUtility.SaveAsPrefabAsset(root,UIPath);}
        finally{PrefabUtility.UnloadPrefabContents(root);}
        if(!AssetDatabase.LoadAssetAtPath<WorldPromptUI>(PromptPath))
        {
            root=PrefabUtility.LoadPrefabContents("Assets/Prefabs/UI/Text_Prefab.prefab");
            try
            {
                root.name="ATM_Prompt";
                var prompt=root.GetComponent<WorldPromptUI>();var serialized=new SerializedObject(prompt);
                foreach(string name in new[]{"iconImage","secondIconImage"})
                {var icon=serialized.FindProperty(name).objectReferenceValue as Component;if(icon)icon.gameObject.SetActive(false);}
                var label=(TMP_Text)serialized.FindProperty("promptText").objectReferenceValue;
                label.text="E · Ingresar efectivo";label.fontSize=.55f;label.enableAutoSizing=true;label.fontSizeMin=.35f;label.fontSizeMax=.55f;
                label.alignment=TextAlignmentOptions.Center;label.rectTransform.sizeDelta=new Vector2(8,1);label.rectTransform.anchoredPosition=Vector2.zero;
                var background=root.transform.Find("Background");if(background){background.localScale=new Vector3(8,1,1);((RectTransform)background).anchoredPosition=Vector2.zero;}
                PrefabUtility.SaveAsPrefabAsset(root,PromptPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        if(!AssetDatabase.LoadAssetAtPath<BankATM>(ATMPath))
        {
            Material Mat(string name,Color colour)
            {
                string path="Assets/Materials/ATM/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.SetColor("_BaseColor",colour);mat.SetFloat("_Smoothness",.3f);AssetDatabase.CreateAsset(mat,path);}return mat;
            }
            var shell=Mat("ATM_Shell",new Color(.08f,.1f,.12f));var screen=Mat("ATM_Screen",new Color(.12f,.65f,.56f));
            root=new GameObject("ATM_Prototype");
            try
            {
                var collider=root.AddComponent<BoxCollider>();collider.center=new Vector3(0,1.05f,0);collider.size=new Vector3(1.2f,2.1f,.7f);
                void Cube(string name,Vector3 p,Vector3 scale,Material material)
                {
                    var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(root.transform,false);go.transform.localPosition=p;go.transform.localScale=scale;
                    go.GetComponent<Renderer>().sharedMaterial=material;Object.DestroyImmediate(go.GetComponent<Collider>());
                }
                Cube("Model_ReplaceWithBlender",new Vector3(0,1.05f,0),new Vector3(1.2f,2.1f,.7f),shell);
                Cube("Screen",new Vector3(0,1.5f,.37f),new Vector3(.85f,.6f,.04f),screen);
                Cube("CashSlot",new Vector3(0,.83f,.38f),new Vector3(.62f,.08f,.05f),screen);
                var sign=new GameObject("ATM_Label",typeof(TextMeshPro));sign.transform.SetParent(root.transform,false);sign.transform.localPosition=new Vector3(0,1.95f,.37f);sign.transform.localRotation=Quaternion.Euler(0,180,0);
                var text=sign.GetComponent<TextMeshPro>();text.font=TMP_Settings.defaultFontAsset;text.text="ATM";text.fontSize=2;text.alignment=TextAlignmentOptions.Center;text.rectTransform.sizeDelta=new Vector2(1,.25f);
                var anchor=new GameObject("InteractionPoint").transform;anchor.SetParent(root.transform,false);anchor.localPosition=new Vector3(0,1.5f,.45f);
                var atm=root.AddComponent<BankATM>();atm.promptPrefab=AssetDatabase.LoadAssetAtPath<WorldPromptUI>(PromptPath);atm.promptAnchor=anchor;
                // Keep prompt references in the prefab as well as runtime setup.
                var io=new SerializedObject(root.GetComponent<InteractableObject>());io.FindProperty("promptPrefab").objectReferenceValue=atm.promptPrefab;io.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root,ATMPath);
            }
            finally{Object.DestroyImmediate(root);}
        }
        var scene=EditorSceneManager.OpenScene(World);Physics.SyncTransforms();
        if(!Object.FindObjectsByType<BankATM>(FindObjectsInactive.Include,FindObjectsSortMode.None).Any(a=>a.gameObject.scene==scene))
        {
            var context=Object.FindAnyObjectByType<SceneContext>();if(!context || !context.playerSpawn)throw new Exception("Missing player spawn");
            Vector3 origin=context.playerSpawn.position;bool placed=false;
            foreach(var offset in new[]{new Vector3(3,0,4),new Vector3(-3,0,4),new Vector3(5,0,0),new Vector3(-5,0,0),new Vector3(0,0,-5)})
            {
                var hits=Physics.RaycastAll(origin+offset+Vector3.up*3,Vector3.down,30,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance);
                foreach(var hit in hits)
                {
                    if(hit.normal.y<.8f)continue;Vector3 position=hit.point+Vector3.up*.015f;
                    if(Physics.CheckBox(position+Vector3.up*1.05f,new Vector3(.65f,.95f,.65f),Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                    var go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ATMPath),scene);
                    go.transform.position=position;var facing=origin-position;facing.y=0;go.transform.rotation=Quaternion.LookRotation(facing);
                    Debug.Log("ATM_PLACED position="+position+" near spawn="+origin);placed=true;break;
                }
                if(placed)break;
            }
            if(!placed)throw new Exception("No safe floor beside spawn for ATM; prefab created but scene unchanged");
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();Debug.Log("BANKING_HUD_SETUP_OK backup="+backup);
        BankingHUDValidation.Run();
    }
}
#endif
