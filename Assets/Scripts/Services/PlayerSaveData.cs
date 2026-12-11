using System;
using JuegoCriminal.Inventory;

namespace JuegoCriminal.Services
{
    [Serializable]
    public class PropertyOwnershipData
    {
        public int[] ownedProperties = Array.Empty<int>();
        public PropertyNicknameData[] propertyNicknames = Array.Empty<PropertyNicknameData>();
    }

    [Serializable]
    public sealed class OrganizationSaveData : PropertyOwnershipData
    {
        public string organizationId = "organization:founders";
        public string bankAccountId = "organization:founders:bank";
        public string[] memberIds = Array.Empty<string>();
    }

    [Serializable]
    public sealed class PlayerSaveData : PropertyOwnershipData
    {
        public string playerId;
        public int money = 1000;
        public string bankAccountId;
        public bool characterCreated;
        public InventoryPlacement[] inventoryItems = Array.Empty<InventoryPlacement>();
        public string[] equippedItemIds = Array.Empty<string>();
        public int inventoryColumns = 10;
    }

    [Serializable]
    public sealed class BankAccountData
    {
        public string accountId;
        public string ownerId;
        public string[] memberIds = Array.Empty<string>();
        public int balance;
    }
}
