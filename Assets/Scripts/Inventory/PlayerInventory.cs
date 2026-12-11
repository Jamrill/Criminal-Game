using System;
using System.Collections.Generic;
using JuegoCriminal.Core;
using JuegoCriminal.Services;
using JuegoCriminal.Networking;
using UnityEngine;

namespace JuegoCriminal.Inventory
{
    public sealed class PlayerInventory : MonoBehaviour
    {
        [SerializeField] private InventoryItemCatalog catalog;
        [Tooltip("Capacidad temporal/base. La ropa equipada se suma encima.")]
        [SerializeField, Range(0, InventoryGrid.MaxCapacity)] private int baseCapacity = 46;
        [SerializeField] private InventoryItemDefinition[] equippedItems;
        [SerializeField, Range(1, InventoryGrid.MaxCapacity), Tooltip("Ancho de la cuadricula. El maximo total sigue siendo 80 celdas. Se aplica al cargar el jugador.")]
        private int columns = 10;

        private readonly List<InventoryPlacement> _placements = new();
        private readonly Dictionary<string, InventoryItemDefinition> _sessionDefinitions = new();
        private SaveService _save;
        private string _networkState;
        private string PlayerId => JuegoCriminal.Player.PlayerContext.For(this)?.PlayerId;

        public InventoryGrid Grid { get; private set; }
        public int Capacity => CalculateCapacity();
        public event Action Changed;

        private void Awake()
        {
            _save = Bootstrapper.Instance != null ? Bootstrapper.Instance.SaveService : FindAnyObjectByType<SaveService>();
            LoadFromSave();
        }

        public InventoryItemDefinition Resolve(string itemId)
        {
            if (_sessionDefinitions.TryGetValue(itemId, out var item)) return item;
            return catalog != null ? catalog.Find(itemId) : null;
        }

        public bool TryAdd(InventoryItemDefinition item)
        {
            if (SteamCoopSession.IsGuest) return false; // Pickups must be granted by the host.
            if (item == null) return false;
            _sessionDefinitions[item.Id] = item;
            if (!Grid.TryAdd(item, out _)) return false;
            CommitChange();
            return true;
        }

        public bool TryMove(string instanceId, int x, int y, int rotated)
        {
            if (SteamCoopSession.IsGuest) return CoopInventoryCommands.Send(this, new CoopInventoryCommand { operation="move", item=instanceId, x=x, y=y, rotation=rotated });
            if (!Grid.TryMove(instanceId, x, y, rotated)) return false;
            CommitChange();
            return true;
        }

        public bool Remove(string instanceId)
        {
            if (SteamCoopSession.IsGuest) return CoopInventoryCommands.Send(this, new CoopInventoryCommand { operation="remove", item=instanceId });
            if (!Grid.Remove(instanceId)) return false;
            CommitChange();
            return true;
        }

        public bool TryEquip(InventoryItemDefinition item)
        {
            if (item == null || item.EquipmentSlot == EquipmentSlot.None) return false;
            if (SteamCoopSession.IsGuest) return CoopInventoryCommands.Send(this, new CoopInventoryCommand { operation="equip", item=item.Id });
            var equipped = new List<InventoryItemDefinition>(equippedItems ?? Array.Empty<InventoryItemDefinition>());
            int existingIndex = equipped.FindIndex(e => e != null && e.EquipmentSlot == item.EquipmentSlot);
            if (existingIndex >= 0) equipped[existingIndex] = item; else equipped.Add(item);
            int proposedCapacity = CalculateCapacity(equipped);
            if (!Grid.FitsWithinCapacity(proposedCapacity)) return false;
            equippedItems = equipped.ToArray();
            Grid.SetCapacity(proposedCapacity);
            CommitChange();
            return true;
        }

        public bool TryUnequip(EquipmentSlot slot)
        {
            if (SteamCoopSession.IsGuest) return CoopInventoryCommands.Send(this, new CoopInventoryCommand { operation="unequip", slot=(int)slot });
            var equipped = new List<InventoryItemDefinition>(equippedItems ?? Array.Empty<InventoryItemDefinition>());
            if (equipped.RemoveAll(e => e != null && e.EquipmentSlot == slot) == 0) return false;
            int proposedCapacity = CalculateCapacity(equipped);
            if (!Grid.FitsWithinCapacity(proposedCapacity)) return false;
            equippedItems = equipped.ToArray();
            Grid.SetCapacity(proposedCapacity);
            CommitChange();
            return true;
        }

