using System;
using System.Collections.Generic;
using System.Linq;
using JuegoCriminal.Construction;
using UnityEngine;

namespace JuegoCriminal.Services
{
    [Serializable] public sealed class PropertyOffer
    {
        public string id,buyerId,sellerId;
        public int propertyId,price;
        public int[] propertyIds;
        public bool closed,accepted;
    }
    public sealed class PropertyListing
    {
        public BuildPlot plot;
        public BuildingUnits.Unit unit;
        public int Id=>unit!=null?unit.Id:plot.propertyId;
        public string Name=>unit!=null?(string.IsNullOrWhiteSpace(unit.entrance.unitName)?
            JuegoCriminal.Localization.GameLanguage.T("Unit {0}","Unidad {0}",Id):unit.entrance.unitName):plot.DisplayName;
        public PropertyCategory Category=>unit!=null?unit.entrance.category:plot.category;
        public int BasePrice
        {
            get
            {
                if(unit==null)return plot.TotalValue;
                var rooms=plot.GetComponent<RoomConstruction>();
                float total=rooms?rooms.rooms.Sum(r=>r.area):0;
                return total<=0?int.MaxValue:(int)Math.Min(int.MaxValue,Math.Floor(plot.TotalValue*(double)unit.rooms.Sum(r=>r.area)/total));
            }
        }
    }
    // Shared saved market; services retain each player's identity. Transactions
    // validate ownership again on acceptance and never debit a pending offer.
    public static class PropertyMarket
    {
        public static IEnumerable<PropertyListing> Listings()
        {
            foreach(var plot in BuildPlot.Active.Where(p=>p&&p.propertyId>=0))
            {
                yield return new PropertyListing{plot=plot};
                var units=plot.GetComponent<BuildingUnits>();
                if(units)foreach(var unit in units.units.Where(u=>u.valid))yield return new PropertyListing{plot=plot,unit=unit};
            }
        }
        public static PropertyListing Find(int id)
        {
            var found=Listings().Where(p=>p.Id==id).Take(2).ToArray();return found.Length==1?found[0]:null;
        }
        static PlayerSaveData[] Players(SaveData save)=>save?.players??Array.Empty<PlayerSaveData>();
        public static string Owner(SaveData save,PropertyListing listing)
        {
            if(listing==null)return null;
            if(save?.gameMode=="Coop"&&save.organization!=null&&save.organization.ownedProperties.Contains(listing.Id))return save.organization.organizationId;
            var owners=Players(save).Where(p=>p!=null&&(p.ownedProperties??Array.Empty<int>()).Contains(listing.Id)).ToArray();
            if(owners.Length>1)return "!ambiguous";
            if(owners.Length==1)return owners[0].playerId;
            if(listing.unit!=null)return Owner(save,new PropertyListing{plot=listing.plot});
            return null;
        }
        public static bool Listed(SaveData save,int id)
        {
            // Deterministic, persisted game-day clock: reload cannot reroll sales.
            long day=(long)Math.Floor(Math.Max(0,save?.propertyMarketHours??0)/24);
            return (day+(long)id)%3==0;
        }
        public static int Quote(SaveData save,PropertyListing listing,string buyer)
        {
            buyer=CoopOrganization.OwnerId(save,buyer);
            if(listing==null)return int.MaxValue;
            if(listing.plot.GetComponent<BuildingUnits>() is BuildingUnits building&&building.units.Any(u=>!u.valid))return int.MaxValue;
            if(listing.unit!=null)
            {
                var owner=Owner(save,listing);if(owner==buyer)return 0;
                long value=listing.BasePrice;
                if(owner==null&&!Listed(save,listing.Id))value=(value*3+1)/2;
                return (int)Math.Min(int.MaxValue,value);
            }
            var units=Listings().Where(p=>p.plot==listing.plot&&p.unit!=null).ToArray();
            long remainder=Math.Max(0,(long)listing.BasePrice-units.Sum(u=>(long)u.BasePrice));
            if(Owner(save,listing)==buyer)remainder=0;
            else if(Owner(save,listing)==null&&!Listed(save,listing.Id))remainder=(remainder*3+1)/2;
            foreach(var unit in units)remainder+=Quote(save,unit,buyer);
            return (int)Math.Min(int.MaxValue,remainder);
        }
        static PropertyListing[] Scope(PropertyListing listing)=>listing.unit!=null?new[]{listing}:
            Listings().Where(p=>p.plot==listing.plot).ToArray();
        public static bool HasForeignOwner(SaveData save,PropertyListing listing,string buyer)=>
            listing!=null&&Scope(listing).Any(p=>Owner(save,p) is string owner&&owner!=CoopOrganization.OwnerId(save,buyer));
        public static bool TryBuy(SaveService save,string buyer,int id)
        {
            var listing=Find(id);if(!save||!save.HasCurrentGame||listing==null||string.IsNullOrEmpty(buyer))return false;
            listing.plot.GetComponent<RoomConstruction>()?.RefreshForEditing();listing=Find(id);
            if(listing==null||HasForeignOwner(save.Current,listing,buyer))return false;
            var player=save.GetPropertyOwnership(buyer);if(player==null)return false;
            int price=Quote(save.Current,listing,buyer);
            var bank=save.GetBankAccount(buyer);
            if(price==int.MaxValue||bank==null||bank.balance<price||Scope(listing).All(p=>Owner(save.Current,p)==CoopOrganization.OwnerId(save.Current,buyer)))return false;
            var ids=Scope(listing).Select(p=>p.Id).ToArray();
            bank.balance-=price;
            player.ownedProperties=(player.ownedProperties??Array.Empty<int>()).Concat(ids).Distinct().ToArray();
            save.NotifyBankChanged(bank.accountId);Changed();return true;
        }
        public static int RequestOffers(SaveService save,string buyer,int id)
        {
            var listing=Find(id);if(!save||!save.HasCurrentGame||listing==null||string.IsNullOrWhiteSpace(buyer)||!Players(save.Current).Any(p=>p?.playerId==buyer))return 0;
            var data=save.Current;var offers=(data.propertyOffers??Array.Empty<PropertyOffer>()).Where(o=>o!=null).ToList();int added=0;
            // Negotiate each owner's share separately; a building title must
            // never implicitly include another player's private units.
            var scope=Scope(listing);
            foreach(var group in scope.Where(p=>Owner(data,p)!=null&&Owner(data,p)!=buyer).GroupBy(p=>Owner(data,p)))
            {
                string seller=group.Key;var targets=group.ToArray();var ids=targets.Select(p=>p.Id).OrderBy(p=>p).ToArray();
                if(!Players(data).Any(p=>p?.playerId==seller)||offers.Any(o=>!o.closed&&o.buyerId==buyer&&o.sellerId==seller&&
                    (o.propertyIds??new[]{o.propertyId}).OrderBy(p=>p).SequenceEqual(ids)))continue;
                long value=0;
                foreach(var target in targets)value+=target.unit!=null?target.BasePrice:
                    Math.Max(0,(long)target.BasePrice-Listings().Where(p=>p.plot==target.plot&&p.unit!=null).Sum(p=>(long)p.BasePrice));
                if(value>int.MaxValue)continue;
                offers.Add(new PropertyOffer{id=Guid.NewGuid().ToString("N"),buyerId=buyer,sellerId=seller,propertyId=targets[0].Id,propertyIds=ids,price=(int)value});added++;
            }
            data.propertyOffers=offers.ToArray();return added;
        }
        public static bool Reply(SaveService save,string seller,string offerId,bool accept)
        {
            var offer=save?.Current?.propertyOffers?.FirstOrDefault(o=>o!=null&&o.id==offerId&&!o.closed&&o.sellerId==seller);
            if(offer==null)return false;
            if(!accept){offer.closed=true;return true;}
            var listing=Find(offer.propertyId);if(listing==null)return false;
            listing.plot.GetComponent<RoomConstruction>()?.RefreshForEditing();listing=Find(offer.propertyId);
            var ids=offer.propertyIds??(listing==null?Array.Empty<int>():Scope(listing).Select(p=>p.Id).ToArray());
            if(listing==null||ids.Length==0||ids.Any(id=>Find(id)==null||Owner(save.Current,Find(id))!=seller))return false;
            // Buying the common building title also transfers every implicitly
            // inherited unit. Never include a new unit outside the agreed offer.
            if(ids.Contains(listing.plot.propertyId)&&Scope(new PropertyListing{plot=listing.plot}).Any(p=>Owner(save.Current,p)==seller&&!ids.Contains(p.Id)))return false;
            var buyer=save.GetPlayerData(offer.buyerId);var vendor=save.GetPlayerData(seller);
            var buyerBank=save.GetBankAccount(offer.buyerId);var sellerBank=save.GetBankAccount(seller);
            if(buyer==null||vendor==null||buyerBank==null||sellerBank==null||offer.price<0||buyerBank.balance<offer.price||
                (buyerBank!=sellerBank&&(long)sellerBank.balance+offer.price>int.MaxValue))return false;
            if(buyerBank!=sellerBank){buyerBank.balance-=offer.price;sellerBank.balance+=offer.price;}
            vendor.ownedProperties=(vendor.ownedProperties??Array.Empty<int>()).Except(ids).ToArray();
            buyer.ownedProperties=(buyer.ownedProperties??Array.Empty<int>()).Concat(ids).Distinct().ToArray();
            offer.closed=true;offer.accepted=true;
            foreach(var other in save.Current.propertyOffers.Where(o=>o!=null&&!o.closed&&(o.propertyIds??new[]{o.propertyId}).Intersect(ids).Any()))other.closed=true;
            save.NotifyBankChanged(buyerBank.accountId);
            if(buyerBank!=sellerBank)save.NotifyBankChanged(sellerBank.accountId);
            Changed();return true;
        }
        static void Changed()
        {
            RoomConstruction.MarkDirty();
            foreach(var economy in UnityEngine.Object.FindObjectsByType<EconomyService>(FindObjectsSortMode.None))economy.SyncFromSave();
        }
    }
}
