using System.Linq;
using UnityEngine;

namespace JuegoCriminal.Construction
{
    // World NPC: never carries PlayerContext, input, wallet or private UI.
    public sealed class ShopEmployee : MonoBehaviour
    {
        public int unitId;
        public string counterId;
        public Animator animator;
        void Start()
        {
            if(!animator)animator=GetComponentInChildren<Animator>();
            if(animator){animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;animator.Play("Base Layer.Standing Idle");}
        }
        public static void Reconcile(BuildingUnits building)
        {
            if(!Application.isPlaying)return;
            var existing=building.GetComponentsInChildren<ShopEmployee>(true).ToList();
            var prefab=Resources.Load<GameObject>("NPC/ShopEmployee");if(!prefab)return;
            var capsule=prefab.GetComponent<CapsuleCollider>();float radius=capsule?capsule.radius:.75f;
            float height=capsule?capsule.height:3.5f;float center=capsule?capsule.center.y:1.9f;
            var plot=building.Plot;
            foreach(var unit in building.units.Where(u=>u.valid&&u.entrance.category==PropertyCategory.Commercial))
            {
                var employee=existing.FirstOrDefault(e=>e.unitId==unit.Id);
                var counters=plot.GetComponentsInChildren<PlacedBuildObject>().Where(p=>!p.deleted&&p.GetComponentInParent<BuildPlot>()==plot&&
                    plot.catalog.Find(p.definitionId)?.prefab?.name=="Counter").OrderBy(p=>p.persistentId);
                foreach(var counter in counters)
                {
                    var entry=plot.catalog.Find(counter.definitionId);
                    var point=counter.transform.TransformPoint(new Vector3(entry.bounds.center.x,entry.bounds.min.y,entry.bounds.min.z-radius-.2f));
                    if(!unit.Contains(point+plot.Grid.up*.2f))continue;
                    // Do not place the NPC inside a wall/shelf or over a missing floor.
                    var blockers=Physics.OverlapCapsule(point+plot.Grid.up*(center-height*.5f+radius),point+plot.Grid.up*(center+height*.5f-radius),radius,~0,QueryTriggerInteraction.Ignore)
                        .Where(c=>!employee||!c.transform.IsChildOf(employee.transform)).ToArray();
                    if(blockers.Length>0||!Physics.Raycast(point+plot.Grid.up*.3f,-plot.Grid.up,out var floor,.6f,~0,QueryTriggerInteraction.Ignore)||!floor.collider.GetComponentInParent<BuildFloorCoverage>())continue;
                    if(!employee)employee=Instantiate(prefab,building.transform).GetComponent<ShopEmployee>();
                    employee.unitId=unit.Id;employee.counterId=counter.persistentId;
                    employee.transform.SetPositionAndRotation(point,Quaternion.LookRotation(counter.transform.forward,plot.Grid.up));
                    existing.Remove(employee);break;
                }
            }
            foreach(var unused in existing){unused.gameObject.SetActive(false);Destroy(unused.gameObject);}
        }
    }
}
