#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using JuegoCriminal.Construction;
using JuegoCriminal.Core;
using JuegoCriminal.UI;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RoomHUDReflectionValidation
{
    static void Check(bool value,string label){if(!value)throw new Exception(label);Debug.Log("ROOM_HUD_PASS "+label);}
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        RoomUse Type(params RoomUse[] furniture){var scores=new Dictionary<RoomUse,int>();foreach(var use in furniture){scores.TryGetValue(use,out int n);scores[use]=n+1;}return RoomUseAnalysis.Classify(scores);}
        Check(Type()==RoomUse.None,"Empty room");
        foreach(var use in new[]{RoomUse.Living,RoomUse.Shop,RoomUse.Bathroom,RoomUse.Bedroom,RoomUse.Kitchen,RoomUse.Dining})
            Check(Type(use)==use,"Single furniture use "+use);
        Check(Type(RoomUse.Living,RoomUse.Dining,RoomUse.Kitchen)==(RoomUse.Living|RoomUse.Dining|RoomUse.Kitchen),"Compatible open plan");
        Check(Type(RoomUse.Shop,RoomUse.Bathroom)==RoomUse.Indeterminate,"Incompatible mixture");
        Check(Type(RoomUse.Bathroom,RoomUse.Bathroom,RoomUse.Bedroom)==RoomUse.Bathroom,"Clear predominant use");
        var data=TabletLayout.Rect("Data",null,Vector2.zero,new Vector2(228,156));
        var label=TabletLayout.CreateRoomAnnex(data);
        Check(label.transform.parent.parent==data && ((RectTransform)label.transform.parent).anchoredPosition.y<-156,"Annex sits below data panel");
        Check(!label.raycastTarget,"Annex does not intercept clicks");
        ReflectionZone Zone(string name,Vector3 position){var z=new GameObject(name).AddComponent<ReflectionZone>();z.ConfigureRoom(new Bounds(position,new Vector3(4,7,4)),position);return z;}
        var current=Zone("Current",Vector3.zero);var adjacent=Zone("Adjacent",Vector3.right*4);var upstairs=Zone("Upstairs",Vector3.up*7);
        var observers=new[]{Vector3.zero};var occupied=new[]{current};
        Check(ReflectionQualityController.SelectionScore(current,observers,occupied)<ReflectionQualityController.SelectionScore(adjacent,observers,occupied),"Current room first");
        Check(ReflectionQualityController.SelectionScore(adjacent,observers,occupied)<ReflectionQualityController.SelectionScore(upstairs,observers,occupied),"Adjacent storey room before upstairs");
        Check(ReflectionQualityController.ZoneBudgetFor(0)==0&&ReflectionQualityController.ZoneBudgetFor(1)==3&&ReflectionQualityController.ZoneBudgetFor(3)==7,"Bounded quality budgets");
        Debug.Log("ROOM_HUD_REFLECTION_VALIDATION_OK");
    }
}
#endif
