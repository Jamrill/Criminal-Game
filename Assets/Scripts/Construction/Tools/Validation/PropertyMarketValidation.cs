#if UNITY_EDITOR
using System;
using System.Linq;
using JuegoCriminal.Construction;
using JuegoCriminal.Services;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEditor;
using System.Reflection;
using JuegoCriminal.UI;

public static class PropertyMarketValidation
{
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Debug.Log("MARKET_PASS: "+label);}
    public static void Run()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/10_World_City.unity");
        var plot=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<BuildPlot>()).Single(p=>p.propertyId==1);
        BuildPlot.Active.Add(plot); // Edit-mode fixtures do not receive runtime OnEnable.
        plot.catalog=UnityEngine.Object.Instantiate(plot.catalog);plot.catalog.developmentFreeConstruction=false;
        plot.GetComponent<RoomConstruction>().Rebuild();
        var shop=PropertyMarket.Listings().Single(p=>p.plot==plot&&p.unit!=null);int id=shop.Id;
        var root=new GameObject("Market fixture - no save files");var save=root.AddComponent<SaveService>();
        var host=root.AddComponent<PropertyService>();host.Bind(save,"host");
        var guestGo=new GameObject("Guest fixture");var guest=guestGo.AddComponent<PropertyService>();guest.Bind(save,"guest");
        SaveData Fresh()=>new(){slotId=1,players=new[]{"host","guest","third"}.Select(id=>new PlayerSaveData{playerId=id,money=1000,bankAccountId="personal:"+id}).ToArray(),bankAccounts=new[]{"host","guest","third"}.Select(id=>new BankAccountData{accountId="personal:"+id,ownerId=id,memberIds=new[]{id},balance=10000000}).ToArray()};
        save.SetCurrent(Fresh());
        Check(PropertyMarket.RequestOffers(save,null,plot.propertyId)==0,"Anonymous callers cannot create property offers");
        var unbound=new GameObject("Legacy local service").AddComponent<PropertyService>();unbound.Bind(save,null);
        Check(!unbound.IsOwned(id),"Unbound local service does not treat NPC properties as owned");
        int price=shop.BasePrice;
        save.Current.propertyMarketHours=0;
        Check(!PropertyMarket.Listed(save.Current,id)&&host.GetPurchasePrice(id,0)==(price*3L+1)/2,"NPC off-market unit has exactly 50 percent premium");
        save.Current.propertyMarketHours=48;
        Check(PropertyMarket.Listed(save.Current,id)&&host.GetPurchasePrice(id,0)==price,"A later game day lists the unit at base price");
        var roundTrip=JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save.Current));save.SetCurrent(roundTrip);
        Check(PropertyMarket.Listed(save.Current,id),"Reload preserves the market day rather than rerolling availability");
        int before=save.GetBankAccount("guest").balance;
        int buildingBefore=guest.GetPurchasePrice(plot.propertyId,0);
        save.GetBankAccount("guest").balance=0;
        Check(!guest.TryBuy(id,0),"Cash cannot pay for property when the bank is empty");
        save.GetBankAccount("guest").balance=before;
        Check(guest.TryBuy(id,0)&&guest.IsOwned(id)&&!guest.IsOwned(plot.propertyId),"Buying the shop does not grant the building/common title");
        Check(save.GetBankAccount("guest").balance==before-price&&!guest.TryBuy(id,0),"Catalogue price is charged once, ignoring a supplied zero price");
        Check(guest.GetPurchasePrice(plot.propertyId,0)==buildingBefore-price,"Building price deducts the already owned commercial unit");
        Check(save.GetPlayerData("guest").money==1000,"Property purchase leaves cash unchanged");
        var counter=plot.GetComponentsInChildren<PlacedBuildObject>().First(p=>plot.catalog.Find(p.definitionId)?.prefab?.name=="Counter");
        Check(ConstructionPermissions.CanEdit(counter,guest),"Shop owner can edit their own counter");
        var portal=plot.GetComponentsInChildren<PlacedBuildObject>().Single(p=>p.persistentId=="building-access:external-door");
        Check(!ConstructionPermissions.CanEdit(portal,guest),"Shop owner cannot modify the common portal");
        Check(!host.TryBuy(plot.propertyId,0),"Whole building purchase cannot force-buy another player's shop");
        Check(host.RequestOffers(id)==1&&host.RequestOffers(id)==0,"One pending offer per buyer/seller/scope");
        var offer=guest.IncomingOffers.Single();int hostCash=save.GetBankAccount("host").balance;
        Check(!host.ReplyToOffer(offer.id,true)&&save.GetBankAccount("host").balance==hostCash,"Buyer cannot accept their own offer or debit prematurely");
        save.GetBankAccount("host").balance=0;
        Check(!guest.ReplyToOffer(offer.id,true)&&guest.IsOwned(id),"Insufficient buyer funds prevent transfer");save.GetBankAccount("host").balance=hostCash;
        int sellerCash=save.GetBankAccount("guest").balance;
        Check(guest.ReplyToOffer(offer.id,true)&&host.IsOwned(id)&&!guest.IsOwned(id),"Seller acceptance transfers only the agreed unit");
        Check(save.GetBankAccount("guest").balance==sellerCash+offer.price&&save.GetBankAccount("host").balance==hostCash-offer.price,"Accepted offer conserves both bank balances");
        Check(!guest.ReplyToOffer(offer.id,true),"Accepted offer cannot be executed twice");
        save.SetCurrent(Fresh());save.GetPlayerData("host").ownedProperties=new[]{plot.propertyId};save.GetPlayerData("guest").ownedProperties=new[]{id};
        Check(host.IsOwned(plot.propertyId)&&!host.IsOwned(id)&&!ConstructionPermissions.CanEdit(counter,host),"Building owner cannot modify an explicitly foreign shop");
        Check(ConstructionPermissions.CanEdit(portal,host),"Building owner can modify common areas");
        Check(PropertyMarket.RequestOffers(save,"third",plot.propertyId)==2,"Mixed building creates separate offers for common title and private unit");
        foreach(var pending in save.Current.propertyOffers.ToArray())Check(PropertyMarket.Reply(save,pending.sellerId,pending.id,true),"Each owner independently accepts only their own scope");
        Check(PropertyMarket.Owner(save.Current,PropertyMarket.Find(id))=="third"&&PropertyMarket.Owner(save.Current,PropertyMarket.Find(plot.propertyId))=="third","Building and unit ownership converge after both owners accept");
        Check(Resources.Load<GameObject>("NPC/ShopEmployee").GetComponent<ShopEmployee>(),"Employee resource prefab exists");
        save.SetCurrent(Fresh());
        var ui=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/ConstructionUI.prefab"));
        var view=ui.GetComponent<BuildMenuView>();view.EnsureTablet();var tablet=view.tablet;
        var economy=guestGo.AddComponent<EconomyService>();economy.Bind(save,"guest");
        const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
        typeof(TabletView).GetField("properties",fields).SetValue(tablet,guest);
        typeof(TabletView).GetField("economy",fields).SetValue(tablet,economy);
        typeof(PropertyListView).GetField("properties",fields).SetValue(tablet.propertyList,guest);
        tablet.Initialize();tablet.SelectListing(PropertyMarket.Find(id));
        Check(tablet.propertyName.text==PropertyMarket.Find(id).Name&&tablet.purchaseButton.interactable,"Tablet selects the unit, not the parent building");
        tablet.BuySelected();Check(guest.IsOwned(id)&&!guest.IsOwned(plot.propertyId),"Tablet buy action purchases only the selected unit");
        tablet.propertyList.SetCategory(PropertyCategory.Commercial);tablet.propertyList.SetSearch(plot.Address);
        Check(tablet.propertyList.content.Find("Property_"+id).gameObject.activeSelf,"Address search finds a unit through its building address");
        UnityEngine.Object.DestroyImmediate(ui);
        var coop=Fresh();coop.gameMode="Coop";save.SetCurrent(coop);
        Check(ReferenceEquals(save.GetBankAccount("host"),save.GetBankAccount("guest"))&&save.GetBankAccount("host").balance==30000000,"Coop pools bank accounts exactly once");
        int pooled=save.GetBankAccount("host").balance;
        Check(guest.TryBuy(id,0)&&host.IsOwned(id)&&guest.IsOwned(id),"Guest purchase belongs to the shared organization");
        Check(!host.TryBuy(id,0)&&host.GetPurchasePrice(id,0)==0,"Organization cannot purchase the same unit twice");
        Check(ConstructionPermissions.CanEdit(counter,host)&&ConstructionPermissions.CanEdit(counter,guest),"Both members can build inside their organization's shop");
        Check(!ConstructionPermissions.CanEdit(portal,guest),"Shared shop still excludes unowned common areas");
        Check(guest.SetNickname(id,"Shared shop")&&host.GetNickname(id)=="Shared shop","Organization property nickname is shared");
        save.GetPlayerData("host").characterCreated=true;
        save.UpdateEquippedItemIds(new[]{"host-item"},"host");
        Check(save.GetEquippedItemIds("guest").Count==0&&!save.GetPlayerData("guest").characterCreated,"Character and equipment remain individual");
        int remaining=save.GetBankAccount("host").balance;string world=save.Current.worldId;
        save.SetCurrent(JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save.Current)));
        Check(save.GetBankAccount("guest").balance==remaining&&host.IsOwned(id)&&save.Current.worldId==world,"Reload preserves shared ownership and balance without re-merging funds");
        var late=save.GetPlayerData("late-steam-player");
        Check(save.GetBankAccount(late.playerId).balance==remaining&&save.IsPropertyOwned(id,late.playerId)&&late.money==1000,"Late member joins organization with individual cash and existing shared assets");
        Check(save.GetPlayerData("host").money==1000&&save.GetPlayerData("guest").money==1000,"Shared purchases never spend individual cash");
        Debug.Log("PROPERTY_MARKET_VALIDATION_OK");
    }
}
#endif
