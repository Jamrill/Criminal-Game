using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using JuegoCriminal.Inventory;

namespace JuegoCriminal.Services
{
    public readonly struct PlayerSaveState
    {
        public string PlayerId { get; }
        public Vector3 Position { get; }
        public float Yaw { get; }
        public float Pitch { get; }
        public bool HasLookRotation { get; }

        public PlayerSaveState(Vector3 position, float yaw, float pitch, bool hasLookRotation, string playerId = null)
        {
            PlayerId = playerId;
            Position = position;
            Yaw = yaw;
            Pitch = pitch;
            HasLookRotation = hasLookRotation;
        }
    }

    public readonly struct PlayerLoadState
    {
        public int Index { get; }
        public string PlayerId { get; }
        public Vector3 Position { get; }
        public float Yaw { get; }
        public float Pitch { get; }
        public bool HasLookRotation { get; }

        public PlayerLoadState(
            int index,
            Vector3 position,
            float yaw,
            float pitch,
            bool hasLookRotation, string playerId = null)
        {
            Index = index;
            PlayerId = playerId;
            Position = position;
            Yaw = yaw;
            Pitch = pitch;
            HasLookRotation = hasLookRotation;
        }
    }

    [Serializable]
    public sealed class PrinterSaveState
    {
        public string persistenceId;
        public string sceneName;
        public int status;
        public string itemId;
        public float elapsedSeconds;
        public int selectedPartIndex;
    }

    [Serializable]
    public sealed class SaveData
    {
        public const int CurrentVersion = 13;
        public string worldId;
        public string hostSteamId;
        public OrganizationSaveData organization;

        public int version = CurrentVersion;
        public PlayerSaveData[] players = Array.Empty<PlayerSaveData>();
        public BankAccountData[] bankAccounts = Array.Empty<BankAccountData>();
        public string[] positionPlayerIds = new string[MaxPlayers];
        public int money = 1000;
        public int bankMoney;
        public PropertyNicknameData[] propertyNicknames = Array.Empty<PropertyNicknameData>();
        public string lastScene = "10_World_City";

        public int[] ownedProperties = new int[0];
        public InventoryPlacement[] inventoryItems = Array.Empty<InventoryPlacement>();
        public int inventoryColumns = 10;
        public string[] equippedItemIds = Array.Empty<string>();
        public PrinterSaveState[] printers = Array.Empty<PrinterSaveState>();
        public JuegoCriminal.Construction.BuildRecord[] buildings = Array.Empty<JuegoCriminal.Construction.BuildRecord>();
        // Monotonic identities: selling an entrance must not recycle its ownership ID.
        public int nextPropertyUnitId = 1000000;
        public double propertyMarketHours;
        public PropertyOffer[] propertyOffers=Array.Empty<PropertyOffer>();

        // Compat (puedes quitarlo más adelante)
        public float playerX;
        public float playerY;
        public float playerZ;
        public bool hasPlayerPos;

        public const int MaxPlayers = 4;

        public int playerCount = 0;
        public float[] px = new float[MaxPlayers];
        public float[] py = new float[MaxPlayers];
        public float[] pz = new float[MaxPlayers];
        public bool[] hasPos = new bool[MaxPlayers];
        public float[] playerYaw = new float[MaxPlayers];
        public float[] cameraPitch = new float[MaxPlayers];
        public bool[] hasLookRotation = new bool[MaxPlayers];

        // Slots
        public int slotId = -1;
        public string displayName = "";
        public string gameMode = "Single"; // "Single" o "Coop"
        public string lastPlayedUtc = "";  // DateTime.UtcNow.ToString("o")
    }

    [Serializable]
    public sealed class PropertyNicknameData
    {
        public int propertyId;
        public string nickname;
    }

    [Serializable]
    public sealed class MetaData
    {
        public int lastSlotId = -1;
    }

    public sealed class SaveService : MonoBehaviour
    {
        public const int MaxPlayers = SaveData.MaxPlayers;

        private const string MetaFileName = "meta.json";
        private const string SavesFolderName = "saves";

        // Por ahora, slot fijo por defecto
        public const int DefaultSlotId = 1;
        public const int MaxSaveNameLength = 20;

        public static string NormalizeSaveName(string value)
        {
            string name = (value ?? string.Empty).Trim();
            if (name.Length <= MaxSaveNameLength) return name;
            int length = MaxSaveNameLength;
            // Do not leave half of a UTF-16 character at the truncation boundary.
            if (char.IsHighSurrogate(name[length - 1])) length--;
            return name.Substring(0, length).TrimEnd();
        }

