#if UNITY_EDITOR
using System;
using System.Linq;
using JuegoCriminal.Core;
using JuegoCriminal.Construction;
using JuegoCriminal.Networking;
using JuegoCriminal.Services;
using UnityEditor;
using UnityEngine;

// Editor only: neither this menu nor the automatic grant exists in exported builds.
[InitializeOnLoad]
public static class DevelopmentPropertyTools
{
    const string MenuPath="Tools/Criminal Game/Desarrollo/Poseer todos los edificios (Play)";
    static bool enabled;
    static string world;
    static double next;
    static DevelopmentPropertyTools()
    {
        EditorApplication.update+=Tick;
        EditorApplication.playModeStateChanged+=state=>{if(state==PlayModeStateChange.ExitingPlayMode){enabled=false;world=null;}};
    }
    [MenuItem(MenuPath)]
    static void Toggle()
    {
        enabled=!enabled;
        if(!enabled){Debug.Log("Desactivada la concesión automática. Las propiedades ya concedidas se conservan en la partida en memoria.");return;}
        world=Bootstrapper.Instance.SaveService.Current.worldId;next=0;Tick();
        Debug.Log("Desarrollo: todos los edificios y sus unidades pertenecen al jugador local (a la organización en cooperativo). También se concederán los que se carguen después en este mundo. No se ha guardado la partida ni descontado dinero.");
    }
    [MenuItem(MenuPath,true)]
    static bool Available()
    {
        Menu.SetChecked(MenuPath,enabled);
        return EditorApplication.isPlaying&&!SteamCoopSession.IsGuest&&Bootstrapper.Instance&&Bootstrapper.Instance.SaveService.HasCurrentGame;
    }
    static void Tick()
    {
        if(!enabled||!Available()||EditorApplication.timeSinceStartup<next)return;
        next=EditorApplication.timeSinceStartup+1;
        var save=Bootstrapper.Instance.SaveService;
        if(save.Current.worldId!=world){enabled=false;return;}
        var ids=UnityEngine.Object.FindObjectsByType<BuildPlot>(FindObjectsInactive.Include,FindObjectsSortMode.None).Select(p=>p.propertyId)
            .Concat(UnityEngine.Object.FindObjectsByType<PropertyEntrance>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(e=>e.TryGetComponent<PlacedBuildObject>(out var item)&&!item.deleted).Select(e=>e.unitId));
        Grant(save,ids);
    }
    public static int Grant(SaveService save,System.Collections.Generic.IEnumerable<int> properties)
    {
        if(!save||!save.HasCurrentGame||SteamCoopSession.IsGuest)return 0;
        var ids=properties.Where(id=>id>=0).ToHashSet();
        var target=save.GetPropertyOwnership();int changes=0;
        foreach(var owner in (save.Current.players??Array.Empty<PlayerSaveData>()).Cast<PropertyOwnershipData>().Append(save.Current.organization))
        {
            if(owner==null||ReferenceEquals(owner,target))continue;
            var old=owner.ownedProperties??Array.Empty<int>();var kept=old.Where(id=>!ids.Contains(id)).ToArray();
            if(old.Length!=kept.Length){changes+=old.Length-kept.Length;owner.ownedProperties=kept;}
        }
        var before=target.ownedProperties??Array.Empty<int>();var added=ids.Except(before).ToArray();
        if(added.Length>0){target.ownedProperties=before.Concat(added).ToArray();changes+=added.Length;}
        if(changes>0)
        {
            foreach(var offer in save.Current.propertyOffers??Array.Empty<PropertyOffer>())
                if(offer!=null&&!offer.closed&&(offer.propertyIds??new[]{offer.propertyId}).Any(ids.Contains))offer.closed=true;
            RoomConstruction.MarkDirty();
        }
        return changes;
    }
}
#endif
