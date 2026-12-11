using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace JuegoCriminal.Networking
{
    [Serializable] public sealed class CoopSnapshotChunk {public string transfer,data;public int index,count;}
    // Bounded compressed transfer; only the authenticated lobby owner may feed it.
    public sealed class CoopSnapshotAssembler
    {
        const int MaxBytes=16*1024*1024,ChunkBytes=24000,MaxChunks=700;
        string transfer;byte[][] parts;int received,bytes;
        public void Clear(){transfer=null;parts=null;received=bytes=0;}
        public static IEnumerable<CoopSnapshotChunk> Split(string json)
        {
            byte[] raw=Encoding.UTF8.GetBytes(json);if(raw.Length>MaxBytes)throw new InvalidDataException("World snapshot too large");
            using var output=new MemoryStream();using(var zip=new GZipStream(output,CompressionLevel.Fastest,true))zip.Write(raw,0,raw.Length);
            var packed=output.ToArray();int count=(packed.Length+ChunkBytes-1)/ChunkBytes;string id=Guid.NewGuid().ToString("N");
            for(int i=0;i<count;i++)yield return new CoopSnapshotChunk{transfer=id,index=i,count=count,data=Convert.ToBase64String(packed,i*ChunkBytes,Math.Min(ChunkBytes,packed.Length-i*ChunkBytes))};
        }
        public bool Add(CoopSnapshotChunk chunk,out string json)
        {
            json=null;
            if(chunk==null||chunk.count<1||chunk.count>MaxChunks||chunk.index<0||chunk.index>=chunk.count||chunk.transfer?.Length!=32||chunk.data==null||chunk.data.Length>32000)throw new InvalidDataException("Invalid snapshot chunk");
            if(transfer!=chunk.transfer){Clear();transfer=chunk.transfer;parts=new byte[chunk.count][];}
            if(parts.Length!=chunk.count)throw new InvalidDataException("Changed chunk count");
            if(parts[chunk.index]!=null)return false;
            var part=Convert.FromBase64String(chunk.data);bytes+=part.Length;if(bytes>MaxBytes)throw new InvalidDataException("Snapshot limit exceeded");
            parts[chunk.index]=part;if(++received!=parts.Length)return false;
            using var packed=new MemoryStream();foreach(var item in parts)packed.Write(item,0,item.Length);packed.Position=0;
            using var zip=new GZipStream(packed,CompressionMode.Decompress);using var output=new MemoryStream();var buffer=new byte[8192];int n;
            while((n=zip.Read(buffer,0,buffer.Length))>0){if(output.Length+n>MaxBytes)throw new InvalidDataException("Decompression limit exceeded");output.Write(buffer,0,n);}
            json=Encoding.UTF8.GetString(output.ToArray());Clear();return true;
        }
    }
}