        public SaveData Current { get; private set; }
        public bool HasCurrentGame => Current != null && IsValidSlotId(Current.slotId);
        public int CurrentSlotId => HasCurrentGame ? Current.slotId : -1;
        public int CurrentMoney => GetPlayerData()?.money ?? 0;
        public int CurrentBankMoney => GetBankAccount()?.balance ?? 0;
        public string GetPropertyNickname(int propertyId, string playerId = null)
        {
            if(GetPropertyOwnership(playerId)?.propertyNicknames==null)return string.Empty;
            foreach(var item in GetPropertyOwnership(playerId).propertyNicknames)if(item!=null&&item.propertyId==propertyId)return item.nickname??string.Empty;
            return string.Empty;
        }

        public bool SetPropertyNickname(int propertyId,string nickname, string playerId = null)
        {
            if(!HasCurrentGame||propertyId<0)return false;
            nickname=(nickname??string.Empty).Trim();if(nickname.Length>32)nickname=nickname.Substring(0,32);
            var items=GetPropertyOwnership(playerId).propertyNicknames??Array.Empty<PropertyNicknameData>();
            int index=Array.FindIndex(items,item=>item!=null&&item.propertyId==propertyId);
            if(index>=0)
            {
                if(items[index].nickname==nickname)return false;
                if(string.IsNullOrWhiteSpace(nickname))GetPropertyOwnership(playerId).propertyNicknames=items.Where((_,i)=>i!=index).ToArray();
                else items[index].nickname=nickname;
            }
            else if(!string.IsNullOrWhiteSpace(nickname))GetPropertyOwnership(playerId).propertyNicknames=items.Append(new PropertyNicknameData{propertyId=propertyId,nickname=nickname}).ToArray();
            else return false;
            return true;
        }
        public void UpdateBuildingStates(string scene, JuegoCriminal.Construction.BuildRecord[] records)
        {
            if (Current == null) return;
            var all = new List<JuegoCriminal.Construction.BuildRecord>();
            if (Current.buildings != null)
                foreach (var record in Current.buildings)
                    if (record != null && record.sceneName != scene) all.Add(record);
            if (records != null)
                foreach (var record in records)
                    if (record != null && record.sceneName == scene && !string.IsNullOrWhiteSpace(record.id)) all.Add(record);
            Current.buildings = all.ToArray();
        }
        public string CurrentSceneName => Current != null ? Current.lastScene : string.Empty;

        private string BasePath => Application.persistentDataPath;
        private string SavesFolderPath => Path.Combine(BasePath, SavesFolderName);
        private string MetaPath => Path.Combine(BasePath, MetaFileName);
        private string MetaBackupPath => Path.Combine(BasePath, "meta.backup.json");
        private string SlotPath(int slotId) => Path.Combine(SavesFolderPath, $"slot_{slotId}.json");
        private string SlotBackupPath(int slotId) => Path.Combine(SavesFolderPath, $"slot_{slotId}.backup.json");

        // ---------- Helpers públicos ----------
        public bool SlotExists(int slotId)
        {
            return IsValidSlotId(slotId) &&
                (File.Exists(SlotPath(slotId)) || File.Exists(SlotBackupPath(slotId)));
        }

        public bool HasAnySlots()
        {
            EnsureFolders();
            return GetExistingSlotIds().Count > 0;
        }

        public int GetFirstFreeSlotId()
        {
            HashSet<int> used = GetExistingSlotIds();
            int candidate = 1;
            while (used.Contains(candidate) && candidate < int.MaxValue)
                candidate++;
            return candidate;
        }

        public void SetCurrent(SaveData data)
        {
            if (TryNormalizeData(data, data != null ? data.slotId : -1, out SaveData normalized))
                Current = normalized;
        }

        public int GetLastSlotId()
        {
            int slotId = LoadMeta().lastSlotId;
            return IsValidSlotId(slotId) ? slotId : -1;
        }

        public int GetContinueSlotId()
        {
            int lastUsedSlotId = GetLastSlotId();

            if (SlotExists(lastUsedSlotId))
                return lastUsedSlotId;

            // Si falta o está dañado meta.json, usamos la partida con fecha más reciente.
            List<SaveData> existingSlots = ListExistingSlots();
            return existingSlots.Count > 0 ? existingSlots[0].slotId : -1;
        }

        public void SetLastSlotId(int slotId)
        {
            if (!IsValidSlotId(slotId))
                return;

            var meta = LoadMeta();
            meta.lastSlotId = slotId;
            SaveMeta(meta);
        }

        public List<SaveData> ListExistingSlots()
        {
            EnsureFolders();
            var list = new List<SaveData>();

            foreach (int i in GetExistingSlotIds())
            {
                try
                {
                    if (TryReadSlotData(i, out SaveData normalized))
                        list.Add(normalized);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[SaveService] Failed reading slot {i}: {e.Message}");
                }
            }

            list.Sort((a, b) => string.Compare(b.lastPlayedUtc, a.lastPlayedUtc, StringComparison.Ordinal));
            return list;
        }

