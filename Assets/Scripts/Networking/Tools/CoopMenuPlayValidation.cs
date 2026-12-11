#if UNITY_EDITOR
using System;
using JuegoCriminal.Core;
using JuegoCriminal.Networking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
[InitializeOnLoad] public static class CoopMenuPlayValidation
{
    const string Key="CoopMenuPlayValidation";
    static double deadline,next;static int phase;
    static CoopMenuPlayValidation(){if(SessionState.GetBool(Key,false))Hook();}
    static void Hook(){EditorApplication.update-=Tick;EditorApplication.update+=Tick;EditorApplication.playModeStateChanged-=State;EditorApplication.playModeStateChanged+=State;}
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        new GameObject("Isolated UI test").AddComponent<StandalonePreviewScene>();
        SessionState.SetBool(Key,true);SessionState.SetInt(Key+".result",1);Hook();EditorApplication.EnterPlaymode();
    }
    static void State(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode){phase=0;next=EditorApplication.timeSinceStartup+2;deadline=next+40;}
        if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key,false))
        {SessionState.SetBool(Key,false);EditorApplication.update-=Tick;EditorApplication.playModeStateChanged-=State;EditorApplication.Exit(SessionState.GetInt(Key+".result",1));}
    }
    static void Check(bool value,string name){if(!value)throw new Exception(name);Debug.Log("COOP_UI_PASS: "+name);}
    static void Tick()
    {
        if(!EditorApplication.isPlaying||EditorApplication.isCompiling)return;
        if(deadline==0){phase=0;next=EditorApplication.timeSinceStartup+3;deadline=next+40;return;}
        if(EditorApplication.timeSinceStartup<next)return;
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException();next=EditorApplication.timeSinceStartup+1;
            switch(phase++)
            {
                case 0:CoopMenuUI.Open();break;
                case 1:
                    var ui=UnityEngine.Object.FindAnyObjectByType<CoopMenuUI>();var panel=ui.transform.Find("Coop panel");
                    Check(panel.Find("Host").gameObject.activeInHierarchy&&panel.Find("Join").gameObject.activeInHierarchy,"Coop offers host and join");
                    panel.Find("Join").GetComponent<Button>().onClick.Invoke();break;
                case 2:
                    var join=UnityEngine.Object.FindAnyObjectByType<CoopMenuUI>();
                    Check(join.GetComponentInChildren<TMP_InputField>().gameObject.activeInHierarchy,"Join page exposes a code input");
                    Check(!SteamCoopSession.Instance.Initialized,"Opening the menu does not require Steam initialization");
                    Check(join.GetComponent<CanvasGroup>().blocksRaycasts,"Modal menu blocks underlying controls");
                    Capture(join);break;
                case 3:
                    var menu=UnityEngine.Object.FindAnyObjectByType<CoopMenuUI>();menu.transform.Find("Coop panel/Back").GetComponent<Button>().onClick.Invoke();
                    menu.transform.Find("Coop panel/Host").GetComponent<Button>().onClick.Invoke();break;
                case 4:
                    CoopInventoryValidation.Run();
                    Check(UnityEngine.Object.FindAnyObjectByType<CoopMenuUI>().transform.Find("Coop panel/Saved worlds").gameObject.activeInHierarchy,"Hosting offers saved cooperative worlds");
                    Debug.Log("COOP_MENU_PLAY_OK");SessionState.SetInt(Key+".result",0);EditorApplication.ExitPlaymode();break;
            }
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetInt(Key+".result",1);EditorApplication.ExitPlaymode();}
    }
    static void Capture(CoopMenuUI ui)
    {
        var camera=new GameObject("UI capture camera").AddComponent<Camera>();
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.1f,.12f);
        var target=new RenderTexture(1600,900,24);camera.targetTexture=target;
        var canvas=ui.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
        Canvas.ForceUpdateCanvases();camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
        var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1600,900),0,0);texture.Apply();
        System.IO.File.WriteAllBytes("Documentation/CoopJoinPreview.png",texture.EncodeToPNG());
        RenderTexture.active=previous;canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.worldCamera=null;camera.targetTexture=null;
        target.Release();UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(camera.gameObject);
    }
}
#endif
