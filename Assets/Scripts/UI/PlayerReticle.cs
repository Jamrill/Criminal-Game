using JuegoCriminal.Player;
using UnityEngine;
using UnityEngine.UI;

namespace JuegoCriminal.UI
{
    // Native circular graphic: editable size/colours without texture assets.
    public sealed class PlayerReticle : MaskableGraphic
    {
        public Color neutralColor=new(1,1,1,.9f),enemyColor=new(1,.12f,.12f,1);
        [Min(0)] public float outlineWidth=1;
        public Color outlineColor=new(0,0,0,.65f);
        [Min(1)] public float targetDistance=100;
        public LayerMask targetMask=Physics.DefaultRaycastLayers;
        Camera viewCamera;
        readonly RaycastHit[] hits=new RaycastHit[32];
        public bool IsHostileAtCenter(Camera camera,Transform owner)
        {
            if(!camera)return false;
            var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f,0));
            int count=Physics.RaycastNonAlloc(ray,hits,targetDistance,targetMask,QueryTriggerInteraction.Ignore);
            var found=hits;
            if(count==hits.Length){found=Physics.RaycastAll(ray,targetDistance,targetMask,QueryTriggerInteraction.Ignore);count=found.Length;}
            Collider closest=null;float distance=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                var hit=found[i];
                if(owner && (hit.collider.transform==owner || hit.collider.transform.IsChildOf(owner)))continue;
                if(hit.distance<distance){distance=hit.distance;closest=hit.collider;}
            }
            var enemy=closest?closest.GetComponentInParent<EnemyTarget>():null;
            return enemy && enemy.IsHostile;
        }
        public void RefreshTarget(Transform owner)
        {
            if(!viewCamera)viewCamera=JuegoCriminal.Player.PlayerContext.CameraFor(this);
            color=IsHostileAtCenter(viewCamera,owner)?enemyColor:neutralColor;
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var center=rectTransform.rect.center;
            float radius=Mathf.Min(rectTransform.rect.width,rectTransform.rect.height)*.5f;
            Circle(radius,outlineColor);Circle(Mathf.Max(.5f,radius-outlineWidth),color);
            void Circle(float r,Color tint)
            {
                int start=vh.currentVertCount;vh.AddVert(center,tint,Vector2.zero);
                for(int i=0;i<=24;i++){float angle=i*Mathf.PI*2/24;vh.AddVert(center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*r,tint,Vector2.zero);}
                for(int i=0;i<24;i++)vh.AddTriangle(start,start+i+1,start+i+2);
            }
        }
    }
}