        // ---------- Flujo actual del juego ----------
        public void InitEmptyInMemory()
        {
            Current = new SaveData();
            TryNormalizeData(Current, -1, out _);
        }

        // Por ahora: NewGame crea/reescribe el SLOT 1
        public void NewGame(string displayName = "Slot 1", string mode = "Single", int slotId = DefaultSlotId)
        {
            if (!IsValidSlotId(slotId))
                slotId = DefaultSlotId;

            Current = new SaveData();
            Current.slotId = slotId;
            Current.displayName = displayName ?? "";
            Current.gameMode = string.IsNullOrWhiteSpace(mode) ? "Single" : mode;

            TryNormalizeData(Current, slotId, out _);

            SaveSlot(slotId);
        }

        // Por ahora: Load carga SLOT 1 (o el que pases)
        public bool Load(int slotId = DefaultSlotId)
        {
            return LoadSlot(slotId);
        }

        // Guarda el slot actual (por defecto slot 1)
        public void Save(int slotId = DefaultSlotId)
        {
            SaveSlot(slotId);
        }

        public SaveData CreateNewData(int slotId, string displayName, string mode)
        {
            if (!IsValidSlotId(slotId))
                slotId = DefaultSlotId;

            var d = new SaveData();
            d.slotId = slotId;
            d.displayName = displayName ?? "";
            d.gameMode = string.IsNullOrWhiteSpace(mode) ? "Single" : mode;
            d.lastScene = "10_World_City";
            d.lastPlayedUtc = DateTime.UtcNow.ToString("o");
            TryNormalizeData(d, slotId, out _);
            return d;
        }

        // ---------- Slots reales ----------
        public bool SaveSlot(int slotId)
        {
            if(JuegoCriminal.Networking.SteamCoopSession.IsGuest)return false;
            if (Current == null)
            {
                Debug.LogWarning("[SaveService] SaveSlot called but Current is null");
                return false;
            }

            if (!IsValidSlotId(slotId))
            {
                Debug.LogWarning($"[SaveService] Invalid slot id: {slotId}");
                return false;
            }

            if (!TryNormalizeData(Current, slotId, out SaveData normalized))
                return false;

            Current = normalized;

            EnsureFolders();

            Current.slotId = slotId;
            Current.lastPlayedUtc = DateTime.UtcNow.ToString("o");

            try
            {
                var json = JsonUtility.ToJson(Current, prettyPrint: true);
                WriteTextSafely(SlotPath(slotId), SlotBackupPath(slotId), json);

                SetLastSlotId(slotId);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] SaveSlot failed: {e.Message}");
                return false;
            }
        }