        public void RecalculateCapacity()
        {
            Grid.SetCapacity(Capacity);
            Changed?.Invoke();
        }

        private int CalculateCapacity()
        {
            return CalculateCapacity(equippedItems);
        }

        private int CalculateCapacity(IReadOnlyList<InventoryItemDefinition> equipment)
        {
            int result = baseCapacity;
            if (equipment != null)
                for (int i = 0; i < equipment.Count; i++)
                    if (equipment[i] != null) result += equipment[i].InventoryCapacityBonus;
            return Mathf.Clamp(result, 0, InventoryGrid.MaxCapacity);
        }

        public void SyncFromNetwork()
        {
            if (!_save || _save.Current == null) return;
            var data = _save.GetPlayerData(PlayerId);
            string signature = JsonUtility.ToJson(new InventoryNetworkState { items=data.inventoryItems, equipped=data.equippedItemIds, columns=data.inventoryColumns });
            if (signature == _networkState) return;
            _networkState = signature;
            LoadFromSave(true);
            Changed?.Invoke();
        }

        [Serializable] private sealed class InventoryNetworkState
        {
            public InventoryPlacement[] items;
            public string[] equipped;
            public int columns;
        }

        private void LoadFromSave(bool network = false)
        {
            network |= SteamCoopSession.IsGuest;
            IReadOnlyList<string> equippedIds = _save?.GetEquippedItemIds(PlayerId);
            if (network) equippedItems = Array.Empty<InventoryItemDefinition>();
            if (equippedIds != null && equippedIds.Count > 0)
            {
                var loadedEquipment = new List<InventoryItemDefinition>();
                for (int i = 0; i < equippedIds.Count; i++)
                {
                    InventoryItemDefinition item = Resolve(equippedIds[i]);
                    if (item != null && item.EquipmentSlot != EquipmentSlot.None) loadedEquipment.Add(item);
                }
                equippedItems = loadedEquipment.ToArray();
            }

            _placements.Clear();
            IReadOnlyList<InventoryPlacement> saved = _save?.GetInventoryPlacements(PlayerId);
            if (saved != null)
                for (int i = 0; i < saved.Count; i++)
                {
                    InventoryPlacement p = saved[i];
                    if (p != null && Resolve(p.itemId) != null) _placements.Add(new InventoryPlacement
                    {
                        instanceId = string.IsNullOrWhiteSpace(p.instanceId) ? Guid.NewGuid().ToString("N") : p.instanceId,
                        itemId = p.itemId, x = p.x, y = p.y, rotated = p.rotated, rotation = p.Rotation
                    });
                }
            int savedColumns = _save?.GetPlayerData(PlayerId)?.inventoryColumns ?? columns;
            if (savedColumns <= 0) savedColumns = InventoryGrid.Width;
            Grid = new InventoryGrid(Capacity, _placements, Resolve, savedColumns);
            if (network) return; // Do not repack or write authoritative snapshots back into the save.
            if (Grid.TrySetColumns(columns))
                CommitChange();
            else
                Debug.LogWarning("[Inventory] No se pueden acomodar los objetos con las columnas solicitadas. Se conserva la cuadricula guardada, sin perder objetos.", this);
        }

        private void CommitChange()
        {
            _save?.UpdateInventoryPlacements(Grid.Placements, PlayerId);
            if (_save?.Current != null) _save.GetPlayerData(PlayerId).inventoryColumns = Grid.Columns;
            var equippedIds = new List<string>();
            if (equippedItems != null)
                for (int i = 0; i < equippedItems.Length; i++)
                    if (equippedItems[i] != null) equippedIds.Add(equippedItems[i].Id);
            _save?.UpdateEquippedItemIds(equippedIds, PlayerId);
            Changed?.Invoke();
        }
    }
}
