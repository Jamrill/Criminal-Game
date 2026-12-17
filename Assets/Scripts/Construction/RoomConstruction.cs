using System;
using System.Collections.Generic;
using System.Linq;
using JuegoCriminal.Core;
using JuegoCriminal.Services;
using UnityEngine;
using static JuegoCriminal.Localization.GameLanguage;

namespace JuegoCriminal.Construction
{
    [DisallowMultipleComponent]
    public sealed class RoomConstruction : MonoBehaviour
    {
        [Serializable] public sealed class Room
        {
            public string key;
            public float floor,ceiling,area;
            public bool floorComplete,ceilingComplete;
            [NonSerialized]public RoomGeometry.Region shape;
            [NonSerialized]public RoomUse type;
            public float missingFloorArea,missingCeilingArea;
        }
        public ReflectionZone reflectionTemplate;
        public bool completeAutomatically=true;
        [Min(.01f)] public float minimumArea=1;
        public List<Room> rooms=new();
        public string Warning {get;private set;}
        public int PendingCost {get;private set;}
        static int revision;
        public static int Revision=>revision;
        int observed=-1,lastMoney=int.MinValue;float nextCheck;
        int observedGeometry=-1;
        IEnumerator<int> pending;
        int workingRevision;
        public bool IsRebuilding=>pending!=null;
        bool lastOwned;
        BuildPlot plot;
        readonly Dictionary<string,GameObject> reflections=new();
        // Geometry is unchanged in most rooms when one wall is sold. Keep the
        // expensive polygon subtraction, but invalidate it on exact surface or
        // opening changes (including intentionally deleted floors and stairs).
        readonly Dictionary<string,(string signature,List<List<Vector2>> missing)> coverageCache=new();
        readonly HashSet<string> rebuiltRoofs=new();
        public static void MarkDirty(){unchecked{revision++;}BuildDeletionLedger.MarkChanged();}
        // Feet can rest a few millimetres below a floor collider. Tolerances
        // between two storeys must prefer the upper floor, not list order.
        public Room At(Vector3 world)
        {
            if(!plot)plot=GetComponent<BuildPlot>();
            var point=plot.Grid.InverseTransformPoint(world);Room found=null;
            foreach(var room in rooms)
                if(room.shape!=null && point.y>=room.floor-.25f && point.y<room.ceiling &&
                    (found==null || room.floor>found.floor) && room.shape.Contains(new Vector2(point.x,point.z)))found=room;
            return found;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]static void ResetRevision()=>revision=0;
        void OnEnable(){plot=GetComponent<BuildPlot>();observed=-1;observedGeometry=-1;}
        void OnDisable(){CancelPending();foreach(var go in reflections.Values)Remove(go);reflections.Clear();}
        void CancelPending(){pending?.Dispose();pending=null;}
        static void Remove(GameObject go)
        {if(!go)return;go.SetActive(false);if(Application.isPlaying)Destroy(go);else DestroyImmediate(go);}
        void LateUpdate()
        {
            if(!plot || Time.timeScale<=0)return;
            if(pending!=null)
            {
                if(workingRevision!=revision){CancelPending();nextCheck=0;}
                else {AdvancePending();return;}
            }
            if(Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.3f;
            var app=Bootstrapper.Instance;
            var owner=FindObjectsByType<JuegoCriminal.Player.PlayerContext>(FindObjectsSortMode.None)
                .FirstOrDefault(p=>p.Properties && p.Properties.IsOwned(plot.propertyId));
            var money=owner?owner.Economy:null;
            var properties=owner?owner.Properties:null;
            bool owned=plot.CanBuild(properties);
            int balance=money?money.Money:0;
            if(observed==revision && owned==lastOwned && (PendingCost==0 || balance==lastMoney))return;
            if(observedGeometry==WallTopology.Revision && PendingCost==0 && owned==lastOwned)RefreshUses();
            else
            {
                workingRevision=revision;
                pending=RebuildSteps(completeAutomatically && owned && app && app.SaveService && app.SaveService.HasCurrentGame && !JuegoCriminal.Networking.SteamCoopSession.IsGuest,money).GetEnumerator();
                AdvancePending();
            }
            if(pending==null)observed=revision;
            lastMoney=money?money.Money:0;lastOwned=owned;
        }
        void AdvancePending()
        {
            try
            {
                if(ConstructionWork.AdvanceFrame(pending))
                {CancelPending();observed=revision;}
            }
            catch(Exception exception)
            {
                CancelPending();observed=revision;ReportFailure(exception);
            }
        }
        void ReportFailure(Exception exception)
        {
            Warning=T("Room too complex to complete safely; simplify its walls or openings","Sala demasiado compleja para completarla con seguridad; simplifica sus paredes o huecos");
            PendingCost=0;
            if(!(exception is RoomGeometry.GeometryLimitException))Debug.LogException(exception,this);
        }
        sealed class Surface
        {public float bottom,top;public PlacedBuildObject owner;public List<List<Vector2>> pieces;}
        List<Surface> Surfaces()
        {
            var result=new List<Surface>();
            foreach(var step in SurfaceSteps(result)){}
            return result;
        }
        IEnumerable<int> SurfaceSteps(List<Surface> result)
        {
            if(!plot)plot=GetComponent<BuildPlot>();if(!plot)yield break;
            foreach(var floor in plot.GetComponentsInChildren<BuildFloorCoverage>())
            {
                yield return 0;
                if(floor.GetComponentInParent<BuildPlot>()!=plot)continue;
                var marker=floor.GetComponentInParent<PlacedBuildObject>();if(marker && marker.deleted)continue;
                var patch=floor.GetComponent<RoomFloorPatch>();
                if(patch && patch.isActiveAndEnabled)
                {
                    float top=plot.Grid.InverseTransformPoint(patch.SurfacePoint).y;
                    result.Add(new Surface{owner=marker,bottom=top-RoomFloorPatch.Thickness,top=top,pieces=patch.PlanarPieces(plot.Grid).ToList()});continue;
                }
                foreach(var box in floor.GetComponentsInChildren<BoxCollider>())
                {
                    yield return 0;
                    if(!box.enabled || box.isTrigger)continue;
                    var matrix=plot.Grid.worldToLocalMatrix*box.transform.localToWorldMatrix;
                    if(Mathf.Abs(matrix.MultiplyVector(Vector3.up).normalized.y)<.999f)continue;
                    var low=box.center-box.size*.5f;var high=box.center+box.size*.5f;
                    var points=new[]{new Vector3(low.x,low.y,low.z),new Vector3(high.x,low.y,low.z),new Vector3(high.x,low.y,high.z),new Vector3(low.x,low.y,high.z)}.Select(matrix.MultiplyPoint3x4).ToArray();
                    var polygon=points.Select(p=>RoomGeometry.Snap(new Vector2(p.x,p.z))).ToList();if(RoomGeometry.SignedArea(polygon)<0)polygon.Reverse();
                    float y0=matrix.MultiplyPoint3x4(low).y,y1=matrix.MultiplyPoint3x4(high).y;
                    result.Add(new Surface{owner=marker,bottom=Mathf.Min(y0,y1),top=Mathf.Max(y0,y1),pieces=new List<List<Vector2>>{polygon}});
                }
            }
        }
        static IEnumerable<List<Vector2>> At(List<Surface> surfaces,float height,bool ceiling)
            =>surfaces.Where(s=>Mathf.Abs((ceiling?s.bottom:s.top)-height)<.06f).SelectMany(s=>s.pieces);
        public List<List<Vector2>> SurfacesAt(float height,bool ceiling)=>At(Surfaces(),height,ceiling).ToList();
        public List<List<Vector2>> SurfacesWithout(float height,bool ceiling,PlacedBuildObject excluded)
            =>At(Surfaces().Where(s=>s.owner!=excluded).ToList(),height,ceiling).ToList();
        public void RefreshForEditing()
        {
            if(observedGeometry==WallTopology.Revision)return;
            // Hover validation must not clear a pending automatic-completion
            // payment, otherwise a later balance increase would never retry it.
            string warning=Warning;int cost=PendingCost;
            Rebuild();Warning=warning;PendingCost=cost;
        }
        public void Rebuild(bool complete=false,EconomyService money=null)
        {
            // Explicit synchronous entry point for editor tools / transactions.
            // Runtime background detection always advances the same iterator.
            CancelPending();workingRevision=revision;
            try{foreach(var step in RebuildSteps(complete,money)){}}
            catch(Exception exception){ReportFailure(exception);}
        }
        public IEnumerable<int> RebuildSteps(bool complete=false,EconomyService money=null)
        {
            if(!plot)plot=GetComponent<BuildPlot>();if(!plot)yield break;
            var oldRooms=new HashSet<string>(rooms.Select(r=>r.key));
            var nextRooms=new List<Room>();
            Warning=null;PendingCost=0;
            var walls=plot.GetComponentsInChildren<WallTopology>().Where(w=>w.isActiveAndEnabled && w.GetComponentInParent<BuildPlot>()==plot && (!w.GetComponent<PlacedBuildObject>() || !w.GetComponent<PlacedBuildObject>().deleted));
            var groups=walls.GroupBy(w=>(bottom:Mathf.RoundToInt(plot.Grid.InverseTransformPoint(w.Bottom).y*20),top:Mathf.RoundToInt(plot.Grid.InverseTransformPoint(w.Bottom+plot.Grid.up*w.WorldHeight).y*20)));
            foreach(var group in groups)
            {
                if(group.Key.top/20f>plot.RooftopHeight+.06f)continue;
                var edges=group.SelectMany(WallGeometry.World).Select(span=>
                {var a=plot.Grid.InverseTransformPoint(span.a);var b=plot.Grid.InverseTransformPoint(span.b);return new RoomGeometry.Edge(new Vector2(a.x,a.z),new Vector2(b.x,b.z));});
                var regions=new List<RoomGeometry.Region>();
                foreach(var step in RoomGeometry.FindSteps(edges,regions))yield return step;
                foreach(var region in regions)
                    if(region.Area>=minimumArea && region.outline.All(p=>plot.Contains(plot.Grid.TransformPoint(new Vector3(p.x,group.Key.bottom/20f,p.y)))))
                        nextRooms.Add(new Room{shape=region,key=group.Key.bottom+":"+group.Key.top+":"+region.Key,floor=group.Key.bottom/20f,ceiling=group.Key.top/20f,area=region.Area});
                yield return 0;
            }
            rebuiltRoofs.RemoveWhere(key=>!nextRooms.Any(r=>r.key==key));
            if(observedGeometry>=0)foreach(var room in nextRooms)if(!oldRooms.Contains(room.key))rebuiltRoofs.Add(room.key);
            var surfaces=new List<Surface>();
            foreach(var step in SurfaceSteps(surfaces))yield return step;
            // Stair openings and deliberately deleted floors depend on the storey,
            // not on each room. Scan the building once per height, not twice per room.
            var openings=new Dictionary<float,List<List<Vector2>>>();
            RoomGeometry.Region WithOpenings(RoomGeometry.Region source,float height)
            {
                if(!openings.TryGetValue(height,out var holes))
                {
                    holes=StairConstruction.WithPassages(new RoomGeometry.Region{outline=new List<Vector2>()},plot,height).holes;
                    openings.Add(height,holes);
                }
                var result=new RoomGeometry.Region{outline=source.outline,min=source.min,max=source.max};result.holes.AddRange(source.holes);
                foreach(var hole in holes)
                    if(hole.Count>2 && hole.Max(p=>p.x)>source.min.x && hole.Min(p=>p.x)<source.max.x &&
                        hole.Max(p=>p.y)>source.min.y && hole.Min(p=>p.y)<source.max.y)result.holes.Add(hole);
                return result;
            }
            var usedCoverage=new HashSet<string>();
            var signatures=new Dictionary<(float,bool),string>();
            IEnumerable<int> Missing(Room room,float height,bool ceiling,List<List<Vector2>> output)
            {
                var shape=WithOpenings(room.shape,height);
                bool rebuildRoof=ceiling&&rebuiltRoofs.Contains(room.key);
                if(rebuildRoof)shape=StairConstruction.WithPassages(room.shape,plot,height,false);
                var level=(height,ceiling);
                if(!signatures.TryGetValue(level,out var signature))
                {
                    var text=new System.Text.StringBuilder();
                    void Append(IEnumerable<List<Vector2>> polygons)
                    {
                        foreach(var polygon in polygons)
                        {
                            text.Append('[');
                            foreach(var p in polygon)text.Append(p.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                                .Append(p.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append(';');
                            text.Append(']');
                        }
                    }
                    Append(At(surfaces,height,ceiling));text.Append('|');Append(openings[height]);
                    signature=text.ToString();signatures[level]=signature;
                }
                string key=room.key+(ceiling?":ceiling":":floor");usedCoverage.Add(key);
                if(rebuildRoof)signature+="|rebuilt-roof";
                if(coverageCache.TryGetValue(key,out var cached)&&cached.signature==signature){output.AddRange(cached.missing);yield break;}
                foreach(var step in RoomGeometry.MissingSteps(shape,At(surfaces,height,ceiling),output))yield return step;
                coverageCache[key]=(signature,output);
            }
            foreach(var room in nextRooms)
            {
                var missingFloor=new List<List<Vector2>>();var missingRoof=new List<List<Vector2>>();
                foreach(var step in Missing(room,room.floor,false,missingFloor))yield return step;
                foreach(var step in Missing(room,room.ceiling,true,missingRoof))yield return step;
                room.missingFloorArea=missingFloor.Sum(p=>Mathf.Abs(RoomGeometry.SignedArea(p)));
                room.missingCeilingArea=missingRoof.Sum(p=>Mathf.Abs(RoomGeometry.SignedArea(p)));
                room.floorComplete=room.missingFloorArea<.00001f;
                room.ceilingComplete=room.missingCeilingArea<.00001f;
                if(complete && (!room.floorComplete || !room.ceilingComplete))
                {
                    foreach(var step in CompleteSteps(room,missingFloor,missingRoof,money))yield return step;
                    if(room.floorComplete && room.ceilingComplete)
                    {
                        surfaces=new List<Surface>();
                        foreach(var step in SurfaceSteps(surfaces))yield return step;
                        signatures.Clear();
                    }
                }
                yield return 0;
            }
            // Publish only a complete result. Readers retain the previous rooms
            // during calculation, including when a newer edit cancels this pass.
            rooms=nextRooms;
            foreach(var room in rooms)if(room.ceilingComplete)rebuiltRoofs.Remove(room.key);
            foreach(var key in coverageCache.Keys.Where(k=>!usedCoverage.Contains(k)).ToArray())coverageCache.Remove(key);
            RefreshUses();
            observedGeometry=WallTopology.Revision;
            foreach(var step in SyncReflectionSteps())yield return step;
            if(Application.isPlaying)Physics.SyncTransforms();
        }
        void RefreshUses()
        {
            var uses=RoomUseAnalysis.Analyze(plot,rooms);
            foreach(var room in rooms)room.type=uses.TryGetValue(room.key,out var use)?use:RoomUse.None;
            var units=GetComponent<BuildingUnits>();if(units)units.Refresh(rooms);
        }
        public List<BuildRecord> PlanTiles(List<List<Vector2>> pieces,float height,BuildEntry entry)
        {
            var result=new List<BuildRecord>();
            foreach(var step in PlanTileSteps(pieces,height,entry,result)){}
            return result;
        }
        IEnumerable<int> PlanTileSteps(List<List<Vector2>> pieces,float height,BuildEntry entry,List<BuildRecord> result)
        {
            if(pieces.Count==0)yield break;
            var offset=plot.FurnitureGridOffset;
            int x0=Mathf.FloorToInt((pieces.SelectMany(p=>p).Min(p=>p.x)-offset.x)/4),x1=Mathf.CeilToInt((pieces.SelectMany(p=>p).Max(p=>p.x)-offset.x)/4);
            int z0=Mathf.FloorToInt((pieces.SelectMany(p=>p).Min(p=>p.y)-offset.y)/4),z1=Mathf.CeilToInt((pieces.SelectMany(p=>p).Max(p=>p.y)-offset.y)/4);
            if((long)(x1-x0)*(z1-z0)>4096)throw new RoomGeometry.GeometryLimitException();
            for(int x=x0;x<x1;x++)for(int z=z0;z<z1;z++)
            {
                var origin=offset+new Vector2(x*4,z*4);var polygon=new[]{origin,origin+new Vector2(4,0),origin+new Vector2(4,4),origin+new Vector2(0,4)};
                var triangles=new List<Vector3>();
                foreach(var piece in pieces)
                {
                    yield return 0;
                    var clipped=piece;
                    for(int side=0;side<4 && clipped.Count>=3;side++)clipped=RoomGeometry.Clip(clipped,polygon[side],polygon[(side+1)%4]);
                    if(clipped.Count<3 || Mathf.Abs(RoomGeometry.SignedArea(clipped))<.000001f)continue;
                    for(int i=1;i<clipped.Count-1;i++)
                    {
                        var triangle=new[]{clipped[0],clipped[i],clipped[i+1]};
                        if(!RoomGeometry.HasTriangleSurface(triangle[0],triangle[1],triangle[2]))continue;
                        // Keep the storey datum at the authored origin and put
                        // thickness in local geometry, as in the imported Floor.
                        foreach(var point in triangle)triangles.Add(new Vector3(point.x-origin.x,entry.bounds.max.y,point.y-origin.y));
                    }
                }
                if(triangles.Count==0)continue;
                var position=plot.Grid.TransformPoint(new Vector3(origin.x,height,origin.y));
                result.Add(new BuildRecord{id=Guid.NewGuid().ToString("N"),definitionId=entry.id,propertyId=plot.propertyId,sceneName=gameObject.scene.name,finish=-1,
                    position=position,rotation=plot.Grid.rotation,scale=Vector3.one,cellCenter=position,floorTriangles=triangles.ToArray()});
            }
        }
        IEnumerable<int> CompleteSteps(Room room,List<List<Vector2>> ground,List<List<Vector2>> roof,EconomyService money)
        {
            if(!money || !plot.CanBuild(money.GetComponent<PropertyService>()))yield break;
            var entry=plot.catalog?plot.catalog.entries.FirstOrDefault(e=>e.prefab && e.prefab.GetComponent<BuildFloorCoverage>()):null;
            if(entry==null){Warning=T("Room needs a floor prefab in its construction catalogue","La sala necesita un prefab de suelo en su catálogo");yield break;}
            var plan=new List<BuildRecord>();
            foreach(var step in PlanTileSteps(ground,room.floor,entry,plan))yield return step;
            foreach(var step in PlanTileSteps(roof,room.ceiling,entry,plan))yield return step;
            if(plan.Any(r=>!ConstructionPermissions.CanEdit(plot,r,money.GetComponent<PropertyService>())))
            {Warning=T("Room changes require permission from the affected owners","Los cambios de la sala requieren permiso de los propietarios afectados");yield break;}
            long cost=(long)plan.Count*plot.catalog.Cost(entry);
            if(cost>int.MaxValue || !money || !money.CanAfford((int)cost))
            {
                PendingCost=cost>int.MaxValue?int.MaxValue:(int)cost;
                Warning=T("Room: insufficient funds for floor and ceiling (${0})","Sala: saldo insuficiente para suelo y techo (${0})",PendingCost);yield break;
            }
            // Commit one paid tile at a time. Each is a complete, saveable edit;
            // cancellation leaves no unpaid objects or half-restored prefabs.
            // If another edit occurs the outer scheduler discards the remainder
            // and recomputes coverage from those actually committed tiles.
            int tileCost=plot.catalog.Cost(entry),remaining=plan.Count;
            foreach(var record in plan)
            {
                if(!money || !plot.CanBuild(money.GetComponent<PropertyService>()) ||
                    !ConstructionPermissions.CanEdit(plot,record,money.GetComponent<PropertyService>()))
                {
                    Warning=T("Room changes require permission from the affected owners","Los cambios de la sala requieren permiso de los propietarios afectados");yield break;
                }
                if(!money.TrySpend(tileCost))
                {
                    PendingCost=remaining*tileCost;
                    Warning=T("Room: insufficient funds for floor and ceiling (${0})","Sala: saldo insuficiente para suelo y techo (${0})",PendingCost);yield break;
                }
                bool success=false;
                try
                {
                    var item=ConstructionPersistence.Spawn(plot.catalog,record,true,gameObject.scene);
                    if(!item)throw new InvalidOperationException("Could not create room floor tile");
                    success=true;
                }
                catch(Exception exception)
                {
                    money.AddMoney(tileCost);
                    Warning=T("Room floor creation failed; the charge was refunded","No se pudo completar la sala; se ha devuelto el importe");Debug.LogException(exception,this);
                }
                if(!success)yield break;
                remaining--;workingRevision=revision;yield return 0;
            }
            room.floorComplete=room.ceilingComplete=true;
            room.missingFloorArea=room.missingCeilingArea=0;
        }
        IEnumerable<int> SyncReflectionSteps()
        {
            var valid=new HashSet<string>();
            foreach(var room in rooms.Where(r=>r.floorComplete && r.ceilingComplete))
            {
                yield return 0;
                valid.Add(room.key);
                var shape=room.shape;var center=(shape.min+shape.max)*.5f;
                var world=plot.Grid.TransformPoint(new Vector3(center.x,(room.floor+room.ceiling)*.5f,center.y));
                var bounds=new Bounds(world,Vector3.zero);
                foreach(float x in new[]{shape.min.x,shape.max.x})foreach(float z in new[]{shape.min.y,shape.max.y})foreach(float y in new[]{room.floor+.03f,room.ceiling-.03f})
                    bounds.Encapsulate(plot.Grid.TransformPoint(new Vector3(x,y,z)));
                Vector2 point=default;
                foreach(var step in shape.InteriorPointSteps(value=>point=value))yield return step;
                var capture=plot.Grid.TransformPoint(new Vector3(point.x,(room.floor+room.ceiling)*.5f,point.y));
                if(!reflections.TryGetValue(room.key,out var go) || !go)
                {
                    go=new GameObject("Room reflection "+(reflections.Count+1));go.transform.SetParent(transform,false);
                    go.AddComponent<ReflectionZone>();reflections[room.key]=go;
                }
                // Also update unchanged local outlines when the plot/grid moves or scales.
                go.GetComponent<ReflectionZone>().ConfigureRoom(bounds,capture,reflectionTemplate);
            }
            foreach(var key in reflections.Keys.Where(k=>!valid.Contains(k)).ToArray()){Remove(reflections[key]);reflections.Remove(key);}
        }
    }
}
