using System;
using JuegoCriminal.Interaction;
using JuegoCriminal.UI;
using JuegoCriminal.Inventory;
using UnityEngine;

namespace JuegoCriminal.Printing
{
    /// <summary>Interacción temporal hasta que exista el inventario real.</summary>
    public sealed class PrintedPartPickup : MonoBehaviour
    {
        private Action _onPickedUp;
        private InventoryItemDefinition _item;
        private bool _pickedUp;
        private Printer3DController _printer;

        public void Initialize(
            InventoryItemDefinition item,
            WorldPromptUI promptPrefab,
            string promptText,
            float promptExtraHeight,
            Action onPickedUp, Printer3DController printer = null)
        {
            _item = item;
            _printer = printer;
            _onPickedUp = onPickedUp;
            EnsureCollider();

            InteractableObject interactable = GetComponent<InteractableObject>();
            if (interactable == null)
                interactable = gameObject.AddComponent<InteractableObject>();

            interactable.ConfigureRuntime(promptText, promptPrefab, PickUp);
            interactable.UseOwnFallbackPromptAnchor(promptExtraHeight);
        }

        private void PickUp()
        {
            if (_pickedUp) return;
            if (JuegoCriminal.Networking.SteamCoopSession.IsGuest)
            {
                JuegoCriminal.Networking.CoopPrinterCommands.Send(_printer, "pickup");
                return;
            }

            var actor = GetComponent<InteractableObject>().CurrentInteractor;
            PlayerInventory inventory = actor ? actor.GetComponentInParent<PlayerInventory>() : null;
            TryPickUp(inventory);
        }

        public bool TryPickUp(PlayerInventory inventory)
        {
            if (_pickedUp || JuegoCriminal.Networking.SteamCoopSession.IsGuest) return false;
            if (inventory == null || !inventory.TryAdd(_item))
            {
                Debug.LogWarning("[Inventory] No hay espacio para recoger el objeto.", this);
                return false;
            }

            _pickedUp = true;
            _onPickedUp?.Invoke();
            Destroy(gameObject);
            return true;
        }

        private void EnsureCollider()
        {
            if (GetComponentInChildren<Collider>(true) != null) return;

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            Bounds bounds = new Bounds(transform.position, Vector3.one * 0.25f);
            bool hasBounds = false;

            for (int i = 0; i < renderers.Length; i++)
            {
                if (!hasBounds) { bounds = renderers[i].bounds; hasBounds = true; }
                else bounds.Encapsulate(renderers[i].bounds);
            }

            BoxCollider collider = gameObject.AddComponent<BoxCollider>();
            collider.center = transform.InverseTransformPoint(bounds.center);
            Vector3 scale = transform.lossyScale;
            collider.size = new Vector3(
                bounds.size.x / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                bounds.size.y / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                bounds.size.z / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
        }
    }
}
