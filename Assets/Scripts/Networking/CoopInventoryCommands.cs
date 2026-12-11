using System;
using System.Linq;
using JuegoCriminal.Inventory;
using JuegoCriminal.Player;
using UnityEngine;

namespace JuegoCriminal.Networking
{
    [Serializable] public sealed class CoopInventoryCommand
    {
        public string operation, item;
        public int x, y, rotation, slot;
    }

    public static class CoopInventoryCommands
    {
        public static bool Send(PlayerInventory inventory, CoopInventoryCommand command)
        {
            var actor = PlayerContext.For(inventory);
            return actor && actor.IsLocal && SteamCoopSession.Instance.Request("inventory", text: JsonUtility.ToJson(command));
        }

        // The authenticated sender selects the actor; packets never supply a player ID.
        public static bool Execute(string json, PlayerContext actor)
        {
            if (!actor || string.IsNullOrEmpty(json) || json.Length > 2048) return false;
            var command = JsonUtility.FromJson<CoopInventoryCommand>(json);
            var inventory = actor.GetComponentInChildren<PlayerInventory>();
            if (command == null || !inventory || inventory.Grid == null) return false;
            var placements = inventory.Grid.Placements;
            switch (command.operation)
            {
                case "move":
                    return command.rotation >= 0 && command.rotation <= 3 && placements.Any(p => p.instanceId == command.item)
                        && inventory.TryMove(command.item, command.x, command.y, command.rotation);
                case "remove":
                    var item = placements.FirstOrDefault(p => p.instanceId == command.item);
                    return item != null && !actor.Save.GetEquippedItemIds(actor.PlayerId).Contains(item.itemId)
                        && inventory.Remove(command.item);
                case "equip":
                    return placements.Any(p => p.itemId == command.item) && inventory.TryEquip(inventory.Resolve(command.item));
                case "unequip":
                    return Enum.IsDefined(typeof(EquipmentSlot), command.slot) && inventory.TryUnequip((EquipmentSlot)command.slot);
                default: return false; // In particular, a client cannot mint items with an "add" packet.
            }
        }
    }
}
