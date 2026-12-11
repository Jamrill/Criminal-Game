#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using JuegoCriminal.Networking;
using UnityEngine;
public static class CoopValidation
{
    static void Check(bool value,string name){if(!value)throw new Exception(name);Debug.Log("COOP_PASS: "+name);}
    public static void Run()
    {
        foreach(ulong id in new[]{1UL,109775241000000000UL,ulong.MaxValue})
            Check(SteamCoopSession.DecodeCode(SteamCoopSession.EncodeCode(id),out var roundTrip)&&roundTrip==id,"Lobby code round trip "+id);
        Check(!SteamCoopSession.DecodeCode("invalid",out _)&&!SteamCoopSession.DecodeCode("CG-0000000000000000",out _),"Invalid and zero lobby codes rejected");
        string source=string.Join("",Enumerable.Range(0,15000).Select(_=>Guid.NewGuid().ToString("N")))+"áéíóú 世界";
        var chunks=CoopSnapshotAssembler.Split(source).ToArray();Check(chunks.Length>1,"Large world is split into bounded packets");
        var assembler=new CoopSnapshotAssembler();string restored=null;
        Check(!assembler.Add(chunks[0],out _)&&!assembler.Add(chunks[0],out _),"Duplicate chunk does not complete transfer");
        foreach(var chunk in chunks.Skip(1).Reverse())if(assembler.Add(chunk,out var json))restored=json;
        Check(source==restored,"Out-of-order compressed world round trip preserves UTF-8");
        bool rejected=false;try{assembler.Add(new CoopSnapshotChunk{transfer=new string('a',32),count=int.MaxValue,index=0,data=""},out _);}catch(InvalidDataException){rejected=true;}
        Check(rejected,"Oversized transfer rejected before allocation");
        CoopInventoryValidation.Run();
        PropertyMarketValidation.Run();
        Debug.Log("COOP_VALIDATION_OK");
    }
}
#endif
