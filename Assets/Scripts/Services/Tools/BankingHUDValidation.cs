#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using JuegoCriminal.Construction;
using JuegoCriminal.Interaction;
using JuegoCriminal.Player;
using JuegoCriminal.Services;
using JuegoCriminal.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class BankingHUDValidation
{
    public static void Run()
    {
        var report=new List<string>();
        void Check(bool ok,string label)
        {
            report.Add((ok?"PASS ":"FAIL ")+label);
            File.WriteAllLines("Documentation/BankingHUDValidation.txt",report);
            if(!ok)throw new Exception(label);
        }
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var services=new GameObject("Isolated banking test - no disk saves");
        var save=services.AddComponent<SaveService>();var economy=services.AddComponent<EconomyService>();
        typeof(EconomyService).GetField("_save",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(economy,save);
        Check(!economy.TryDepositCash(10),"No deposit without a loaded game");
        save.SetCurrent(new SaveData{slotId=1});
        Check(economy.Money==1000 && economy.BankMoney==0,"New game starts with cash 1000 and bank 0");
        int cashEvents=0,bankEvents=0;
        economy.OnMoneyChanged+=_=>cashEvents++;economy.OnBankMoneyChanged+=_=>bankEvents++;
        Check(!economy.TryDepositCash(-1)&&!economy.TryDepositCash(0)&&!economy.TryDepositCash(1001),"Invalid deposits rejected");
        Check(economy.Money==1000&&economy.BankMoney==0&&cashEvents==0&&bankEvents==0,"Rejected deposits have no side effects");
        Check(economy.TryDepositCash(1000)&&economy.Money==0&&economy.BankMoney==1000,"Deposit transfers cash atomically");
        Check(cashEvents==1&&bankEvents==1,"Both balances notify exactly once");
        Check(!economy.TryDepositCash(1000)&&!economy.TrySpend(1),"Cannot duplicate deposits or spend bank as cash");
        economy.AddMoney(250);
        Check(economy.LoseCashOnDeath()==250&&economy.Money==0&&economy.BankMoney==1000,"Future death hook only removes cash");
        save.SetCurrent(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save.Current)));
        Check(economy.Money==0&&economy.BankMoney==1000,"Save JSON roundtrip preserves both balances");
        save.SetCurrent(JsonUtility.FromJson<SaveData>("{\"version\":7,\"slotId\":1,\"money\":742}"));
        Check(economy.Money==742&&economy.BankMoney==0&&save.Current.version==8,"Legacy saves preserve cash and initialize bank");
        save.SetCurrent(new SaveData{slotId=1,money=1000,bankMoney=int.MaxValue-500});
        Check(!economy.TryDepositCash(1000)&&economy.Money==1000&&economy.BankMoney==int.MaxValue-500,"Overflow rejected without losing cash");
        save.SetCurrent(new SaveData{slotId=1});

        var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/ConstructionUI.prefab"));
        var view=root.GetComponent<BuildMenuView>();var hud=root.GetComponent<PlayerStatusHUD>();
        Check(hud&&hud.cashText&&hud.reticle,"Authored HUD references exist");
        var rect=hud.reticle.rectTransform;
        Check(rect.anchorMin==Vector2.one*.5f&&rect.anchorMax==Vector2.one*.5f&&rect.anchoredPosition==Vector2.zero&&!hud.reticle.raycastTarget,"Reticle centered and does not block clicks");
        Check(view.contextPrompt.rectTransform.anchoredPosition.y>hud.cashText.rectTransform.anchoredPosition.y+34,"Cash and property prompt occupy separate rows");
        var camera=new GameObject("Reticle test camera").AddComponent<Camera>();
        var enemy=GameObject.CreatePrimitive(PrimitiveType.Cube);enemy.transform.position=Vector3.forward*5;var marker=enemy.AddComponent<EnemyTarget>();
        Physics.SyncTransforms();Check(hud.reticle.IsHostileAtCenter(camera,null),"Enemy detected at screen centre");
        marker.hostile=false;Check(!hud.reticle.IsHostileAtCenter(camera,null),"Non-hostile marker does not turn dot red");marker.hostile=true;
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=Vector3.forward*2;
        Physics.SyncTransforms();Check(!hud.reticle.IsHostileAtCenter(camera,null),"Walls occlude enemy detection");
        Check(hud.reticle.IsHostileAtCenter(camera,wall.transform),"Player-owned collider excluded from aiming");
        Object.DestroyImmediate(enemy);Object.DestroyImmediate(wall);

        var atm=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BankingHUDSetup.ATMPath)).GetComponent<BankATM>();
        var actor=new GameObject("ATM actor").transform;actor.position=new Vector3(0,0,2);
        Physics.SyncTransforms();Check(atm.CanReach(actor),"ATM reachable from its front");
        Check(atm.TryDeposit(actor)&&economy.Money==0&&economy.BankMoney==1000,"Real ATM prefab deposits all cash");
        Check(!atm.TryDeposit(actor),"Repeated ATM use cannot create money");
        economy.AddMoney(100);actor.position=Vector3.forward*10;
        Check(!atm.TryDeposit(actor)&&economy.Money==100,"Distance prevents remote deposits");
        actor.position=Vector3.forward*2;
        wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=new Vector3(0,1,1);wall.transform.localScale=new Vector3(3,3,.2f);
        Physics.SyncTransforms();Check(!atm.TryDeposit(actor)&&economy.Money==100,"Cannot use ATM through a wall");
        Check(atm.promptPrefab&&atm.promptAnchor,"ATM interaction prompt and model replacement anchor authored");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        Debug.Log("BANKING_HUD_VALIDATION_OK checks="+report.Count);
    }
}
#endif
