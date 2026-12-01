using UnityEngine;
using UnityEngine.XR;

namespace OrpheusVR
{
    /// <summary>
    /// 플레이어 손 모양(Meta XR SDK OpenXRCustomHandPrefab)을 보이게/숨기게 관리.
    /// OVRManager.controllerDrivenHandPosesType = Natural 이면 컨트롤러를 쥔 상태에서도 손가락 자세(정전식 센서)가 손 모델로 나온다.
    /// 컨트롤러를 내려놓으면 핸드 트래킹 손으로 이어진다. 손 데이터가 없을 때(데스크톱 미리보기, 추적 끊김)는 숨김.
    /// 판정(손 근접·팔 흔들기)은 계속 OVRCameraRig 손 앵커를 쓰므로 이 컴포넌트와 무관.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class OrpheusHandVisual : MonoBehaviour
    {
        public OVRHand hand;
        [Tooltip("true면 시작 시 컨트롤러 위 손 위치 앵커(Left/RightHandOnControllerAnchor)로 옮겨 컨트롤러를 쥔 손 위치에 맞춤")]
        public bool followHandOnControllerAnchor = true;
        public bool isLeft;

        Renderer[] renderers;
        bool shown = true;

        void Awake()
        {
            if (!hand) hand = GetComponent<OVRHand>();
            renderers = GetComponentsInChildren<Renderer>(true);
            SetShown(false);
        }

        void Start()
        {
            if (!followHandOnControllerAnchor) return;
            var rig = GetComponentInParent<OVRCameraRig>();
            if (!rig) return;
            Transform target = isLeft ? rig.leftHandOnControllerAnchor : rig.rightHandOnControllerAnchor;
            if (target && transform.parent != target)
            {
                transform.SetParent(target, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = Quaternion.identity;
            }
        }

        void LateUpdate()
        {
            SetShown(XRSettings.isDeviceActive && hand && hand.IsDataValid);
        }

        void SetShown(bool value)
        {
            if (shown == value || renderers == null) return;
            shown = value;
            for (int i = 0; i < renderers.Length; i++) if (renderers[i]) renderers[i].enabled = value;
        }
    }
}
