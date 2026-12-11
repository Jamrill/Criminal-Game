using System;
using UnityEngine;

namespace JuegoCriminal.Services
{
    public sealed class EconomyService : MonoBehaviour
    {
        public event Action<int> OnMoneyChanged;
        public event Action<int> OnBankMoneyChanged;

        private SaveService _save;
        public string PlayerId { get; private set; }
        public void Bind(SaveService save, string playerId)
        {
            if (_save) _save.BankChanged -= HandleBankChanged;
            _save = save; PlayerId = playerId;
            if (_save) _save.BankChanged += HandleBankChanged;
        }
        private void OnDestroy() { if (_save) _save.BankChanged -= HandleBankChanged; }
        private void HandleBankChanged(string accountId)
        {
            if (_save.GetBankAccount(PlayerId)?.accountId == accountId) OnBankMoneyChanged?.Invoke(BankMoney);
        }

        public int Money => _save != null ? (_save.GetPlayerData(PlayerId)?.money ?? 0) : 0;
        public int BankMoney => _save != null ? (_save.GetBankAccount(PlayerId)?.balance ?? 0) : 0;

        private void Awake()
        {
            if (!_save) _save = GetComponent<SaveService>();
        }

        public void SyncFromSave()
        {
            // Fuerza refresh del HUD al cargar escena / cargar slot
            OnMoneyChanged?.Invoke(Money);
            OnBankMoneyChanged?.Invoke(BankMoney);
        }

        public bool TryDepositCash(int amount)
        {
            if(JuegoCriminal.Networking.SteamCoopSession.IsGuest)return JuegoCriminal.Networking.SteamCoopSession.Instance.Request("deposit",amount:amount);
            if(!_save || !_save.TryDepositCash(amount, PlayerId))return false;
            OnMoneyChanged?.Invoke(Money);OnBankMoneyChanged?.Invoke(BankMoney);
            return true;
        }

        // Hook for the future health/death system: only cash is at risk.
        public int LoseCashOnDeath()
        {
            if(!_save)return 0;
            int lost=_save.LoseCashOnDeath(PlayerId);OnMoneyChanged?.Invoke(Money);return lost;
        }

        public bool CanAfford(int amount) => amount >= 0 && Money >= amount;

        public bool TrySpend(int amount)
        {
            if (_save == null || !_save.TrySpendMoney(amount, out int remainingMoney, PlayerId))
                return false;

            OnMoneyChanged?.Invoke(remainingMoney);

            // Guardado inmediato opcional: de momento NO lo hacemos aquí.
            // Lo guardas cuando el jugador pulse Save en el PauseMenu.
            return true;
        }

        public void AddMoney(int amount)
        {
            if (_save == null)
                return;

            int currentMoney = _save.AddMoney(amount, PlayerId);
            OnMoneyChanged?.Invoke(currentMoney);
        }
    }
}
