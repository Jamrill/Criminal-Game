using System;
using UnityEngine;
namespace JuegoCriminal.Construction
{
    public enum BuildCategory { Walls, Furniture }
    public enum BuildMount { Ground, Doorway, Ceiling }
    [Flags] public enum BuildAccessSides { None=0, Front=1, Back=2, Left=4, Right=8 }
    [Serializable] public sealed class BuildEntry
    {
        public string id;
        public string title;
        public BuildCategory category;
        public GameObject prefab;
        public Bounds bounds;
        public bool hiddenInMenu;
        [Tooltip("Permit this decoration/equipment on the rooftop. Walls and stairs still obey the storey limit.")]
        public bool allowedOnRooftop;
        [Min(0)] public int price;
        public BuildMount mount;
        [Tooltip("Reserved 4x4 cells along the prefab's local X/Z axes. Rotation rotates this footprint.")]
        public Vector2Int footprintCells=Vector2Int.one;
        [Tooltip("Place the authored model origin, without recentering its geometry.")]
        public bool useAuthoredOrigin;
        [Tooltip("Kitchen modules: 1 metre origin grid and matching end connectors, with physical rather than 4 metre cell occupancy.")]
        public bool modular;
        public Vector3[] connectionPoints=Array.Empty<Vector3>();
        public Vector3[] connectionDirections=Array.Empty<Vector3>();
        [Tooltip("Occupied boxes in placement coordinates; preserves the empty notch of L modules.")]
        public Bounds[] occupiedVolumes=Array.Empty<Bounds>();
        [Tooltip("Front arrow yaw in the imported prefab's local space. 0 = +Z, 90 = +X, 180 = -Z. Does not rotate or move the model.")]
        public float guideFrontYaw;
        [Tooltip("Access arrows relative to Guide Front Yaw. Select Front and Back for furniture accessible from both long sides.")]
        public BuildAccessSides guideAccessSides=BuildAccessSides.Front;
        [Header("Room classification")]
        public RoomUse roomUse;
        [Min(1)] public int roomUseWeight=1;
        [Tooltip("Hueco disponible en el marco de colocacion del prefab; solo paredes con hueco de puerta.")]
        public Bounds doorway;
        public bool IsOpening => prefab && (prefab.name.StartsWith("Wall_door_hole",StringComparison.OrdinalIgnoreCase) || prefab.name.StartsWith("Window_Wall",StringComparison.OrdinalIgnoreCase));
    }
    [CreateAssetMenu(menuName="Criminal Game/Build Catalog")]
    public sealed class BuildCatalog : ScriptableObject
    {
        public BuildEntry[] entries = Array.Empty<BuildEntry>();
        public Material[] finishes = Array.Empty<Material>();
        [Tooltip("Editor only. Ignored in every exported build; real catalogue prices are unchanged.")]
        public bool developmentFreeConstruction;
        public bool FreeConstruction
        {
            get
            {
#if UNITY_EDITOR
                return developmentFreeConstruction;
#else
                return false;
#endif
            }
        }
        public int Cost(BuildEntry entry) => FreeConstruction || entry==null ? 0 : Mathf.Max(0,entry.price);
        public BuildEntry Find(string id) => Array.Find(entries, e => e.id == id);
    }
}
