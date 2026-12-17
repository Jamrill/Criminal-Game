#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using JuegoCriminal.Construction;

public static class BathroomFurnitureSetup
{
    static readonly string[] updatedNames={"Sink","Toilet","Bathtub","Chair","Bed","Shower","Wardrobe",
        "Kitchen_cabinet_1","Kitchen_cabinet_1.5","Kitchen_cabinet_Corner",
        "Kitchen_cabinet_1_alto","Kitchen_cabinet_1.5_alto","Kitchen_cabinet_esquina_alto"};
    static bool LowDetail(Renderer r)
    {for(var t=r.transform;t;t=t.parent)if(t.name.IndexOf("_LOD",StringComparison.OrdinalIgnoreCase)>=0)return true;return false;}
    static void Check(bool value,string label){if(!value)throw new Exception(label);Debug.Log("FURNITURE_PASS "+label);}
    public static void FinishAndValidate()
    {
        InteriorLightingCorrection.ApplyCeilingFixtures();
        ValidateUpdatedModels();
        foreach(string name in new[]{"Light_point","Light_point_Cold"})
        {
            var root=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Furniture/"+name+".prefab");var light=root.GetComponentInChildren<Light>();
            Check(light.type==LightType.Point&&light.shadows==LightShadows.Soft&&light.range<=12,name+" diffuse ceiling distribution retains bounded shadowed light");
            Check(root.GetComponentsInChildren<Renderer>().All(r=>r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off),name+" emitter avoids near-plane self shadow");
        }
        ConstructionDetailValidation.Run();
        CoopValidation.Upgrade();
        Debug.Log("FURNITURE_LIGHTING_FINAL_OK");
    }
    public static void ValidateUpdatedModels()
    {
        var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        ValidateMenuAndColliders(catalog);
        var plot=new GameObject("Module placement fixture").AddComponent<BuildPlot>();plot.propertyId=997;plot.catalog=catalog;plot.Volume.isTrigger=true;plot.Volume.center=new Vector3(0,20,0);plot.Volume.size=new Vector3(100,50,100);
        var corner=catalog.entries.Single(e=>e.title=="Kitchen_cabinet_Corner");var straight=catalog.entries.Single(e=>e.title=="Kitchen_cabinet_1");
        foreach(var name in updatedNames)
        {
            var e=catalog.entries.Single(e=>e.title==name);
            Check(e.prefab&&e.useAuthoredOrigin&&e.prefab.GetComponentsInChildren<MeshRenderer>().Length>0,name+" current prefab and authored origin");
            foreach(int yaw in new[]{0,90,180,270})
            {var anchor=new Vector3(8,7,12);Check(BuildPlacement.Position(e,anchor,Quaternion.Euler(0,yaw,0))==anchor,name+" origin preserved yaw="+yaw);}
            Check(e.prefab.GetComponentsInChildren<Collider>().Length>0,name+" has collision");
            if(name=="Sink"||name=="Bathtub")
            {
                var lod=e.prefab.GetComponent<LODGroup>();Check(lod&&lod.GetLODs().Length==2,name+" two LOD levels");
                var levels=lod.GetLODs();Check(!levels[0].renderers.Intersect(levels[1].renderers).Any(),name+" no renderer in both LOD levels");
                Check(levels[1].renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount)<levels[0].renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount),name+" reduced LOD geometry");
                Check(levels[1].renderers.All(r=>r.GetComponentsInChildren<Collider>().Length==0),name+" low detail has no duplicate collider");
            }
        }
        var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Original_assets/furniture/Kitchen_cabinet_Corner.fbx");
        var mesh=source.GetComponent<MeshFilter>().sharedMesh;
        using(var data=MeshUtility.AcquireReadOnlyMeshData(mesh))
        using(var verts=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp))
        {
            data[0].GetVertices(verts);
            Check(!verts.Any(v=>v.x< -1.6f&&v.z>1.6f),"Authored corner notch matches collision boxes");
        }
        foreach(int yaw in new[]{0,90,180,270})
        {
            var q=Quaternion.Euler(0,yaw,0);
            var existing=ConstructionPersistence.Spawn(catalog,new BuildRecord{id="fixture-corner",definitionId=corner.id,propertyId=997,position=Vector3.zero,rotation=q,scale=Vector3.one,finish=-1},true,scene);
            Physics.SyncTransforms();
            var expected=q*new Vector3(-2.5f,0,0);var pointer=expected+q*new Vector3(.1f,0,.1f);
            var snapped=BuildFootprint.SnapModule(straight,plot,BuildFootprint.SnapAnchor(straight,plot,pointer,q),q,pointer);
            Check(Vector3.Distance(snapped,expected)<.001f,"Corner connects without 1m rounding gap yaw="+yaw);
            Check(BuildPlacement.IsValid(straight,plot,snapped,q,snapped),"Adjacent module permitted yaw="+yaw);
            var otherRotation=q*Quaternion.Euler(0,90,0);var expectedTurn=q*new Vector3(-1.5f,0,2.5f);
            var turn=BuildFootprint.SnapModule(straight,plot,expectedTurn+Vector3.right*.2f,otherRotation,expectedTurn);
            Check(Vector3.Distance(turn,expectedTurn)<.001f&&BuildPlacement.IsValid(straight,plot,turn,otherRotation,turn),"Second corner connector supports rotated module yaw="+yaw);
            Check(!BuildPlacement.IsValid(corner,plot,Vector3.zero,q,Vector3.zero),"Overlapping kitchen rejected yaw="+yaw);
            Check(!Physics.CheckSphere(q*new Vector3(-2,1,2),.1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"Corner walking notch stays empty yaw="+yaw);
            var saved=JsonUtility.FromJson<BuildRecord>(JsonUtility.ToJson(existing.Capture()));
            UnityEngine.Object.DestroyImmediate(existing.gameObject);
            var restored=ConstructionPersistence.Spawn(catalog,saved,true,scene);Physics.SyncTransforms();
            Check(restored.transform.position==saved.position&&Quaternion.Angle(restored.transform.rotation,q)<.001f,"Module pose survives save roundtrip yaw="+yaw);
            var resnap=BuildFootprint.SnapModule(straight,plot,expected+Vector3.right*.2f,q,expected);
            Check(Vector3.Distance(resnap,expected)<.001f,"Restored module keeps connectors yaw="+yaw);
            UnityEngine.Object.DestroyImmediate(restored.gameObject);RoomConstruction.MarkDirty();
        }
        Check(BuildFootprint.SnapAnchor(straight,plot,new Vector3(3.2f,0,5.3f),Quaternion.identity)==new Vector3(3,0,5),"Kitchen uses 1m origin lattice");
        Check(!BuildPlacement.FitsPlot(corner,plot,new Vector3(51,0,0),Quaternion.identity),"Origin placement respects plot boundary");
        foreach(string name in new[]{"Sink","Kitchen_cabinet_1_alto","Wardrobe"})
        {
            var e=catalog.entries.Single(e=>e.title==name);
            var item=ConstructionPersistence.Spawn(catalog,new BuildRecord{id="room-item",definitionId=e.id,propertyId=997,position=Vector3.zero,rotation=Quaternion.identity,scale=e.prefab.transform.localScale,finish=-1},true,scene);
            var region=new RoomGeometry.Region{min=new Vector2(-20,-20),max=new Vector2(20,20),outline=new(){new(-20,-20),new(20,-20),new(20,20),new(-20,20)}};
            var room=new RoomConstruction.Room{key="room",floor=0,ceiling=7,shape=region};
            Check(RoomUseAnalysis.Analyze(plot,new[]{room})["room"]==e.roomUse,name+" classified on supporting floor");
            UnityEngine.Object.DestroyImmediate(item.gameObject);
        }
        Debug.Log("FURNITURE_VALIDATION_OK");
    }
    static void ValidateMenuAndColliders(BuildCatalog catalog)
    {
        var report=new System.Collections.Generic.List<string>{"Muebles actualizados: menu, seleccion y colisiones (16/12/2026)"};
        var ui=new GameObject("Furniture menu validation",typeof(RectTransform));ui.SetActive(false);
        try
        {
            var view=ui.AddComponent<BuildMenuView>();
            var content=new GameObject("Content",typeof(RectTransform));content.transform.SetParent(ui.transform,false);view.content=content.transform;
            BuildEntry selected=null;
            view.Populate(catalog,BuildCategory.Furniture,e=>selected=e);
            var buttons=content.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            foreach(string name in updatedNames)
            {
                var entry=catalog.entries.Single(e=>e.title==name);
                Check(entry.category==BuildCategory.Furniture&&!entry.hiddenInMenu&&!entry.IsOpening,name+" visible in furniture category");
                Check(catalog.entries.Count(e=>e.id==entry.id)==1,name+" unique catalogue identity");
                var label=ConstructionText.Title(entry)+"\n$"+catalog.Cost(entry);
                var button=buttons.Single(b=>b.GetComponentInChildren<TMPro.TMP_Text>(true).text==label);
                selected=null;button.onClick.Invoke();Check(selected==entry,name+" actual menu button selects current entry");
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(entry.prefab);
                try
                {
                    instance.transform.position=Vector3.zero;instance.transform.rotation=Quaternion.identity;
                    Physics.SyncTransforms();
                    var colliders=instance.GetComponentsInChildren<Collider>(true);
                    Check(colliders.Length>0&&colliders.All(c=>c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy),name+" enabled solid colliders");
                    var envelope=entry.bounds;envelope.Expand(.04f);
                    Check(colliders.All(c=>envelope.Contains(c.bounds.min)&&envelope.Contains(c.bounds.max)),name+" collision follows current model bounds and origin");
                    foreach(var box in colliders.OfType<BoxCollider>())
                        Check(box.size.x>0&&box.size.y>0&&box.size.z>0,name+" positive box dimensions");
                    foreach(var mesh in colliders.OfType<MeshCollider>())
                        Check(mesh.sharedMesh&&mesh.GetComponent<MeshFilter>().sharedMesh==mesh.sharedMesh&&!LowDetail(mesh.GetComponent<Renderer>()),name+" static collision uses current detailed mesh");
                    if(entry.modular)
                    {
                        var boxes=instance.GetComponents<BoxCollider>();
                        Check(boxes.Length==entry.occupiedVolumes.Length&&colliders.Length==boxes.Length,name+" module has no extra collision volumes");
                        for(int i=0;i<boxes.Length;i++)
                            Check(boxes[i].center==entry.occupiedVolumes[i].center&&boxes[i].size==entry.occupiedVolumes[i].size,name+" placement and physical volumes agree");
                    }
                    report.Add(name+" | "+ConstructionText.Title(entry)+" | "+AssetDatabase.GetAssetPath(entry.prefab)+" | cajas="+colliders.OfType<BoxCollider>().Count()+" mallas="+colliders.OfType<MeshCollider>().Count()+" | menu/seleccion/origen OK");
                }
                finally{UnityEngine.Object.DestroyImmediate(instance);}
            }
            System.IO.File.WriteAllLines("Documentation/FurnitureMenuColliders20261216.txt",report);
        }
        finally{UnityEngine.Object.DestroyImmediate(ui);}
    }
    public static void UpdateModels()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        string backup="Documentation/FurnitureBackup/"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        System.IO.Directory.CreateDirectory(backup);System.IO.File.Copy("Assets/ConstructionCatalog.asset",backup+"/ConstructionCatalog.asset");
        var report=new System.Collections.Generic.List<string>();
        Material Mat(string path)=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/"+path+".mat")??throw new Exception("Missing material "+path);
        foreach(var name in updatedNames)
        {
            string path="Assets/Prefabs/Furniture/"+name+".prefab";
            string source="Assets/Original_assets/furniture/"+(name=="Bathtub"?"bathtub":name)+".fbx";
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(source);if(!model)throw new Exception("Missing model "+source);
            var old=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(System.IO.File.Exists(path))System.IO.File.Copy(path,backup+"/"+name+".prefab");
            long oldId=0;if(old)AssetDatabase.TryGetGUIDAndLocalFileIdentifier(old,out string _,out oldId);
            var entry=catalog.entries.FirstOrDefault(e=>e.title==name);
            var root=new GameObject(name);
            try
            {
                // Retain a saved prefab's scale (not its obsolete visual offset).
                var scale=old?old.transform.localScale:Vector3.one;root.transform.localScale=scale;
                var visual=(GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.transform.SetParent(root.transform,false);
                bool upper=name.EndsWith("_alto",StringComparison.OrdinalIgnoreCase);
                visual.transform.localPosition=upper?model.transform.localPosition:Vector3.zero;
                visual.transform.localRotation=Quaternion.identity;
                visual.transform.localScale=new Vector3(model.transform.localScale.x/scale.x,model.transform.localScale.y/scale.y,model.transform.localScale.z/scale.z);
                foreach(var c in root.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
                foreach(var g in root.GetComponentsInChildren<LODGroup>(true))UnityEngine.Object.DestroyImmediate(g);
                var renderers=root.GetComponentsInChildren<MeshRenderer>(true);
                foreach(var r in renderers)
                {
                    r.sharedMaterials=r.sharedMaterials.Select(m=>
                    {
                        string label=m?m.name.ToLowerInvariant():"";
                        if(label.Contains("glass")||label.Contains("water"))return Mat("Glass");
                        if(label.Contains("metal")||label.Contains("pomo"))return Mat("Furniture/Metal_Grafito_Satinado");
                        if(label.Contains("cojin")||label.Contains("lino"))return Mat("cloth");
                        if(label.Contains("roble")||name=="Chair"||name=="Wardrobe")return Mat("Furniture/Madera_Miel");
                        if(name=="Sink" && label.StartsWith("material"))return Mat("ImportedFinishes/Sink_Cabinet");
                        if(label.Contains("plinto")||label.Contains("patas"))return Mat("Furniture/Metal_Grafito_Satinado");
                        if(label.Contains("encimera"))return Mat("Furniture/Crema_Mate");
                        return Mat("White");
                    }).ToArray();
                }
                var low=renderers.Where(LowDetail).Cast<Renderer>().ToArray();var high=renderers.Where(r=>!LowDetail(r)).Cast<Renderer>().ToArray();
                if(low.Length>0)
                {
                    var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.18f,high),new LOD(.005f,low)});lod.RecalculateBounds();
                    report.Add(name+": LOD0="+high.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount)+" vertices, LOD1="+low.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount));
                }
                bool modular=name.StartsWith("Kitchen_cabinet",StringComparison.OrdinalIgnoreCase);
                var bounds=BuildGeometry.Bounds(root);
                var volumes=new System.Collections.Generic.List<Bounds>();
                if(modular)
                {
                    float y=upper?3.5f+.19f:0,top=upper?5.41f:2;
                    bool corner=name.IndexOf("corner",StringComparison.OrdinalIgnoreCase)>=0||name.Contains("esquina");
                    void Box(Vector3 min,Vector3 max){volumes.Add(new Bounds((min+max)*.5f,max-min));}
                    if(corner)
                    {
                        Box(new Vector3(-2.5f,y,0),new Vector3(0,top,1.5f));
                        Box(new Vector3(-1.5f,y,1.5f),new Vector3(0,top,2.5f));
                    }
                    else Box(new Vector3(name.Contains("1.5")?-1.5f:-1,y,0),new Vector3(0,top,bounds.max.z));
                    foreach(var b in volumes){var c=root.AddComponent<BoxCollider>();c.center=b.center;c.size=b.size;}
                }
                else foreach(var r in high)
                {
                    var f=r.GetComponent<MeshFilter>();if(!f||!f.sharedMesh)continue;
                    if(name=="Shower"){var c=r.gameObject.AddComponent<MeshCollider>();c.sharedMesh=f.sharedMesh;}
                    else {var c=r.gameObject.AddComponent<BoxCollider>();c.center=f.sharedMesh.bounds.center;c.size=Vector3.Max(f.sharedMesh.bounds.size,Vector3.one*.001f);}
                }
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,path);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(prefab,out string guid,out long newId);
                report.Add(name+": GUID="+guid+" root fileID="+oldId+" -> "+newId+" bounds="+bounds);
                if(entry==null)
                {
                    entry=new BuildEntry{id=guid,title=name,price=modular?150:name=="Shower"?300:250,category=BuildCategory.Furniture};
                    catalog.entries=catalog.entries.Concat(new[]{entry}).ToArray();
                }
                entry.prefab=prefab;entry.bounds=bounds;entry.useAuthoredOrigin=true;entry.modular=modular;
                entry.category=BuildCategory.Furniture;entry.hiddenInMenu=false;
                entry.occupiedVolumes=volumes.ToArray();entry.mount=BuildMount.Ground;
                entry.footprintCells=new Vector2Int(Mathf.CeilToInt(bounds.size.x/4),Mathf.CeilToInt(bounds.size.z/4));
                entry.roomUse=modular?RoomUse.Kitchen:name=="Wardrobe"||name=="Bed"?RoomUse.Bedroom:name=="Chair"?RoomUse.Dining:RoomUse.Bathroom;
                if(modular)
                {
                    float y=upper?4.5f:1;bool corner=name.IndexOf("corner",StringComparison.OrdinalIgnoreCase)>=0||name.Contains("esquina");
                    entry.connectionPoints=corner?new[]{new Vector3(-2.5f,y,.75f),new Vector3(-.75f,y,2.5f)}:
                        new[]{new Vector3(name.Contains("1.5")?-1.5f:-1,y,.75f),new Vector3(0,y,.75f)};
                    entry.connectionDirections=corner?new[]{Vector3.left,Vector3.forward}:new[]{Vector3.left,Vector3.right};
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
        System.IO.File.WriteAllLines("Documentation/FurnitureUpdate20261215.txt",report);
        Debug.Log("FURNITURE_UPDATE_OK backup="+backup);
    }
    public static void InspectUpdatedModels()
    {
        var lines=new System.Collections.Generic.List<string>();
        foreach(var path in System.IO.Directory.GetFiles("Assets/Original_assets/furniture","*.fbx"))
        {
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!model)continue;
            lines.Add("MODEL "+path+" root="+model.transform.localPosition.ToString("F3")+" rot="+model.transform.localEulerAngles+" scale="+model.transform.localScale);
            foreach(var t in model.GetComponentsInChildren<Transform>(true))
            {
                var mf=t.GetComponent<MeshFilter>();
                lines.Add("  "+t.name+" local="+t.localPosition.ToString("F3")+" world="+t.position.ToString("F3")+" rot="+t.localEulerAngles+" scale="+t.localScale+(mf&&mf.sharedMesh?" bounds="+mf.sharedMesh.bounds+" vertices="+mf.sharedMesh.vertexCount:""));
                var r=t.GetComponent<Renderer>();if(r)lines.Add("    materials="+string.Join(",",r.sharedMaterials.Select(m=>m?m.name:"NULL")));
            }
            lines.Add("BOUNDS "+BuildGeometry.Bounds(model));
        }
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        foreach(var e in catalog.entries.Where(e=>e.category==BuildCategory.Furniture))lines.Add("ENTRY "+e.title+" id="+e.id+" prefab="+AssetDatabase.GetAssetPath(e.prefab)+" bounds="+e.bounds+" scale="+(e.prefab?e.prefab.transform.localScale.ToString():"MISSING"));
        System.IO.File.WriteAllLines("Documentation/FurnitureModelsInspection.txt",lines);Debug.Log("FURNITURE_INSPECTION_OK");
    }
    public static void Run()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<BuildCatalog>("Assets/ConstructionCatalog.asset");
        Create(catalog,"Sink","Assets/Original_assets/furniture/Sink.fbx",150,false);
        Create(catalog,"Bathtub","Assets/Original_assets/furniture/bathtub.fbx",300,true);
        EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
        Debug.Log("BATHROOM_FURNITURE_OK");
    }
    static void Create(BuildCatalog catalog,string name,string source,int price,bool lod)
    {
        string path="Assets/Prefabs/Furniture/"+name+".prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(path))throw new InvalidOperationException("Refusing to overwrite existing prefab: "+path);
        var root=new GameObject(name);
        try
        {
            var visual=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source));
            visual.transform.SetParent(root.transform,false);
            var renderers=root.GetComponentsInChildren<MeshRenderer>();
            var bounds=new Bounds();bool first=true;
            foreach(var r in renderers){if(first){bounds=r.bounds;first=false;}else bounds.Encapsulate(r.bounds);}
            var box=root.AddComponent<BoxCollider>();box.center=bounds.center;box.size=bounds.size;
            if(lod)
            {
                var low=renderers.Where(r=>r.name.EndsWith("_LOD",StringComparison.OrdinalIgnoreCase)).Cast<Renderer>().ToArray();
                var high=renderers.Where(r=>!low.Contains(r)).Cast<Renderer>().ToArray();
                if(low.Length==0||high.Length==0)throw new InvalidOperationException("Missing authored bathtub LOD");
                var group=root.AddComponent<LODGroup>();
                group.SetLODs(new[]{new LOD(.2f,high),new LOD(.005f,low)});group.RecalculateBounds();
            }
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,path);
            var entry=new BuildEntry{id=AssetDatabase.AssetPathToGUID(path),title=name,prefab=prefab,
                category=BuildCategory.Furniture,bounds=bounds,price=price,roomUse=RoomUse.Bathroom,
                footprintCells=new Vector2Int(Mathf.CeilToInt(bounds.size.x/4),Mathf.CeilToInt(bounds.size.z/4))};
            catalog.entries=catalog.entries.Concat(new[]{entry}).ToArray();
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
}
#endif
