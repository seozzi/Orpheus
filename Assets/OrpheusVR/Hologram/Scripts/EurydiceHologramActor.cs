using System.Collections;
using UnityEngine;

namespace OrpheusVR.Hologram
{
    public class EurydiceHologramActor : MonoBehaviour
    {
        public enum Pose { Standing, Fallen }
        public Camera viewer;
        public MeshRenderer image;
        public Texture2D standing, fallen;
        public float standingHeight=1.75f, fallenHeight=1.12f;
        [Tooltip("있으면 서 있을 때 PNG 대신 그린 스크린 영상(크로마키)을 씀. 넘어짐은 PNG")]
        public HologramVideoSource video;
        [Tooltip("바닥에서 띄우는 높이 (m). 영상 프레임 아래 여백(발이 프레임 바닥에서 1.5% 위)을 빼서 발이 바닥에 닿게")]
        public float standingLift = -0.02f, fallenLift = 0.005f;
        float groundY; bool grounded;
        public Pose CurrentPose {get;private set;}
        public float Dissolve {get;private set;}=1;
        public float Opacity {get;private set;}=1f;
        public bool IsVisible {get{return Dissolve<.99f;}}
        MaterialPropertyBlock block;
        Coroutine fade;
        void Awake(){block=new MaterialPropertyBlock();SetPose(Pose.Standing);SetDissolve(1);}
        void LateUpdate()
        {
            if(!viewer || !image)return;
            Vector3 away=transform.position-viewer.transform.position;away.y=0;
            if(away.sqrMagnitude>.001f)transform.rotation=Quaternion.LookRotation(away);
        }
        public void SetPose(Pose pose)
        {
            if(video&&pose==Pose.Standing&&CurrentPose==Pose.Fallen)video.StandUp();
            CurrentPose=pose;Texture tex=pose==Pose.Standing?standing:fallen;
            float height=pose==Pose.Standing?standingHeight:fallenHeight;
            float aspect=(float)tex.width/tex.height;
            bool useVideo=video&&video.Output&&(pose==Pose.Standing||video.HasFall);
            if(useVideo){tex=video.Output;aspect=video.Aspect;height=standingHeight;} // 영상은 같은 프레이밍(전신)이라 서기 높이 그대로
            image.transform.localScale=new Vector3(height*aspect,height,1);
            if(grounded){Vector3 q=transform.position;q.y=groundY+Lift;transform.position=q;} // 포즈마다 발 높이 다름
            if(block==null)block=new MaterialPropertyBlock();
            image.GetPropertyBlock(block);block.SetTexture("_MainTex",tex);image.SetPropertyBlock(block);
            UpdateVideo();
        }
        public void SetDissolve(float amount)
        {
            Dissolve=Mathf.Clamp01(amount);if(block==null)block=new MaterialPropertyBlock();
            image.GetPropertyBlock(block);block.SetFloat("_Dissolve",Dissolve);block.SetFloat("_Opacity",Opacity);image.SetPropertyBlock(block);
            UpdateVideo();
        }
        /// <summary>보이고 서 있을 때만 영상 디코딩</summary>
        void UpdateVideo(){if(video)video.SetActive((CurrentPose==Pose.Standing||video.HasFall)&&Dissolve<.999f);}
        /// <summary>넘어지기 영상이 있으면 그 자리에서 넘어짐 (true 반환). 없으면 false → 호출 쪽이 PNG로 전환</summary>
        public bool PlayFall()
        {
            if(!video||!video.HasFall)return false;
            video.PlayFall();SetPose(Pose.Fallen);return true; // 영상 먼저 바꿔야 SetPose가 넓은 RT·비율을 씀
        }
        /// <summary>잃는 순간 영상 (서 있을 때만). 재생 시간(초) 반환, 없으면 0 → 호출 쪽이 디졸브</summary>
        public float PlayDisappear()
        {
            if(!video||!video.HasDisappear||CurrentPose!=Pose.Standing||!IsVisible)return 0;
            video.PlayDisappear();SetPose(Pose.Standing);return video.DisappearSeconds;
        }
        /// <summary>손 내밀기 동작 (영상이 있을 때)</summary>
        public void PlayReach(){if(video&&CurrentPose==Pose.Standing)video.PlayReach();}
        public void SetOpacity(float value){Opacity=value;SetDissolve(Dissolve);}
        public void Fade(bool visible,float seconds=.8f)
        {
            if(fade!=null)StopCoroutine(fade);fade=StartCoroutine(FadeRoutine(visible,seconds));
        }
        IEnumerator FadeRoutine(bool visible,float seconds)
        {
            float start=Dissolve,end=visible?0:1;
            for(float t=0;t<seconds;t+=Time.deltaTime){SetDissolve(Mathf.Lerp(start,end,Mathf.SmoothStep(0,1,t/seconds)));yield return null;}
            SetDissolve(end);fade=null;
        }
        public void CancelFade(){if(fade!=null)StopCoroutine(fade);fade=null;}
        float Lift{get{return CurrentPose==Pose.Standing?standingLift:fallenLift;}}
        public void SetFeet(Vector3 p)
        {
            RaycastHit hit;
            if(Physics.Raycast(p+Vector3.up*2,Vector3.down,out hit,5,~0,QueryTriggerInteraction.Ignore)){groundY=hit.point.y;grounded=true;p.y=groundY+Lift;}
            transform.position=p;
        }
    }
}
