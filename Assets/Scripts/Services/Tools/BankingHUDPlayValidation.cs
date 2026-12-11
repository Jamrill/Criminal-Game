#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;
using JuegoCriminal.Interaction;
using JuegoCriminal.Localization;
using JuegoCriminal.Player;
using JuegoCriminal.Services;
using JuegoCriminal.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

[InitializeOnLoad]
public static class BankingHUDPlayValidation
{
    const string Key="BankingHUDPlayValidation";
    static int phase;static double next,deadline;
    static EconomyService economy;static BankATM atm;static Transform actor;
    static BuildMenuView view;static PlayerStatusHUD hud;static Camera camera;
    static readonly List<string> report=new();
    static BankingHUDPlayValidation(){if(SessionState.GetBool(Key,false))Hook();}
    static void Hook()
    {
        EditorApplication.update-=Tick;EditorApplication.update+=Tick;
        EditorApplication.playModeStateChanged-=State;EditorApplication.playModeStateChanged+=State;
    }
    public static void Start()
    {
        SessionState.SetBool(Key+".hadLocale",PlayerPrefs.HasKey(GameLanguage.PreferenceKey));
        SessionState.SetInt(Key+".locale",PlayerPrefs.GetInt(GameLanguage.PreferenceKey));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("Isolated banking test - no disk saves").AddComponent<StandalonePreviewScene>();
        SessionState.SetBool(Key,true);SessionState.SetInt(Key+".result",1);Hook();EditorApplication.EnterPlaymode();
    }
    static void State(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false))return;
        if(state==PlayModeStateChange.EnteredPlayMode){phase=0;next=EditorApplication.timeSinceStartup+1;deadline=next+60;report.Clear();}
        if(state==PlayModeStateChange.EnteredEditMode)
        {
            if(SessionState.GetBool(Key+".hadLocale",false))PlayerPrefs.SetInt(GameLanguage.PreferenceKey,SessionState.GetInt(Key+".locale",0));
            else PlayerPrefs.DeleteKey(GameLanguage.PreferenceKey);
            PlayerPrefs.Save();SessionState.SetBool(Key,false);EditorApplication.update-=Tick;EditorApplication.playModeStateChanged-=State;
            EditorApplication.Exit(SessionState.GetInt(Key+".result",1));
        }
    }
    static void Check(bool ok,string label)
    {
        report.Add((ok?"PASS ":"FAIL ")+label);File.WriteAllLines("Documentation/BankingHUDPlayValidation.txt",report);
        if(!ok)throw new Exception(label);
    }
    static void Tick()
    {
        if(!EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.timeSinceStartup<next)return;
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Banking validation timeout");
            next=EditorApplication.timeSinceStartup+.8;
            switch(phase++)
            {
                case 0:
                    economy=Bootstrapper.Instance.EconomyService;
                    Bootstrapper.Instance.SaveService.SetCurrent(new SaveData{slotId=1});
                    actor=new GameObject("Local player fixture").transform;actor.gameObject.AddComponent<LocalPlayerMarker>();actor.position=Vector3.forward*2;
                    atm=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BankingHUDSetup.ATMPath)).GetComponent<BankATM>();
                    view=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/ConstructionUI.prefab")).GetComponent<BuildMenuView>();
                    view.EnsureTablet();view.menu.SetActive(true);view.hud.SetActive(false);hud=view.GetComponent<PlayerStatusHUD>();
                    camera=new GameObject("Main Camera").AddComponent<Camera>();camera.tag="MainCamera";
                    camera.transform.position=new Vector3(3,2.7f,5);camera.transform.LookAt(Vector3.up*1.1f);
                    var light=new GameObject("Test daylight").AddComponent<Light>();light.type=LightType.Directional;light.intensity=2;light.transform.rotation=Quaternion.Euler(45,-30,0);
                    var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(0,-.1f,0);floor.transform.localScale=new Vector3(15,.2f,15);
                    GameLanguage.Set(GameLocale.Spanish);break;
                case 1:
                    Check(atm.GetComponent<InteractableObject>().CanInteract(),"Runtime ATM enables nearby player interaction");
                    Check(atm.GetComponent<InteractableObject>().GetInteractionText().Contains("Ingresar"),"ATM Spanish prompt includes deposit action");
                    Check(hud.cashText.text.Contains("En mano")&&hud.cashText.text.Contains(string.Format("{0:N0}",1000)),"Cash readout initialized and localized");
                    Capture("Documentation/BankingHUDPreview.png");
                    atm.GetComponent<InteractableObject>().Interact(actor);break;
                case 2:
                    Check(economy.Money==0&&economy.BankMoney==1000,"Actual interaction listener transfers balance in Play");
                    Check(view.tablet.bankText.text.Contains(string.Format("{0:N0}",1000)),"Tablet refreshes bank balance after deposit");
                    Check(atm.GetComponent<InteractableObject>().GetInteractionText().Contains("Ingresados"),"ATM confirms completed deposit");
                    Check(!atm.GetComponent<InteractableObject>().CanInteract(),"Empty wallet prevents duplicate interaction");
                    GameLanguage.Set(GameLocale.English);break;
                case 3:
                    Check(hud.cashText.text.Contains("Cash")&&view.tablet.bankText.text.Contains("Bank balance"),"Cash and bank update language live");
                    economy.AddMoney(100);break;
                case 4:
                    Check(atm.GetComponent<InteractableObject>().CanInteract(),"ATM re-enables when cash is earned");
                    Check(economy.LoseCashOnDeath()==100&&economy.BankMoney==1000,"Death integration hook leaves bank intact in Play");
                    Check(!hud.reticle.gameObject.activeSelf,"Dot hidden while cursor belongs to menus");
                    Debug.Log("BANKING_HUD_PLAY_VALIDATION_OK checks="+report.Count);
                    SessionState.SetInt(Key+".result",0);EditorApplication.ExitPlaymode();break;
            }
        }
        catch(Exception e)
        {
            Debug.LogException(e);report.Add(e.ToString());File.WriteAllLines("Documentation/BankingHUDPlayValidation.txt",report);
            SessionState.SetInt(Key+".result",1);EditorApplication.ExitPlaymode();
        }
    }
    static void Capture(string path)
    {
        // Batch mode cannot lock the desktop cursor. Show just these graphics
        // for the capture; runtime visibility is checked separately above.
        hud.cashText.gameObject.SetActive(true);hud.reticle.gameObject.SetActive(true);
        var prompt=Object.Instantiate(atm.promptPrefab);
        prompt.AttachDirectBillboard(atm.transform,camera);
        prompt.transform.position=Vector3.up*2.5f;prompt.transform.forward=(prompt.transform.position-camera.transform.position).normalized;
        prompt.SetText(atm.GetComponent<InteractableObject>().GetInteractionText());
        var canvas=view.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=.5f;
        var target=new RenderTexture(1600,1000,24);target.Create();camera.targetTexture=target;
        Canvas.ForceUpdateCanvases();camera.Render();var old=RenderTexture.active;RenderTexture.active=target;
        var texture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());
        Object.Destroy(texture);RenderTexture.active=old;camera.targetTexture=null;target.Release();Object.Destroy(target);Object.Destroy(prompt.gameObject);
    }
}
#endif
