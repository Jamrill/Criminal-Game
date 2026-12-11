using JuegoCriminal.Core;
using JuegoCriminal.Player;
using JuegoCriminal.Services;
using JuegoCriminal.UI;
using UnityEngine;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.Interaction
{
    [RequireComponent(typeof(InteractableObject))]
    public sealed class BankATM : MonoBehaviour
    {
        public WorldPromptUI promptPrefab;
        public Transform promptAnchor;
        [Min(.5f)] public float interactionDistance=3;
        InteractableObject interaction;
        EconomyService economy;
        LocalPlayerMarker player;
        float nextLookup,successUntil;
        int lastDeposit;
        readonly RaycastHit[] hits=new RaycastHit[24];
        void Awake()
        {
            interaction=GetComponent<InteractableObject>();
            interaction.ConfigureRuntime("",promptPrefab,null);
            interaction.UseOwnFallbackPromptAnchor(.25f);
            interaction.AddInteractionListener(DepositFromInteraction);
        }
        void OnDestroy(){if(interaction)interaction.RemoveInteractionListener(DepositFromInteraction);}
        void Update()
        {
            if(Time.unscaledTime>=nextLookup)
            {
                nextLookup=Time.unscaledTime+.5f;
                economy=PlayerContext.Local ? PlayerContext.Local.Economy : null;
                if(!player)player=FindAnyObjectByType<LocalPlayerMarker>();
            }
            RefreshPrompt();
        }
        void DepositFromInteraction()=>TryDeposit(interaction.CurrentInteractor);
        public bool CanReach(Transform actor)
        {
            if(!actor || actor.gameObject.scene!=gameObject.scene || Vector3.Distance(actor.position,transform.position)>interactionDistance)return false;
            var capsule=actor.GetComponent<CharacterController>();
            Vector3 from=capsule?capsule.bounds.center:actor.position+Vector3.up;
            Vector3 to=promptAnchor?promptAnchor.position:transform.position+Vector3.up;
            var delta=to-from;float length=delta.magnitude;if(length<.01f)return true;
            int count=Physics.RaycastNonAlloc(from,delta/length,hits,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var found=hits;if(count==hits.Length){found=Physics.RaycastAll(from,delta/length,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);count=found.Length;}
            for(int i=0;i<count;i++)
            {
                var t=found[i].collider.transform;
                if(t==actor || t.IsChildOf(actor) || t==transform || t.IsChildOf(transform))continue;
                return false;
            }
            return true;
        }
        public bool TryDeposit(Transform actor)
        {
            if(!CanReach(actor))return false;
            var actorEconomy=PlayerContext.EconomyFor(actor);
            int cash=actorEconomy?actorEconomy.Money:0;
            if(cash<=0 || !actorEconomy.TryDepositCash(cash))return false;
            lastDeposit=cash;successUntil=Time.unscaledTime+3;RefreshPrompt();return true;
        }
        void RefreshPrompt()
        {
            if(!interaction)return;
            int cash=economy?economy.Money:0;
            bool allowed=economy && cash>0 && (long)economy.BankMoney+cash<=int.MaxValue && player && CanReach(player.transform);
            interaction.SetCanInteract(allowed);
            string key=GameInput.GetBindingDisplayString(GameInputAction.Interact,0);
            interaction.SetInteractionText(Time.unscaledTime<successUntil?T("Deposited ${0:N0}","Ingresados ${0:N0}",lastDeposit):cash<=0?
                T("ATM · No cash to deposit","Cajero · No hay efectivo para ingresar"):
                T("{0} · Deposit cash (${1:N0})","{0} · Ingresar efectivo (${1:N0})",key,cash));
        }
    }
}
