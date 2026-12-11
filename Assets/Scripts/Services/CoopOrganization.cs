using System;
using System.Linq;

namespace JuegoCriminal.Services
{
    // The first co-op version has one organization per world. Membership is
    // assigned by the host after admission, never by an untrusted client ID.
    public static class CoopOrganization
    {
        public static string OwnerId(SaveData save,string playerId)
        {
            var organization=save?.gameMode=="Coop"?save.organization:null;
            return organization!=null&&organization.memberIds.Contains(playerId)?organization.organizationId:playerId;
        }
        public static void Normalize(SaveData save)
        {
            if(save==null||save.gameMode!="Coop")return;
            var org=save.organization;
            if(org==null||string.IsNullOrWhiteSpace(org.organizationId)||string.IsNullOrWhiteSpace(org.bankAccountId))
                org=new OrganizationSaveData();
            var bank=save.bankAccounts.FirstOrDefault(a=>a.accountId==org.bankAccountId);
            // Migrate distinct old accounts once; never count a shared account twice.
            var sources=save.bankAccounts.Where(a=>a!=bank&&save.players.Any(p=>p.bankAccountId==a.accountId)).ToArray();
            long total=(bank?.balance??0)+sources.Sum(a=>(long)a.balance);
            if(total>int.MaxValue)throw new InvalidOperationException("Cooperative bank balance exceeds supported range; migration cancelled.");
            if(bank==null)
            {
                bank=new BankAccountData{accountId=org.bankAccountId,ownerId=SaveService.HostPlayerId};
                save.bankAccounts=save.bankAccounts.Append(bank).ToArray();
            }
            bank.balance=(int)total;
            foreach(var source in sources)source.balance=0;
            org.memberIds=save.players.Select(p=>p.playerId).Distinct().ToArray();
            bank.memberIds=org.memberIds.ToArray();
            org.ownedProperties=(org.ownedProperties??Array.Empty<int>()).Concat(save.players.SelectMany(p=>p.ownedProperties)).Distinct().ToArray();
            org.propertyNicknames=(org.propertyNicknames??Array.Empty<PropertyNicknameData>()).Concat(save.players.SelectMany(p=>p.propertyNicknames))
                .Where(n=>n!=null).GroupBy(n=>n.propertyId).Select(g=>g.First()).ToArray();
            foreach(var player in save.players)
            {
                player.bankAccountId=bank.accountId;
                player.ownedProperties=Array.Empty<int>();player.propertyNicknames=Array.Empty<PropertyNicknameData>();
            }
            save.organization=org;
            // Previous intra-player offers are obsolete once assets are shared.
            foreach(var offer in save.propertyOffers??Array.Empty<PropertyOffer>())
                if(offer!=null&&!offer.closed&&org.memberIds.Contains(offer.buyerId)&&org.memberIds.Contains(offer.sellerId))offer.closed=true;
        }
    }
}
