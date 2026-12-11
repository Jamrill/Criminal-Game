#if UNITY_EDITOR
using System;
using System.Linq;
using JuegoCriminal.Core;
using JuegoCriminal.Inventory;
using JuegoCriminal.Networking;
using JuegoCriminal.Player;
using JuegoCriminal.Printing;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEngine;

public static class CoopInventoryValidation
{
    static void Check(bool value, string name) { if(!value)throw new Exception(name);Debug.Log("COOP_INVENTORY_PASS: "+name); }
    public static void Run()
    {
        var root=new GameObject("Isolated network inventory validation");
        var save=Bootstrapper.Instance?Bootstrapper.Instance.SaveService:root.AddComponent<SaveService>();
        var previous=save.Current;
        var coat=ScriptableObject.CreateInstance<ClothingItemDefinition>();
        var unavailable=ScriptableObject.CreateInstance<ClothingItemDefinition>();
        var serialized=new SerializedObject(coat);
        serialized.FindProperty("id").stringValue="validation:coat";
        serialized.FindProperty("equipmentSlot").intValue=(int)EquipmentSlot.Jacket;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        try
        {
            save.SetCurrent(new SaveData { gameMode="Coop", players=new[]{new PlayerSaveData {playerId="validation:one"},new PlayerSaveData {playerId="validation:two"}} });
            PlayerContext Make(string id)
            {
                var go=new GameObject(id);go.transform.SetParent(root.transform);
                var actor=go.AddComponent<PlayerContext>();actor.Initialize(id,false,null);
                var inventory=go.AddComponent<PlayerInventory>();if(inventory.Grid==null)inventory.SendMessage("Awake");
                return actor;
            }
            var first=Make("validation:one");var second=Make("validation:two");
            var bag=first.GetComponent<PlayerInventory>();
            Check(bag.TryAdd(coat),"Host grants an existing item");
            var item=bag.Grid.Placements.Single();
            bool Execute(PlayerContext actor,CoopInventoryCommand command)=>CoopInventoryCommands.Execute(JsonUtility.ToJson(command),actor);
            var move=new CoopInventoryCommand {operation="move",item=item.instanceId,x=2,y=0,rotation=1};
            Check(!Execute(second,move),"Another player cannot move the owner's item");
            Check(Execute(first,move)&&bag.Grid.Placements.Single().x==2,"Owner move is committed by host");
            move.x=999;Check(!Execute(first,move),"Out-of-bounds moves are rejected");
            Check(!Execute(first,new(){operation="add",item=coat.Id}),"Client cannot mint items");
            Check(!Execute(first,new(){operation="equip",item=unavailable.Id}),"Cannot equip an unowned item");
            Check(Execute(first,new(){operation="equip",item=coat.Id}),"Owned equipment is accepted");
            Check(!Execute(first,new(){operation="remove",item=item.instanceId}),"Equipped item cannot be deleted without unequipping");
            bag.SyncFromNetwork();
            Check(Execute(first,new(){operation="unequip",slot=(int)EquipmentSlot.Jacket}),"Unequip is committed by host");
            bag.SyncFromNetwork();
            Check(!bag.TryUnequip(EquipmentSlot.Jacket),"Empty equipment snapshot clears previously equipped items");
            int notifications=0;bag.Changed+=()=>notifications++;bag.SyncFromNetwork();
            Check(notifications==0,"Unchanged snapshots do not rebuild inventory UI");
            Check(save.GetInventoryPlacements(second.PlayerId).Count==0,"Other inventory remains isolated");
            if(Application.isPlaying)
            {
                var output=new GameObject("Single pickup");output.transform.SetParent(root.transform);
                var pickup=output.AddComponent<PrintedPartPickup>();int picked=0;
                pickup.Initialize(coat,null,"",0,()=>picked++);
                Check(pickup.TryPickUp(bag)&&!pickup.TryPickUp(second.GetComponent<PlayerInventory>())&&picked==1,"Concurrent pickup has one winner and one grant");
                CheckPrinter(root, first, second);
            }
            Debug.Log("COOP_INVENTORY_VALIDATION_OK");
        }
        finally
        {
            if(previous!=null)save.SetCurrent(previous);else save.InitEmptyInMemory();
            UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(coat);UnityEngine.Object.DestroyImmediate(unavailable);
        }
    }
    static void CheckPrinter(GameObject root, PlayerContext first, PlayerContext second)
    {
        var part=ScriptableObject.CreateInstance<PrintablePartDefinition>();
        try
        {
            var model=new GameObject("Test printed model");model.transform.SetParent(root.transform);
            var data=new SerializedObject(part);data.FindProperty("id").stringValue="validation:printed";
            data.FindProperty("printedPartPrefab").objectReferenceValue=model;data.ApplyModifiedPropertiesWithoutUndo();
            var go=new GameObject("Network test printer");go.transform.SetParent(root.transform);
            var printer=go.AddComponent<Printer3DController>();
            var setup=new SerializedObject(printer);setup.FindProperty("persistenceId").stringValue="validation:printer";
            var parts=setup.FindProperty("printableParts");parts.arraySize=1;parts.GetArrayElementAtIndex(0).objectReferenceValue=part;setup.ApplyModifiedPropertiesWithoutUndo();
            bool Execute(PlayerContext actor,string operation)=>CoopPrinterCommands.Execute(JsonUtility.ToJson(new CoopPrinterCommand {printer=printer.PersistenceId,operation=operation,item=part.Id}),actor);
            second.transform.position=Vector3.right*20;
            Check(!Execute(second,"print"),"Printer rejects a remote actor outside interaction range");
            Check(!Execute(first,"pickup"),"Cannot collect an unfinished print");
            Check(Execute(first,"print")&&printer.IsPrinting&&!Execute(first,"print"),"Printer starts exactly one job");
            Check(printer.CaptureSaveState().itemId==part.Id,"Printed item identity is preserved for snapshots");
            Check(Execute(first,"cancel")&&!printer.IsPrinting,"Host accepts cancellation of active print");
            Check(Execute(first,"print"),"Printer can start again after cancellation");
            printer.SendMessage("CompletePrint");
            Check(printer.CaptureSaveState().itemId==part.Id,"Completed output retains its definition");
            second.transform.position=Vector3.zero;
            Check(Execute(first,"pickup")&&!Execute(second,"pickup"),"Network printer output is granted to only one actor");
            Check(first.GetComponent<PlayerInventory>().Grid.Placements.Count(p=>p.itemId==part.Id)==1,"Exactly one printed item enters inventory");
        }
        finally { UnityEngine.Object.DestroyImmediate(part); }
    }
}
#endif
