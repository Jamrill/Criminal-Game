using System;
using System.Linq;
using JuegoCriminal.Player;
using JuegoCriminal.Printing;
using UnityEngine;

namespace JuegoCriminal.Networking
{
    [Serializable] public sealed class CoopPrinterCommand { public string printer, operation, item; }
    public static class CoopPrinterCommands
    {
        public static bool Send(Printer3DController printer, string operation, string item = null)
            => printer && SteamCoopSession.Instance.Request("printer", text: JsonUtility.ToJson(new CoopPrinterCommand { printer=printer.PersistenceId, operation=operation, item=item }));

        public static bool Execute(string json, PlayerContext actor)
        {
            if (!actor || string.IsNullOrEmpty(json) || json.Length > 2048) return false;
            var command = JsonUtility.FromJson<CoopPrinterCommand>(json);
            if (command == null || string.IsNullOrEmpty(command.printer)) return false;
            var printers = UnityEngine.Object.FindObjectsByType<Printer3DController>(FindObjectsSortMode.None)
                .Where(p => p.PersistenceId == command.printer && p.gameObject.scene == actor.gameObject.scene).Take(2).ToArray();
            // Ambiguous IDs must fail closed instead of operating a different machine.
            return printers.Length == 1 && (printers[0].transform.position-actor.transform.position).sqrMagnitude <= 25
                && printers[0].ExecuteNetworkCommand(command.operation, command.item, actor);
        }
    }
}
