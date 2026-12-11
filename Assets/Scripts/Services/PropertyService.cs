using UnityEngine;

namespace JuegoCriminal.Services
{
    public sealed class PropertyService : MonoBehaviour
    {
        private SaveService _save;
        public string PlayerId { get; private set; }
        private string EffectivePlayerId=>_save?_save.GetPlayerData(PlayerId)?.playerId:PlayerId;
        public void Bind(SaveService save, string playerId) { _save = save; PlayerId = playerId; }
        public event System.Action<int> OnOwnershipChanged;
        public event System.Action<int> OnNicknameChanged;

        private void Awake()
        {
            if (!_save) _save = GetComponent<SaveService>();
        }

        public bool IsOwned(int propertyId)
        {
            var listing=PropertyMarket.Find(propertyId);
            if(listing!=null&&_save&&_save.HasCurrentGame)return PropertyMarket.Owner(_save.Current,listing)==CoopOrganization.OwnerId(_save.Current,EffectivePlayerId);
            return _save != null && _save.IsPropertyOwned(propertyId, PlayerId);
        }
        public bool IsOwnedByAnyone(int propertyId) => _save && (PropertyMarket.Find(propertyId) is PropertyListing listing?
            PropertyMarket.Owner(_save.Current,listing)!=null:_save.IsPropertyOwnedByAnyone(propertyId));
        public bool HasForeignOwner(int propertyId)=>_save&&PropertyMarket.HasForeignOwner(_save.Current,PropertyMarket.Find(propertyId),EffectivePlayerId);
        public bool IsListed(int propertyId)=>_save&&PropertyMarket.Listed(_save.Current,propertyId);
        public PropertyOffer[] IncomingOffers=>_save?.Current?.propertyOffers==null?System.Array.Empty<PropertyOffer>():
            System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(_save.Current.propertyOffers,o=>o!=null&&!o.closed&&o.sellerId==EffectivePlayerId));
        public int RequestOffers(int propertyId)=>PropertyMarket.RequestOffers(_save,EffectivePlayerId,propertyId);
        public bool ReplyToOffer(string id,bool accept)=>PropertyMarket.Reply(_save,EffectivePlayerId,id,accept);

        public string GetNickname(int propertyId)=>_save?_save.GetPropertyNickname(propertyId, PlayerId):string.Empty;
        public bool SetNickname(int propertyId,string nickname)
        {
            if(JuegoCriminal.Networking.SteamCoopSession.IsGuest)return JuegoCriminal.Networking.SteamCoopSession.Instance.Request("nickname",propertyId,text:nickname);
            if(!_save||!IsOwned(propertyId)||!_save.SetPropertyNickname(propertyId,nickname, PlayerId))return false;
            OnNicknameChanged?.Invoke(propertyId);return true;
        }

        public bool AddOwned(int propertyId)
        {
            if (_save == null || !_save.TryAddOwnedProperty(propertyId, PlayerId)) return false;
            OnOwnershipChanged?.Invoke(propertyId);
            return true;
        }

        public bool TryBuy(int propertyId, int price)
        {
            if(JuegoCriminal.Networking.SteamCoopSession.IsGuest)return JuegoCriminal.Networking.SteamCoopSession.Instance.Request("buy",propertyId);
            if(PropertyMarket.Find(propertyId)!=null)
            {
                bool bought=PropertyMarket.TryBuy(_save,EffectivePlayerId,propertyId);
                if(bought)OnOwnershipChanged?.Invoke(propertyId);return bought;
            }
            price=GetPurchasePrice(propertyId,price);
            if (_save == null || !_save.HasCurrentGame || propertyId < 0 || price < 0 || _save.IsPropertyOwnedByAnyone(propertyId)) return false;
            var bank=_save.GetBankAccount(EffectivePlayerId);
            if(bank==null||bank.balance<price||!_save.TryAddOwnedProperty(propertyId,PlayerId))return false;
            bank.balance-=price;
            _save.NotifyBankChanged(bank.accountId);
            OnOwnershipChanged?.Invoke(propertyId);
            return true;
        }

        public int GetPurchasePrice(int propertyId,int fallback)
        {
            var listing=PropertyMarket.Find(propertyId);
            if(listing!=null&&_save&&_save.HasCurrentGame)return PropertyMarket.Quote(_save.Current,listing,EffectivePlayerId);
            // Both the tablet and the old for-sale signs use the same valuation.
            JuegoCriminal.Construction.BuildPlot match=null;
            foreach(var plot in JuegoCriminal.Construction.BuildPlot.Active)
                if(plot && plot.propertyId==propertyId)
                {
                    if(match)return int.MaxValue; // Duplicate IDs must never allow a cheap purchase.
                    match=plot;
                }
            return match ? match.TotalValue : fallback;
        }
    }
}