        public bool LoadSlot(int slotId)
        {
            if (!IsValidSlotId(slotId))
                return false;

            EnsureFolders();

            if (!SlotExists(slotId))
                return false;

            try
            {
                if (!TryReadSlotData(slotId, out SaveData normalized))
                    return false;

                Current = normalized;

                SetLastSlotId(slotId);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] LoadSlot failed: {e.Message}");
                return false;
            }
        }

        public void DeleteSlot(int slotId)
        {
            if (!IsValidSlotId(slotId))
                return;

            EnsureFolders();
            var path = SlotPath(slotId);
            var backupPath = SlotBackupPath(slotId);
            var temporaryPath = GetTemporaryPath(path);

            if (File.Exists(path))
                File.Delete(path);

            if (File.Exists(backupPath))
                File.Delete(backupPath);

            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);

            var meta = LoadMeta();
            if (meta.lastSlotId == slotId)
            {
                meta.lastSlotId = -1;
                SaveMeta(meta);
            }
        }

        public void SetLastScene(string sceneName)
        {
            if (Current == null) return;
            Current.lastScene = sceneName;
        }

        public bool UpdatePlayerStates(IReadOnlyList<PlayerSaveState> playerStates)
        {
            if (!HasCurrentGame)
            {
                Debug.LogWarning("[SaveService] Cannot update players without an active game.");
                return false;
            }

            if (!TryNormalizeData(Current, Current.slotId, out SaveData normalized))
                return false;

            Current = normalized;

            for (int i = 0; i < SaveData.MaxPlayers; i++)
            {
                Current.px[i] = 0f;
                Current.py[i] = 0f;
                Current.pz[i] = 0f;
                Current.hasPos[i] = false;
                Current.playerYaw[i] = 0f;
                Current.cameraPitch[i] = 0f;
                Current.hasLookRotation[i] = false;
            }

            int playerCount = playerStates != null
                ? Math.Min(playerStates.Count, SaveData.MaxPlayers)
                : 0;

            Current.playerCount = playerCount;

            for (int i = 0; i < playerCount; i++)
            {
                PlayerSaveState state = playerStates[i];

                if (!IsFinite(state.Position.x) ||
                    !IsFinite(state.Position.y) ||
                    !IsFinite(state.Position.z))
                {
                    Debug.LogWarning($"[SaveService] Ignoring invalid position for player {i}.");
                    continue;
                }

                Current.px[i] = state.Position.x;
                Current.py[i] = state.Position.y;
                Current.pz[i] = state.Position.z;
                Current.hasPos[i] = true;
                Current.positionPlayerIds[i] = string.IsNullOrEmpty(state.PlayerId) ? LegacyPlayerId(i) : state.PlayerId;

                if (state.HasLookRotation && IsFinite(state.Yaw) && IsFinite(state.Pitch))
                {
                    Current.playerYaw[i] = state.Yaw;
                    Current.cameraPitch[i] = state.Pitch;
                    Current.hasLookRotation[i] = true;
                }
            }

            UpdateLegacyPlayerPosition();
            return true;
        }

        public bool SaveCurrentSlot()
        {
            if (!HasCurrentGame)
            {
                Debug.LogWarning("[SaveService] Cannot save without an active slot.");
                return false;
            }

            return SaveSlot(Current.slotId);
        }

        public IReadOnlyList<InventoryPlacement> GetInventoryPlacements(string playerId = null)
        {
            return GetPlayerData(playerId)?.inventoryItems ?? Array.Empty<InventoryPlacement>();
        }

        public bool UpdateInventoryPlacements(IReadOnlyList<InventoryPlacement> placements, string playerId = null)
        {
            if (Current == null) return false;
            int count = placements?.Count ?? 0;
            GetPlayerData(playerId).inventoryItems = new InventoryPlacement[count];
            for (int i = 0; i < count; i++)
            {
                InventoryPlacement source = placements[i];
                GetPlayerData(playerId).inventoryItems[i] = new InventoryPlacement
                {
                    instanceId = source.instanceId,
                    itemId = source.itemId,
                    x = source.x,
                    y = source.y,
                    rotated = source.rotated,
                    rotation = source.Rotation
                };
            }
            return true;
        }

        public IReadOnlyList<string> GetEquippedItemIds(string playerId = null) => GetPlayerData(playerId)?.equippedItemIds ?? Array.Empty<string>();

        public bool UpdateEquippedItemIds(IReadOnlyList<string> itemIds, string playerId = null)
        {
            if (Current == null) return false;
            int count = itemIds?.Count ?? 0;
            GetPlayerData(playerId).equippedItemIds = new string[count];
            for (int i = 0; i < count; i++) GetPlayerData(playerId).equippedItemIds[i] = itemIds[i];
            return true;
        }

        public PrinterSaveState GetPrinterState(string persistenceId, string sceneName)
        {
            if (Current?.printers == null || string.IsNullOrWhiteSpace(persistenceId)) return null;
            for (int i = 0; i < Current.printers.Length; i++)
            {
                PrinterSaveState state = Current.printers[i];
                if (state != null && state.persistenceId == persistenceId && state.sceneName == sceneName)
                    return state;
            }
            return null;
        }

        public bool UpdatePrinterStates(string sceneName, IReadOnlyList<PrinterSaveState> states)
        {
            if (Current == null || string.IsNullOrWhiteSpace(sceneName)) return false;

            var merged = new List<PrinterSaveState>();
            if (Current.printers != null)
                for (int i = 0; i < Current.printers.Length; i++)
                    if (Current.printers[i] != null && Current.printers[i].sceneName != sceneName)
                        merged.Add(Current.printers[i]);

            if (states != null)
                for (int i = 0; i < states.Count; i++)
                    if (states[i] != null && !string.IsNullOrWhiteSpace(states[i].persistenceId))
                        merged.Add(states[i]);

            Current.printers = merged.ToArray();
            return true;
        }

        public IReadOnlyList<PlayerLoadState> GetCurrentPlayerStates()
        {
            var result = new List<PlayerLoadState>();

            if (Current == null ||
                !TryNormalizeData(Current, Current.slotId, out SaveData normalized))
            {
                return result;
            }

            Current = normalized;
            int count = Math.Min(Current.playerCount, SaveData.MaxPlayers);

            for (int i = 0; i < count; i++)
            {
                if (!Current.hasPos[i])
                    continue;

                result.Add(new PlayerLoadState(
                    i,
                    new Vector3(Current.px[i], Current.py[i], Current.pz[i]),
                    Current.playerYaw[i],
                    Current.cameraPitch[i],
                    Current.hasLookRotation[i], Current.positionPlayerIds[i]
                ));
            }

            return result;
        }

        public bool TrySpendMoney(int amount, out int remainingMoney, string playerId = null)
        {
            remainingMoney = GetPlayerData(playerId)?.money ?? 0;

            if (Current == null)
                return false;

            int normalizedAmount = NormalizePositiveAmount(amount);
            if (GetPlayerData(playerId).money < normalizedAmount)
                return false;

            GetPlayerData(playerId).money -= normalizedAmount;
            remainingMoney = GetPlayerData(playerId).money;
            return true;
        }

        public int AddMoney(int amount, string playerId = null)
        {
            if (Current == null)
                return 0;

            int normalizedAmount = NormalizePositiveAmount(amount);
            long result = (long)GetPlayerData(playerId).money + normalizedAmount;
            GetPlayerData(playerId).money = (int)Math.Min(result, int.MaxValue);
            return GetPlayerData(playerId).money;
        }

        public bool TryDepositCash(int amount, string playerId = null)
        {
            if(!HasCurrentGame || amount<=0 || GetPlayerData(playerId).money<amount || GetBankAccount(playerId)==null || GetBankAccount(playerId).balance<0 ||
                (long)GetBankAccount(playerId).balance+amount>int.MaxValue)return false;
            // Both balances change together. Never clamp one side of a transfer.
            GetPlayerData(playerId).money-=amount;
            GetBankAccount(playerId).balance+=amount;
            BankChanged?.Invoke(GetBankAccount(playerId).accountId);
            return true;
        }

        public int LoseCashOnDeath(string playerId = null)
        {
            if(!HasCurrentGame)return 0;
            int lost=GetPlayerData(playerId).money;GetPlayerData(playerId).money=0;
            return lost; // bankMoney is intentionally untouched.
        }

        public bool IsPropertyOwned(int propertyId, string playerId = null)
        {
            if (Current == null || propertyId < 0)
                return false;

            GetPropertyOwnership(playerId).ownedProperties = NormalizeOwnedProperties(GetPropertyOwnership(playerId).ownedProperties);
            return Array.IndexOf(GetPropertyOwnership(playerId).ownedProperties, propertyId) >= 0;
        }

        public bool TryAddOwnedProperty(int propertyId, string playerId = null)
        {
            if (Current == null || propertyId < 0 || IsPropertyOwnedByAnyone(propertyId))
                return false;

            int[] properties = GetPropertyOwnership(playerId).ownedProperties;
            int oldLength = properties.Length;
            Array.Resize(ref properties, oldLength + 1);
            properties[oldLength] = propertyId;
            GetPropertyOwnership(playerId).ownedProperties = properties;
            return true;
        }


        public const string HostPlayerId = "host";
        public string LocalPlayerId { get; private set; } = HostPlayerId;
        public event Action<string> BankChanged;
        internal void NotifyBankChanged(string accountId)=>BankChanged?.Invoke(accountId);
        public PropertyOwnershipData GetPropertyOwnership(string playerId=null)
        {
            var player=GetPlayerData(playerId);
            if(player==null)return null;
            return Current.gameMode=="Coop"&&Current.organization!=null&&Array.IndexOf(Current.organization.memberIds,player.playerId)>=0
                ?(PropertyOwnershipData)Current.organization:player;
        }
        public static string LegacyPlayerId(int index) => index == 0 ? HostPlayerId : "player-" + index;
        public void SetLocalPlayer(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException(nameof(playerId));
            LocalPlayerId = playerId;
        }
        public PlayerSaveData GetPlayerData(string playerId = null)
        {
            if (Current == null) return null;
            playerId = string.IsNullOrEmpty(playerId) ? LocalPlayerId : playerId;
            var data = Array.Find(Current.players, p => p.playerId == playerId);
            if (data != null) return data;
            data = new PlayerSaveData { playerId = playerId, bankAccountId = "personal:" + playerId };
            Current.players = Current.players.Append(data).ToArray();
            Current.bankAccounts = Current.bankAccounts.Append(new BankAccountData {
                accountId = data.bankAccountId, ownerId = playerId, memberIds = new[] { playerId }
            }).ToArray();
            if(Current.gameMode=="Coop")CoopOrganization.Normalize(Current);
            return data;
        }
        public BankAccountData GetBankAccount(string playerId = null)
        {
            var player = GetPlayerData(playerId);
            return player == null ? null : Array.Find(Current.bankAccounts,
                a => a.accountId == player.bankAccountId && Array.IndexOf(a.memberIds, player.playerId) >= 0);
        }
        // Explicit membership grant followed by opt-in selection; no implicit balance transfer.
        public bool GrantBankAccess(string ownerId, string accountId, string memberId)
        {
            if (!HasCurrentGame || string.IsNullOrWhiteSpace(memberId)) return false;
            var account = Array.Find(Current.bankAccounts, a => a.accountId == accountId && a.ownerId == ownerId);
            if (account == null || Array.IndexOf(account.memberIds, memberId) >= 0) return false;
            account.memberIds = account.memberIds.Append(memberId).ToArray();
            return true;
        }
        public bool SelectBankAccount(string playerId, string accountId)
        {
            if (!HasCurrentGame || string.IsNullOrWhiteSpace(playerId)) return false;
            if(Current.gameMode=="Coop"&&accountId!=Current.organization?.bankAccountId)return false;
            var account = Array.Find(Current.bankAccounts, a => a.accountId == accountId && Array.IndexOf(a.memberIds, playerId) >= 0);
            if (account == null) return false;
            GetPlayerData(playerId).bankAccountId = accountId;
            BankChanged?.Invoke(accountId);
            return true;
        }
        public bool IsPropertyOwnedByAnyone(int propertyId) =>
            Current != null && ((Current.organization!=null&&Array.IndexOf(Current.organization.ownedProperties,propertyId)>=0)||Array.Exists(Current.players, p => Array.IndexOf(p.ownedProperties, propertyId) >= 0));

        private void NormalizePlayers(SaveData data)
        {
            data.players ??= Array.Empty<PlayerSaveData>();
            data.bankAccounts ??= Array.Empty<BankAccountData>();
            if (data.players.Length == 0)
            {
                data.players = new[] { new PlayerSaveData {
                    playerId = HostPlayerId, money = data.money, inventoryItems = data.inventoryItems,
                    inventoryColumns = data.inventoryColumns, equippedItemIds = data.equippedItemIds,
                    ownedProperties = data.ownedProperties, propertyNicknames = data.propertyNicknames,
                    bankAccountId = "personal:" + HostPlayerId
                }};
                data.bankAccounts = new[] { new BankAccountData {
                    accountId = "personal:" + HostPlayerId, ownerId = HostPlayerId,
                    memberIds = new[] { HostPlayerId }, balance = data.bankMoney
                }};
            }
            data.players = data.players.Where(p => p != null && !string.IsNullOrWhiteSpace(p.playerId))
                .GroupBy(p => p.playerId).Select(g => g.First()).ToArray();
            data.bankAccounts = data.bankAccounts.Where(a => a != null && !string.IsNullOrWhiteSpace(a.accountId))
                .GroupBy(a => a.accountId).Select(g => g.First()).ToArray();
            foreach (var account in data.bankAccounts)
            {
                account.balance = Math.Max(0, account.balance);
                account.memberIds = (account.memberIds ?? Array.Empty<string>()).Append(account.ownerId).Distinct().ToArray();
            }
            foreach (var player in data.players)
            {
                player.money = Math.Max(0, player.money);
                player.ownedProperties = NormalizeOwnedProperties(player.ownedProperties);
                player.propertyNicknames ??= Array.Empty<PropertyNicknameData>();
                player.inventoryItems ??= Array.Empty<InventoryPlacement>();
                player.equippedItemIds ??= Array.Empty<string>();
                if (!Array.Exists(data.bankAccounts, a => a.accountId == player.bankAccountId && Array.IndexOf(a.memberIds, player.playerId) >= 0))
                {
                    player.bankAccountId = "personal:" + player.playerId;
                    if (!Array.Exists(data.bankAccounts, a => a.accountId == player.bankAccountId))
                        data.bankAccounts = data.bankAccounts.Append(new BankAccountData {
                            accountId = player.bankAccountId, ownerId = player.playerId, memberIds = new[] { player.playerId }
                        }).ToArray();
                }
            }
            for (int i = 0; i < data.positionPlayerIds.Length; i++)
                if (string.IsNullOrEmpty(data.positionPlayerIds[i])) data.positionPlayerIds[i] = LegacyPlayerId(i);
        }

        // ---------- Internos ----------
        private void EnsureFolders()
        {
            if (!Directory.Exists(SavesFolderPath))
                Directory.CreateDirectory(SavesFolderPath);
        }

        private bool IsValidSlotId(int slotId)
        {
            return slotId >= 1;
        }

        private HashSet<int> GetExistingSlotIds()
        {
            EnsureFolders();
            var ids = new HashSet<int>();
            string[] files = Directory.GetFiles(SavesFolderPath, "slot_*.json");

            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                const string prefix = "slot_";
                const string backupSuffix = ".backup.json";
                const string normalSuffix = ".json";
                string number;

                if (fileName.EndsWith(backupSuffix, StringComparison.OrdinalIgnoreCase))
                    number = fileName.Substring(prefix.Length, fileName.Length - prefix.Length - backupSuffix.Length);
                else if (fileName.EndsWith(normalSuffix, StringComparison.OrdinalIgnoreCase))
                    number = fileName.Substring(prefix.Length, fileName.Length - prefix.Length - normalSuffix.Length);
                else
                    continue;

                if (int.TryParse(number, out int slotId) && IsValidSlotId(slotId))
                    ids.Add(slotId);
            }

            return ids;
        }

        private int NormalizePositiveAmount(int amount)
        {
            if (amount == int.MinValue)
                return int.MaxValue;

            return Math.Abs(amount);
        }

        private void UpdateLegacyPlayerPosition()
        {
            if (Current.playerCount > 0 && Current.hasPos[0])
            {
                Current.playerX = Current.px[0];
                Current.playerY = Current.py[0];
                Current.playerZ = Current.pz[0];
                Current.hasPlayerPos = true;
                return;
            }

            Current.playerX = 0f;
            Current.playerY = 0f;
            Current.playerZ = 0f;
            Current.hasPlayerPos = false;
        }

        private bool TryReadSlotData(int slotId, out SaveData normalized)
        {
            normalized = null;

            if (TryReadSaveFile(SlotPath(slotId), slotId, out normalized))
                return true;

            string backupPath = SlotBackupPath(slotId);
            if (!TryReadSaveFile(backupPath, slotId, out normalized))
                return false;

            Debug.LogWarning($"[SaveService] Slot {slotId} recovered from backup.");
            return true;
        }

        private bool TryReadSaveFile(string path, int slotId, out SaveData normalized)
        {
            normalized = null;

            if (!File.Exists(path))
                return false;

            try
            {
                string json = File.ReadAllText(path);
                SaveData loaded = JsonUtility.FromJson<SaveData>(json);
                return TryNormalizeData(loaded, slotId, out normalized);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] Failed reading '{Path.GetFileName(path)}': {e.Message}");
                return false;
            }
        }

        public bool RenameSlot(int slotId, string newDisplayName)
        {
            if (!IsValidSlotId(slotId) || !SlotExists(slotId)) return false;

            string normalizedName = NormalizeSaveName(newDisplayName);
            if (normalizedName.Length == 0) return false;

            try
            {
                if (!TryReadSlotData(slotId, out SaveData data)) return false;
                data.displayName = normalizedName;
                WriteTextSafely(
                    SlotPath(slotId),
                    SlotBackupPath(slotId),
                    JsonUtility.ToJson(data, prettyPrint: true));

                if (Current != null && Current.slotId == slotId)
                    Current.displayName = normalizedName;

                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] RenameSlot failed: {e.Message}");
                return false;
            }
        }

        private void WriteTextSafely(string destinationPath, string backupPath, string content)
        {
            string temporaryPath = GetTemporaryPath(destinationPath);

            try
            {
                File.WriteAllText(temporaryPath, content);

                if (File.Exists(destinationPath))
                {
                    try
                    {
                        File.Replace(temporaryPath, destinationPath, backupPath);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        ReplaceWithPortableFallback(temporaryPath, destinationPath, backupPath);
                    }
                }
                else
                {
                    File.Move(temporaryPath, destinationPath);
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private void ReplaceWithPortableFallback(
            string temporaryPath,
            string destinationPath,
            string backupPath)
        {
            File.Copy(destinationPath, backupPath, true);
            File.Copy(temporaryPath, destinationPath, true);
            File.Delete(temporaryPath);
        }

        private string GetTemporaryPath(string destinationPath)
        {
            return destinationPath + ".tmp";
        }

        private bool TryNormalizeData(SaveData data, int expectedSlotId, out SaveData normalized)
        {
            normalized = data;

            if (data == null)
                return false;

            if (data.version > SaveData.CurrentVersion)
            {
                Debug.LogWarning(
                    $"[SaveService] Save version {data.version} is newer than supported version {SaveData.CurrentVersion}."
                );
                return false;
            }

            MigrateData(data);

            // Older saves have no bank field: it deserializes as zero. Preserve
            // their existing cash instead of resetting it to the new-game amount.
            data.money=Mathf.Max(0,data.money);
            data.bankMoney=Mathf.Max(0,data.bankMoney);

            data.ownedProperties = NormalizeOwnedProperties(data.ownedProperties);
            data.propertyNicknames ??= Array.Empty<PropertyNicknameData>();
            data.inventoryItems ??= Array.Empty<InventoryPlacement>();
            data.equippedItemIds ??= Array.Empty<string>();
            data.printers ??= Array.Empty<PrinterSaveState>();
            data.buildings ??= Array.Empty<JuegoCriminal.Construction.BuildRecord>();
            data.positionPlayerIds = ResizeArray(data.positionPlayerIds, SaveData.MaxPlayers);
            data.px = ResizeArray(data.px, SaveData.MaxPlayers);
            data.py = ResizeArray(data.py, SaveData.MaxPlayers);
            data.pz = ResizeArray(data.pz, SaveData.MaxPlayers);
            data.hasPos = ResizeArray(data.hasPos, SaveData.MaxPlayers);
            data.playerYaw = ResizeArray(data.playerYaw, SaveData.MaxPlayers);
            data.cameraPitch = ResizeArray(data.cameraPitch, SaveData.MaxPlayers);
            data.hasLookRotation = ResizeArray(data.hasLookRotation, SaveData.MaxPlayers);

            data.playerCount = Mathf.Clamp(data.playerCount, 0, SaveData.MaxPlayers);

            for (int i = 0; i < SaveData.MaxPlayers; i++)
            {
                if (IsFinite(data.px[i]) && IsFinite(data.py[i]) && IsFinite(data.pz[i]))
                    continue;

                data.px[i] = 0f;
                data.py[i] = 0f;
                data.pz[i] = 0f;
                data.hasPos[i] = false;
            }

            for (int i = 0; i < SaveData.MaxPlayers; i++)
            {
                if (IsFinite(data.playerYaw[i]) && IsFinite(data.cameraPitch[i]))
                    continue;

                data.playerYaw[i] = 0f;
                data.cameraPitch[i] = 0f;
                data.hasLookRotation[i] = false;
            }

            if (string.IsNullOrWhiteSpace(data.lastScene))
                data.lastScene = "10_World_City";

            data.gameMode = string.Equals(data.gameMode, "Coop", StringComparison.OrdinalIgnoreCase)
                ? "Coop"
                : "Single";

            if (IsValidSlotId(expectedSlotId))
                data.slotId = expectedSlotId;
            else if (!IsValidSlotId(data.slotId))
                data.slotId = -1;

            data.displayName = NormalizeSaveName(data.displayName);
            if (string.IsNullOrWhiteSpace(data.displayName) && IsValidSlotId(data.slotId))
                data.displayName = $"Slot {data.slotId}";

            NormalizePlayers(data);
            if(string.IsNullOrEmpty(data.worldId))data.worldId=Guid.NewGuid().ToString("N");
            if(data.gameMode=="Coop")CoopOrganization.Normalize(data);
            data.version = SaveData.CurrentVersion;
            return true;
        }

        private void MigrateData(SaveData data)
        {
            if (data.version >= 2)
                return;

            // Versión 1: una única posición legacy. Se conserva como jugador local.
            if (data.hasPlayerPos && data.playerCount <= 0)
            {
                data.px = ResizeArray(data.px, SaveData.MaxPlayers);
                data.py = ResizeArray(data.py, SaveData.MaxPlayers);
                data.pz = ResizeArray(data.pz, SaveData.MaxPlayers);
                data.hasPos = ResizeArray(data.hasPos, SaveData.MaxPlayers);

                data.px[0] = data.playerX;
                data.py[0] = data.playerY;
                data.pz[0] = data.playerZ;
                data.hasPos[0] = true;
                data.playerCount = 1;
            }
        }

        private int[] NormalizeOwnedProperties(int[] source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<int>();

            var unique = new HashSet<int>();
            var result = new List<int>(source.Length);

            for (int i = 0; i < source.Length; i++)
            {
                int propertyId = source[i];

                if (propertyId < 0 || !unique.Add(propertyId))
                    continue;

                result.Add(propertyId);
            }

            return result.ToArray();
        }

        private T[] ResizeArray<T>(T[] source, int targetLength)
        {
            var result = new T[targetLength];

            if (source != null)
                Array.Copy(source, result, Math.Min(source.Length, targetLength));

            return result;
        }

        private bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private MetaData LoadMeta()
        {
            if (TryReadMetaFile(MetaPath, out MetaData meta))
                return meta;

            if (TryReadMetaFile(MetaBackupPath, out meta))
            {
                Debug.LogWarning("[SaveService] Save metadata recovered from backup.");
                return meta;
            }

            return new MetaData();
        }

        private void SaveMeta(MetaData meta)
        {
            try
            {
                var json = JsonUtility.ToJson(meta, prettyPrint: true);
                WriteTextSafely(MetaPath, MetaBackupPath, json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] SaveMeta failed: {e.Message}");
            }
        }

        private bool TryReadMetaFile(string path, out MetaData meta)
        {
            meta = null;

            if (!File.Exists(path))
                return false;

            try
            {
                string json = File.ReadAllText(path);
                meta = JsonUtility.FromJson<MetaData>(json);
                return meta != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] Failed reading '{Path.GetFileName(path)}': {e.Message}");
                return false;
            }
        }
    }
}
