using System;
using System.Collections.Generic;
using JuegoCriminal.Player;
using JuegoCriminal.Printing;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JuegoCriminal.Services
{
    /// <summary>
    /// Recopila el estado de los objetos pertenecientes a la escena actual antes
    /// de que SaveService serialice el slot. La UI solo solicita guardar.
    /// </summary>
    public sealed class WorldSaveService : MonoBehaviour
    {
        int replicationScene;
        long replicationRevision=-1;
        Printer3DController[] replicationPrinters=Array.Empty<Printer3DController>();
        // Network updates do not need to rescan avatars (poses have their own
        // stream) or recapture unchanged buildings. Disk saves still capture all.
        public void CaptureForReplication(SaveService save,bool buildingsChanged)
        {
            if(!save || !save.HasCurrentGame || JuegoCriminal.Networking.SteamCoopSession.IsGuest)return;
            var scene=SceneManager.GetActiveScene();
            long revision=JuegoCriminal.Construction.RoomConstruction.Revision;
            if(replicationScene!=scene.handle || replicationRevision!=revision)
            {
                var found=new List<Printer3DController>();
                foreach(var root in scene.GetRootGameObjects())found.AddRange(root.GetComponentsInChildren<Printer3DController>(true));
                replicationPrinters=found.ToArray();replicationScene=scene.handle;replicationRevision=revision;
            }
            var states=new List<PrinterSaveState>(replicationPrinters.Length);
            foreach(var printer in replicationPrinters)if(printer)states.Add(printer.CaptureSaveState());
            save.UpdatePrinterStates(scene.name,states);
            if(buildingsChanged)save.UpdateBuildingStates(scene.name,JuegoCriminal.Construction.BuildDeletionLedger.CaptureScene(scene));
        }
        public bool CaptureCurrentWorld(SaveService save)
        {
            if(JuegoCriminal.Networking.SteamCoopSession.IsGuest)return false;
            if (save == null || !save.HasCurrentGame) return false;

            CapturePlayers(save);
            CapturePrinters(save);
            var buildings=JuegoCriminal.Construction.BuildDeletionLedger.CaptureScene(SceneManager.GetActiveScene());
            save.UpdateBuildingStates(SceneManager.GetActiveScene().name, buildings);
            save.SetLastScene(SceneManager.GetActiveScene().name);
            return true;
        }

        private static void CapturePlayers(SaveService save)
        {
            GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
            Array.Sort(players, (a, b) => string.CompareOrdinal(a.name, b.name));

            int count = Mathf.Min(players.Length, SaveService.MaxPlayers);
            var states = new List<PlayerSaveState>(count);
            for (int i = 0; i < count; i++)
            {
                ThirdPersonController controller = players[i].GetComponent<ThirdPersonController>();
                states.Add(new PlayerSaveState(
                    players[i].transform.position,
                    players[i].transform.eulerAngles.y,
                    controller != null ? controller.LookPitch : 0f,
                    controller != null,
                    players[i].GetComponent<PlayerContext>()?.PlayerId));
            }

            save.UpdatePlayerStates(states);
        }

        private static void CapturePrinters(SaveService save)
        {
            Printer3DController[] printers = FindObjectsByType<Printer3DController>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            var states = new List<PrinterSaveState>(printers.Length);
            for (int i = 0; i < printers.Length; i++)
                states.Add(printers[i].CaptureSaveState());

            save.UpdatePrinterStates(SceneManager.GetActiveScene().name, states);
        }
    }
}
