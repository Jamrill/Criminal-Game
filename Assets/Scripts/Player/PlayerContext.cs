using JuegoCriminal.Core;
using JuegoCriminal.Services;
using UnityEngine;

namespace JuegoCriminal.Player
{
    // One context per avatar. A future network spawner supplies authenticated IDs
    // and marks only its owning client's avatar as local.
    [DefaultExecutionOrder(-1000)]
    public sealed class PlayerContext : MonoBehaviour
    {
        public static PlayerContext Local { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLocal() => Local = null;
        private void OnDestroy() { if (Local == this) Local = null; }
        public string PlayerId { get; private set; }
        public bool IsLocal { get; private set; }
        public Camera ViewCamera { get; private set; }
        public SaveService Save { get; private set; }
        public EconomyService Economy { get; private set; }
        public PropertyService Properties { get; private set; }
        public PlayerSaveData Data => Save ? Save.GetPlayerData(PlayerId) : null;

        public void Initialize(string playerId, bool isLocal, Camera viewCamera)
        {
            PlayerId = playerId;
            IsLocal = isLocal;
            if (isLocal) Local = this;
            ViewCamera = isLocal ? viewCamera : null;
            Save = Bootstrapper.Instance ? Bootstrapper.Instance.SaveService : FindAnyObjectByType<SaveService>();
            if (Save && isLocal) Save.SetLocalPlayer(playerId);
            Economy = GetComponent<EconomyService>() ?? gameObject.AddComponent<EconomyService>();
            Properties = GetComponent<PropertyService>() ?? gameObject.AddComponent<PropertyService>();
            Economy.Bind(Save, playerId);
            Properties.Bind(Save, playerId);
        }

        public static PlayerContext For(Component component) => component ? component.GetComponentInParent<PlayerContext>() : null;
        public static bool AcceptsLocalInput(Component component)
        {
            var context = For(component);
            return context ? context.IsLocal : !FindAnyObjectByType<PlayerContext>();
        }
        public static EconomyService EconomyFor(Component component) => For(component)?.Economy;
        public static PropertyService PropertiesFor(Component component) => For(component)?.Properties;
        public static Camera CameraFor(Component component) => For(component)?.ViewCamera;
    }
}
