using System.Collections.Generic;
using UnityEngine;
using JuegoCriminal.Core;
using JuegoCriminal.Services;

namespace JuegoCriminal.Scenes
{
    public sealed class PlayerSpawner : MonoBehaviour
    {
        [SerializeField] private GameObject playerPrefab;

        private readonly List<GameObject> _players = new();

        public void DespawnAll()
        {
            for (int i = 0; i < _players.Count; i++)
                if (_players[i] != null) Destroy(_players[i]);

            _players.Clear();
        }

        public void SpawnOne(
            SceneContext ctx,
            Vector3 pos,
            Quaternion rot,
            int index,
            bool restoreLookRotation = false,
            float playerYaw = 0f,
            float cameraPitch = 0f,
            string playerId = null)
        {
            // Bind identity before any inventory/UI Awake can read player data.
            var staging = new GameObject("PlayerInitialization");
            staging.SetActive(false);
            var go = Instantiate(playerPrefab, pos, rot, staging.transform);
            go.SetActive(false);
            playerId = string.IsNullOrEmpty(playerId) ? SaveService.LegacyPlayerId(index) : playerId;
            var save = Bootstrapper.Instance ? Bootstrapper.Instance.SaveService : FindAnyObjectByType<SaveService>();
            bool local = playerId == (save ? save.LocalPlayerId : SaveService.HostPlayerId);
            var context = go.GetComponent<JuegoCriminal.Player.PlayerContext>() ?? go.AddComponent<JuegoCriminal.Player.PlayerContext>();
            context.Initialize(playerId, local, local ? Camera.main : null);
            go.transform.SetParent(null, true);
            Destroy(staging);
            go.name = $"Player_{index}";
            _players.Add(go);

            if (local)
                go.AddComponent<JuegoCriminal.Player.LocalPlayerMarker>();

            if (!local)
            {
                foreach(var camera in go.GetComponentsInChildren<Camera>(true))camera.enabled=false;
                foreach(var listener in go.GetComponentsInChildren<AudioListener>(true))listener.enabled=false;
                if(go.TryGetComponent<JuegoCriminal.Player.PlayerLocomotionAnimation>(out var animation))animation.enabled=false;
                foreach (var canvas in go.GetComponentsInChildren<Canvas>(true)) canvas.gameObject.SetActive(false);
                if (go.TryGetComponent<JuegoCriminal.Player.ThirdPersonController>(out var movement)) movement.enabled = false;
                if (go.TryGetComponent<JuegoCriminal.Player.InteractorRaycast>(out var interactor)) interactor.enabled = false;
                if (go.TryGetComponent<JuegoCriminal.Inventory.InventoryMenuUI>(out var inventoryUI)) inventoryUI.enabled = false;
                if (go.TryGetComponent<JuegoCriminal.Construction.ConstructionController>(out var construction)) construction.enabled = false;
            }
            go.SetActive(true);

            if (restoreLookRotation)
            {
                var controller = go.GetComponent<JuegoCriminal.Player.ThirdPersonController>();
                if (controller != null)
                    controller.SetLookRotation(playerYaw, cameraPitch);
            }

        }

        public void SpawnFromSave(SceneContext ctx, IReadOnlyList<PlayerLoadState> savedPlayers)
        {
            if (playerPrefab == null)
            {
                Debug.LogError("[PlayerSpawner] Player Prefab is not assigned.");
                return;
            }

            if (ctx == null || ctx.playerSpawn == null)
            {
                Debug.LogError("[PlayerSpawner] SceneContext or playerSpawn is missing.");
                return;
            }

            DespawnAll();

            // Si hay datos multi-player guardados, usarlos
            if (savedPlayers != null && savedPlayers.Count > 0)
            {
                int spawnedCount = 0;

                for (int i = 0; i < savedPlayers.Count; i++)
                {
                    PlayerLoadState state = savedPlayers[i];
                    Quaternion rotation = state.HasLookRotation
                        ? Quaternion.Euler(0f, state.Yaw, 0f)
                        : ctx.playerSpawn.rotation;

                    SpawnOne(
                        ctx,
                        state.Position,
                        rotation,
                        state.Index,
                        state.HasLookRotation,
                        state.Yaw,
                        state.Pitch,
                        state.PlayerId
                    );
                    spawnedCount++;
                }

                if (spawnedCount > 0)
                {
                    var localSave = Bootstrapper.Instance ? Bootstrapper.Instance.SaveService : FindAnyObjectByType<SaveService>();
                    string localId = localSave ? localSave.LocalPlayerId : SaveService.HostPlayerId;
                    if (!_players.Exists(p => p.GetComponent<JuegoCriminal.Player.PlayerContext>().IsLocal))
                        SpawnOne(ctx, ctx.playerSpawn.position, ctx.playerSpawn.rotation, 0, playerId: localId);
                    Debug.Log("[PlayerSpawner] Spawned from save. Count: " + spawnedCount);
                    return;
                }

                Debug.LogWarning("[PlayerSpawner] Save had no valid player positions. Using scene spawn.");
            }

            // Fallback: spawnear 1 en playerSpawn
            var currentSave = Bootstrapper.Instance ? Bootstrapper.Instance.SaveService : FindAnyObjectByType<SaveService>();
            SpawnOne(ctx, ctx.playerSpawn.position, ctx.playerSpawn.rotation, 0,
                playerId: currentSave ? currentSave.LocalPlayerId : SaveService.HostPlayerId);
            Debug.Log("[PlayerSpawner] Spawned default player at playerSpawn.");
        }

    }
}
