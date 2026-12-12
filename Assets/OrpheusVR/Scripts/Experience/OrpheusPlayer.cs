using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace OrpheusVR
{
    /// <summary>
    /// 오르페우스(플레이어) 리그. OVRCameraRig 부모에 붙고 CharacterController로 동굴 바닥·경사를 따라 이동.
    /// 헤드셋: 양팔 흔들기로 앞으로 걷기(흔들면 기본 속도로 걷고 세게 흔들면 조금 빨라짐, 머리 정면 방향), 왼손 스틱 보조 이동(뒤로 당기면 뒷걸음질),
    /// 오른손 스틱 스냅 회전, A 또는 오른손 트리거 상호작용.
    /// 에디터 데스크톱 미리보기(헤드셋 없음): WASD 이동, 마우스 오른쪽 드래그 시점, E 상호작용.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class OrpheusPlayer : MonoBehaviour
    {
        [Header("References")]
        public OVRCameraRig rig;
        [Tooltip("비우면 rig.centerEyeAnchor")]
        public Transform head;

        [Header("Movement")]
        public float moveSpeed = 2.6f;
        [Tooltip("오른손 스틱 스냅 회전 각도. 0이면 스냅 회전 끔 (몸으로만 회전)")]
        public float snapAngle = 30f;
        [Range(0f, 0.9f)] public float deadZone = 0.2f;
        public bool locomotionEnabled = true;
        [Tooltip("뒷걸음 모드: 팔 흔들기·앞으로 이동 입력이 모두 뒤로 걷기가 됨 (S2-2 낙석 후 ForkCollapse가 켜고 끔)")]
        public bool reverseWalk;
        /// <summary>
        /// 값이 있으면 뒷걸음질: 팔 흔들기·스틱 입력이 이 방향(수평)으로 감. 비어 있으면 평소처럼 머리 방향으로 전진.
        /// 갈림길에서 ForkCollapse가 매 프레임 정함 (무너진 왼쪽 길을 보면 뒷걸음, 오른쪽 길을 보면 전진).
        /// </summary>
        [System.NonSerialized] public Vector3? guidedBackDir;
        /// <summary>지금 guidedBackDir로 뒷걸음질 중인지</summary>
        public bool GuidedBackstep => guidedBackDir.HasValue;

        [Header("Arm swing (팔 흔들기 이동)")]
        public bool armSwingEnabled = true;
        [Tooltip("켜면 그립 버튼을 쥐고 흔들 때만 이동 (일반 손동작 오작동 방지)")]
        public bool armSwingRequireGrip = false;
        // 보행 기준값 (성인 평상 보행): 걸음 주기 약 1.8~1.9걸음/초(반 스윙 약 0.53초), 보폭(한 걸음) 약 0.7m, 속도 약 1.3~1.4m/s.
        // 팔은 어깨 기준 앞뒤 약 30~40°(손 앞뒤 이동폭 약 0.3m) 흔들고, 한 손이 앞→뒤(또는 뒤→앞)로 한 번 갈 때 한 걸음.
        // 느리게 걸으면 팔 진폭·보폭이 함께 작아지고(0.1m → 약 0.55m), 빠르게 걸으면 커짐(0.45m → 약 0.83m).
        [Tooltip("손 앞뒤 이동폭(m, 끝에서 끝)이 0일 때의 보폭 기준값. 보폭 = 이 값 + 이동폭 × 보폭 비율")]
        public float armSwingStepBase = 0.45f;
        [Tooltip("손 앞뒤 이동폭 1m당 늘어나는 보폭(m). 평상 보행(이동폭 0.3m) → 보폭 약 0.7m")]
        public float armSwingStepPerExcursion = 0.85f;
        [Tooltip("보폭 최소·최대 (m)")]
        public Vector2 armSwingStepRange = new Vector2(0.4f, 0.85f);
        [Tooltip("이보다 작은 손 앞뒤 이동폭(m)은 걸음으로 치지 않음 (손 떨림·자세 조정 무시)")]
        public float armSwingMinExcursion = 0.08f;
        [Tooltip("반 스윙의 평균 손 속도(m/s)가 이보다 느리면 걸음 아님 (손을 앞에 두고 천천히 밀리는 움직임·몸 흔들림 무시)")]
        public float armSwingMinHandSpeed = 0.18f;
        [Tooltip("양손이 함께 흔들릴 때만 걷기 (한 손만 움직이거나 손을 앞에 들고 있을 때 밀려가지 않게)")]
        public bool armSwingRequireBothHands = true;
        [Tooltip("손이 끝점에서 이만큼(m) 되돌아와야 방향 전환으로 인정 (떨림 방지)")]
        public float armSwingReverseHysteresis = 0.025f;
        [Tooltip("반 스윙(한 걸음) 시간 범위 (초). 이보다 빠르거나 느린 흔들기는 범위 안으로 맞춤")]
        public Vector2 armSwingStepTimeRange = new Vector2(0.3f, 1.2f);
        [Tooltip("팔 흔들기 걷기 최고 속도 (m/s, 테스트 배율 적용 전). 빠른 걸음 수준")]
        public float armSwingTopSpeed = 2.2f;
        [Tooltip("앞뒤 판정 축이 머리 방향을 따라가는 시간 (초). 클수록 고개 돌림에 덜 흔들림")]
        public float armSwingAxisFollowSeconds = 0.8f;
        [Tooltip("테스트용 팔 흔들기 속도 배율. 원래(실제 보행 속도)대로 하려면 1")]
        [Range(0.5f, 3f)] public float armSwingTestMultiplier = 1.5f;
        [Tooltip("한 손만 움직일 때 인정 비율 (양손이 서로 반대로 흔들리면 1)")]
        [Range(0f, 1f)] public float armSwingOneHandFactor = 0.3f;
        [Tooltip("속도가 따라가는 빠르기. 클수록 즉각 반응, 작을수록 부드러움")]
        public float armSwingSmoothing = 6f;
        [Tooltip("흔들기를 멈춘 뒤 서서히 멈추는 빠르기")]
        public float armSwingStopSmoothing = 10f;

        [Header("Headset height (헤드셋 눈높이)")]
        [Tooltip("헤드셋 높이 미세 조정 (m). 실제 키(바닥 기준 추적)에 더함. 보통 0")]
        public float xrHeightOffset = 0f;
        [Tooltip("헤드셋이 바닥 기준이 아닌 눈높이 기준으로 추적될 때 대신 쓰는 눈높이 (m)")]
        public float xrFallbackEyeHeight = 1.65f;
        [Tooltip("헤드셋을 쓴 직후 실제 눈높이를 재서, 서 있는 키로 볼 수 없는 값(바닥이 가슴·허리에 보이는 등)이면 자동 보정")]
        public bool xrAutoHeightCheck = true;
        [Tooltip("서서 플레이할 때 정상으로 보는 눈높이 범위 (m). 벗어나면 xrFallbackEyeHeight로 맞춤")]
        public Vector2 xrStandingEyeRange = new Vector2(1.15f, 2.1f);

        [Header("Desktop preview")]
        public float desktopEyeHeight = 1.6f;
        public float mouseSensitivity = 0.12f;
        [Tooltip("데스크톱 미리보기: ←/→ 키 회전 속도(도/초)")]
        public float keyTurnSpeed = 90f;

        [Header("Interaction")]
        [Tooltip("손이 이 거리 안에 들어오면 버튼 없이도 닿은 것으로 판정 (m)")]
        public float handTouchDistance = 0.3f;

        CharacterController body;
        OVRScreenFade fader;
        readonly System.Collections.Generic.List<XRInputSubsystem> inputSubsystems = new System.Collections.Generic.List<XRInputSubsystem>();
        bool originChecked;
        float xrOriginOffset, xrAutoOffset;
        // 자동 눈높이 확인: 착용 감지 후 잠깐 기다렸다가 머리 높이를 평균
        float heightCheckWornTime = -1f, heightSampleSum;
        int heightSamples;
        bool heightChecked;
        float pitch, fallSpeed;
        bool turnReady = true;
        /// <summary>한 손의 앞뒤 흔들기 추적 (끝점 → 끝점 = 한 걸음)</summary>
        struct SwingHand
        {
            public float extreme;      // 지금 향하는 쪽의 최대 위치 (머리 정면 축, m)
            public float lastExtreme;  // 직전 끝점 위치
            public float lastTime;     // 직전 끝점 시각
            public int dir;            // +1 앞으로, -1 뒤로, 0 모름
            public float excursion;    // 마지막 반 스윙의 이동폭 (m)
            public float excursionTime;
        }
        SwingHand swingL, swingR;
        Vector3 swingAxis = Vector3.forward, lastHandL, lastHandR;
        float swingZL, swingZR;
        bool swingPrimed;
        float swingSpeed, swingTarget, lastStepTime, lastStepDuration;

        /// <summary>현재 팔 흔들기로 나오는 걷기 속도 (m/s, 디버그·튜닝용)</summary>
        public float ArmSwingSpeed => swingSpeed;
        Coroutine hapticRoutine, fadeRoutine;

        public bool IsXR => XRSettings.isDeviceActive;
        public Vector3 HeadPosition => head ? head.position : transform.position + Vector3.up * desktopEyeHeight;
        public Vector3 FeetPosition { get { Vector3 h = HeadPosition; return new Vector3(h.x, transform.position.y, h.z); } }

        /// <summary>머리 정면의 수평 방향 (정규화)</summary>
        public Vector3 HeadForwardFlat
        {
            get
            {
                if (!head) return transform.forward;
                Vector3 f = head.forward; f.y = 0f;
                if (f.sqrMagnitude < 0.01f) { f = head.up; f.y = 0f; }
                return f.sqrMagnitude < 1e-6f ? transform.forward : f.normalized;
            }
        }

        public Vector3 RightHandPosition => IsXR && rig ? rig.rightHandAnchor.position : HeadPosition + HeadForwardFlat * 0.45f - Vector3.up * 0.3f;
        public Vector3 LeftHandPosition => IsXR && rig ? rig.leftHandAnchor.position : HeadPosition + HeadForwardFlat * 0.45f - Vector3.up * 0.3f;

        /// <summary>이번 프레임에 상호작용 버튼을 눌렀는지 (A, 오른손 트리거, E)</summary>
        public bool InteractDown { get; private set; }

        void Awake()
        {
            body = GetComponent<CharacterController>();
            if (!rig) rig = GetComponentInChildren<OVRCameraRig>(true);
            if (!head && rig) head = rig.centerEyeAnchor ? rig.centerEyeAnchor : rig.transform.Find("TrackingSpace/CenterEyeAnchor");
        }

        void Start()
        {
            if (head) fader = head.GetComponent<OVRScreenFade>();
            OVRManager.HMDMounted += RequestHeightCheck;
            if (OVRManager.display != null) OVRManager.display.RecenteredPose += RequestHeightCheck;
            ApplyEyeHeight();
        }

        void ApplyEyeHeight()
        {
            if (!rig || !rig.trackingSpace) return;
            if (IsXR) EnsureFloorOrigin();
            // 헤드셋은 바닥 기준 추적(실제 키 그대로)이라 0 (+미세 조정), 바닥 기준을 못 쓰면 대신 눈높이만큼 올림. 데스크톱은 눈높이만큼
            if (IsXR) UpdateHeightCheck();
            float y = IsXR ? xrOriginOffset + xrAutoOffset + xrHeightOffset : desktopEyeHeight;
            rig.trackingSpace.localPosition = Vector3.up * y;
            if (IsXR) rig.trackingSpace.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// 추적 원점을 바닥(Floor)으로 요청하고 실제 모드를 확인 (한 번만).
        /// 눈높이(Device) 모드로 남으면 머리가 리그 바닥 근처에서 시작해 키가 낮게 느껴지므로 xrFallbackEyeHeight만큼 보정.
        /// </summary>
        void EnsureFloorOrigin()
        {
            if (originChecked) return;
            if (OVRManager.instance && OVRManager.instance.trackingOriginType != OVRManager.TrackingOrigin.FloorLevel)
                OVRManager.instance.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            SubsystemManager.GetSubsystems(inputSubsystems);
            foreach (var s in inputSubsystems)
            {
                if (s == null || !s.running) continue;
                if ((s.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0 && s.GetTrackingOriginMode() != TrackingOriginModeFlags.Floor)
                    s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
                var mode = s.GetTrackingOriginMode();
                if (mode == TrackingOriginModeFlags.Unknown) return; // 아직 준비 전: 다음 프레임에 다시
                xrOriginOffset = mode == TrackingOriginModeFlags.Device ? xrFallbackEyeHeight : 0f;
                originChecked = true;
                Debug.Log("[OrpheusPlayer] 추적 원점 " + mode + ", 높이 보정 " + xrOriginOffset + "m");
                return;
            }
        }

        /// <summary>
        /// 실제 눈높이 확인. 추적 원점이 '바닥'으로 보고돼도 런타임이 실제로는 앱을 켠 순간의 헤드셋 위치를 원점으로 쓰거나
        /// (Build And Run 때 헤드셋을 손에 들고 있으면 그 높이가 바닥이 됨) Quest 바닥 설정이 틀어지면 바닥이 가슴 높이에 보임.
        /// 착용 1초 뒤 0.5초간 머리 높이를 재서 서 있는 눈높이 범위를 벗어나면 xrFallbackEyeHeight에 맞춤.
        /// 재중심(메타 버튼 길게)이나 다시 착용하면 새로 잼. 그 사이 웅크리거나 앉는 동작에는 반응하지 않음.
        /// </summary>
        void UpdateHeightCheck()
        {
            if (!xrAutoHeightCheck || heightChecked || !originChecked || !head) return;
            bool worn = !OVRManager.instance || OVRManager.instance.isUserPresent;
            Vector3 local = head.localPosition;
            if (!worn || local == Vector3.zero) { heightCheckWornTime = -1f; heightSamples = 0; heightSampleSum = 0f; return; }
            if (heightCheckWornTime < 0f) heightCheckWornTime = Time.unscaledTime;
            float t = Time.unscaledTime - heightCheckWornTime;
            if (t < 1f) return;
            heightSampleSum += local.y; heightSamples++;
            if (t < 1.5f) return;
            float eye = xrOriginOffset + heightSampleSum / heightSamples; // 리그 바닥 기준 실제 눈높이
            xrAutoOffset = eye < xrStandingEyeRange.x || eye > xrStandingEyeRange.y ? xrFallbackEyeHeight - eye : 0f;
            heightChecked = true;
            Debug.Log("[OrpheusPlayer] 측정 눈높이 " + eye.ToString("F2") + "m, 자동 보정 " + xrAutoOffset.ToString("F2") + "m");
        }

        /// <summary>재중심·재착용 때 눈높이를 다시 잼</summary>
        void RequestHeightCheck()
        {
            // 이전 보정값은 새로 잴 때까지 유지 (측정값은 보정과 무관하게 원점 기준이라 그대로 비교 가능)
            heightChecked = false; heightCheckWornTime = -1f; heightSamples = 0; heightSampleSum = 0f;
        }

        void OnDestroy()
        {
            OVRManager.HMDMounted -= RequestHeightCheck;
            if (OVRManager.display != null) OVRManager.display.RecenteredPose -= RequestHeightCheck;
        }

        // OVRScreenFade는 옛 고정 기능 셰이더(Oculus/Unlit Transparent Color)를 써서 URP에서는 자주색(셰이더 오류 색)으로 그려짐.
        // 그래서 시작할 때 페이드 인(검정→밝음)이 자주색 화면으로 보였음. 그 머티리얼의 셰이더를 URP용 오버레이 셰이더로 바꿔 줌.
        int faderFixTries;
        void FixFaderShader()
        {
            if (!fader || faderFixTries < 0) return;
            if (++faderFixTries > 600) { faderFixTries = -1; return; }
            var field = typeof(OVRScreenFade).GetField("fadeMaterial", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var m = field != null ? field.GetValue(fader) as Material : null;
            if (!m) return; // OVRScreenFade.Start 전
            var src = Resources.Load<Material>("Ending/EndingOverlay");
            if (src && src.shader && src.shader.isSupported)
            {
                int q = m.renderQueue;
                m.shader = src.shader;
                m.SetTexture("_MainTex", Texture2D.whiteTexture);
                m.SetFloat("_AlphaOnly", 0f);
                m.renderQueue = q;
            }
            faderFixTries = -1;
        }

        void Update()
        {
            FixFaderShader();
            ApplyEyeHeight();
            var kb = Keyboard.current;
            InteractDown = (kb != null && kb.eKey.wasPressedThisFrame)
                           || OVRInput.GetDown(OVRInput.RawButton.A)
                           || OVRInput.GetDown(OVRInput.RawButton.RIndexTrigger);

            Vector2 move = Vector2.zero;
            if (IsXR)
            {
                move = OVRInput.Get(OVRInput.RawAxis2D.LThumbstick);
                float tx = OVRInput.Get(OVRInput.RawAxis2D.RThumbstick).x;
                if (snapAngle > 0f && locomotionEnabled)
                {
                    if (turnReady && Mathf.Abs(tx) > 0.7f) { transform.RotateAround(HeadPosition, Vector3.up, Mathf.Sign(tx) * snapAngle); turnReady = false; }
                    else if (Mathf.Abs(tx) < 0.3f) turnReady = true;
                }
                // XR 시뮬레이터 등 키보드가 있을 때도 ←→로 좌우 회전
                if (kb != null)
                {
                    float kt = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
                    if (kt != 0f) transform.RotateAround(HeadPosition, Vector3.up, kt * keyTurnSpeed * Time.deltaTime);
                }
                FitCapsuleToHead();
            }
            else
            {
                if (kb != null)
                {
                    move.x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                    move.y = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                    // 고개 돌리기: ←→ 좌우, ↑↓ 위아래 (마우스 우클릭 드래그 없이)
                    float turn = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
                    if (turn != 0f) transform.RotateAround(HeadPosition, Vector3.up, turn * keyTurnSpeed * Time.deltaTime);
                    float tilt = (kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0);
                    if (tilt != 0f)
                    {
                        pitch = Mathf.Clamp(pitch - tilt * keyTurnSpeed * 0.6f * Time.deltaTime, -65f, 65f);
                        if (rig && rig.trackingSpace) rig.trackingSpace.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                    }
                }
                var mouse = Mouse.current;
                if (mouse != null && mouse.rightButton.isPressed)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    transform.Rotate(0f, d.x * mouseSensitivity, 0f);
                    pitch = Mathf.Clamp(pitch - d.y * mouseSensitivity, -65f, 65f);
                    if (rig && rig.trackingSpace) rig.trackingSpace.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                }
            }

            // 뒷걸음 모드: 앞으로 가려는 입력도 뒤로 (팔 흔들기와 같은 느낌으로 미리보기)
            // 갈림길 뒷걸음 (방향은 ForkCollapse가 정함)
            Vector3 toTarget = Vector3.zero;
            if (guidedBackDir.HasValue) { toTarget = guidedBackDir.Value; toTarget.y = 0f; if (toTarget.sqrMagnitude > 1e-4f) toTarget.Normalize(); }
            bool guidedBack = toTarget.sqrMagnitude > 0.5f;

            if (reverseWalk && !guidedBack) move.y = -Mathf.Abs(move.y);
            Vector3 velocity = Vector3.zero;
            if (guidedBack && locomotionEnabled && move.magnitude > deadZone)
            {
                velocity = toTarget * Mathf.Min(1f, move.magnitude) * moveSpeed; // 스틱을 어느 쪽으로 밀어도 목표 쪽으로 뒷걸음
            }
            else if (locomotionEnabled && move.magnitude > deadZone)
            {
                Vector3 fwd = HeadForwardFlat;
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                velocity = fwd * move.y + right * move.x;
                if (velocity.sqrMagnitude > 1f) velocity.Normalize();
                velocity *= moveSpeed;
            }
            UpdateArmSwing();
            if (locomotionEnabled && swingSpeed > 0.01f)
            {
                // 스틱과 함께 쓰면 큰 쪽을 따름 (더해서 과속하지 않게)
                // 제자리 팔 흔들기는 앞뒤 구분이 없으므로 뒷걸음 모드에서는 머리 반대 방향으로 걸음
                Vector3 swing = guidedBack ? toTarget * swingSpeed
                              : HeadForwardFlat * (reverseWalk ? -swingSpeed : swingSpeed);
                if (swing.sqrMagnitude > velocity.sqrMagnitude) velocity = swing;
            }
            fallSpeed = body.isGrounded ? -1f : fallSpeed - 9.81f * Time.deltaTime;
            if (body.enabled) body.Move((velocity + Vector3.up * fallSpeed) * Time.deltaTime);
        }

        /// <summary>
        /// 팔 흔들기 → 걷기 속도 (실제 보행의 팔 스윙-보폭 관계).
        /// 컨트롤러의 실제 이동량(추적 공간 기준, 머리와 무관)을 천천히 따라가는 몸 정면 축으로 투영해 누적.
        /// 그래서 손이 가만히 있으면 고개를 돌리거나 움직여도 걸음이 생기지 않음.
        /// 손이 한쪽 끝점에서 반대쪽 끝점까지 가면(반 스윙) 한 걸음: 보폭은 손 이동폭에 비례, 속도 = 보폭 / 반 스윙 시간.
        /// 양손이 서로 반대로 흔들리면 온전히, 한 손만이면 armSwingOneHandFactor만큼 인정.
        /// </summary>
        void UpdateArmSwing()
        {
            float dt = Time.deltaTime;
            float now = Time.time;
            bool active = armSwingEnabled && locomotionEnabled && IsXR && rig && head && rig.trackingSpace && dt > 1e-5f;
            bool gripOk = !armSwingRequireGrip
                          || (OVRInput.Get(OVRInput.RawAxis1D.LHandTrigger) > 0.5f && OVRInput.Get(OVRInput.RawAxis1D.RHandTrigger) > 0.5f);
            if (active && gripOk)
            {
                // 앞뒤 축: 머리 방향을 천천히 따라가는 몸 방향 (고개를 홱 돌려도 축이 바로 돌지 않음)
                Vector3 headFwd = rig.trackingSpace.InverseTransformDirection(HeadForwardFlat);
                headFwd.y = 0f;
                if (headFwd.sqrMagnitude > 1e-6f) headFwd.Normalize(); else headFwd = Vector3.forward;
                // 손 위치는 트래킹 공간(플레이 공간) 기준. 머리 위치·방향과 무관하게 컨트롤러가 실제로 움직인 양만 씀
                Vector3 pl = rig.leftHandAnchor.localPosition, pr = rig.rightHandAnchor.localPosition;
                if (!swingPrimed)
                {
                    swingAxis = headFwd;
                    swingZL = swingZR = 0f;
                    ResetSwingHand(ref swingL, 0f, now);
                    ResetSwingHand(ref swingR, 0f, now);
                    swingPrimed = true;
                }
                else
                {
                    swingAxis = Vector3.Slerp(swingAxis, headFwd, 1f - Mathf.Exp(-dt / Mathf.Max(armSwingAxisFollowSeconds, 0.01f)));
                    swingAxis.y = 0f; swingAxis.Normalize();
                    // 프레임 간 손 이동량을 축에 투영해 누적 → 손이 정지해 있으면 고개를 어떻게 돌려도 값이 변하지 않음
                    Vector3 dl = pl - lastHandL, dr = pr - lastHandR;
                    if (dl.sqrMagnitude < 0.09f) swingZL += Vector3.Dot(dl, swingAxis); // 0.3m 넘는 순간 이동은 추적 튐으로 무시
                    if (dr.sqrMagnitude < 0.09f) swingZR += Vector3.Dot(dr, swingAxis);
                    float zl = swingZL, zr = swingZR;
                    if (TrackSwingHand(ref swingL, zl, now)) OnHalfSwing(swingL, swingR, now);
                    if (TrackSwingHand(ref swingR, zr, now)) OnHalfSwing(swingR, swingL, now);
                }
                lastHandL = pl; lastHandR = pr;
                // 다음 걸음이 평소보다 한참 늦으면 걷기를 멈춘 것으로 봄 (팔을 멈추면 반 걸음 정도 뒤 정지)
                float wait = Mathf.Clamp(lastStepDuration * 1.25f, armSwingStepTimeRange.x, armSwingStepTimeRange.y);
                if (now - lastStepTime > wait) swingTarget = 0f;
            }
            else { swingPrimed = false; swingTarget = 0f; }

            float k = swingTarget > swingSpeed ? armSwingSmoothing : armSwingStopSmoothing;
            swingSpeed = Mathf.Lerp(swingSpeed, swingTarget, 1f - Mathf.Exp(-k * dt));
            if (swingTarget == 0f && swingSpeed < 0.02f) swingSpeed = 0f;
        }

        static void ResetSwingHand(ref SwingHand h, float z, float now)
        {
            h.extreme = z; h.lastExtreme = z; h.lastTime = now; h.dir = 0; h.excursion = 0f; h.excursionTime = -10f;
        }

        /// <summary>손 위치를 따라 끝점을 갱신. 방향이 바뀌어 반 스윙이 끝나면 true</summary>
        bool TrackSwingHand(ref SwingHand h, float z, float now)
        {
            if (h.dir == 0)
            {
                // 첫 방향: 시작점에서 히스테리시스 이상 움직이면 정함
                if (Mathf.Abs(z - h.lastExtreme) > armSwingReverseHysteresis) { h.dir = z > h.lastExtreme ? 1 : -1; h.extreme = z; }
                return false;
            }
            if ((h.dir > 0 && z > h.extreme) || (h.dir < 0 && z < h.extreme)) { h.extreme = z; return false; }
            if (Mathf.Abs(z - h.extreme) < armSwingReverseHysteresis) return false;

            // 방향 전환: 직전 끝점 → 이번 끝점이 반 스윙
            float exc = Mathf.Abs(h.extreme - h.lastExtreme);
            float dur = now - h.lastTime;
            h.lastExtreme = h.extreme; h.lastTime = now;
            h.dir = -h.dir; h.extreme = z;
            // 작은 움직임, 한참 멈췄다 움직임, 느리게 밀리는 움직임은 걸음 아님
            if (exc < armSwingMinExcursion || dur > armSwingStepTimeRange.y * 1.5f || exc / Mathf.Max(dur, 1e-3f) < armSwingMinHandSpeed) return false;
            h.excursion = exc; h.excursionTime = now;
            lastStepDuration = Mathf.Clamp(dur, armSwingStepTimeRange.x, armSwingStepTimeRange.y);
            return true;
        }

        /// <summary>한 손의 반 스윙 = 한 걸음 → 목표 속도 갱신</summary>
        void OnHalfSwing(SwingHand h, SwingHand other, float now)
        {
            // 다른 손도 최근에 비슷하게 흔들었으면 양손 보행, 아니면 한 손만 흔든 것
            bool otherSwinging = now - other.excursionTime < armSwingStepTimeRange.y * 2f && other.excursion > h.excursion * 0.4f;
            float exc = otherSwinging ? (h.excursion + other.excursion) * 0.5f : h.excursion;
            float step = Mathf.Clamp(armSwingStepBase + exc * armSwingStepPerExcursion, armSwingStepRange.x, armSwingStepRange.y);
            float speed = Mathf.Min(step / lastStepDuration, armSwingTopSpeed);
            if (!otherSwinging)
            {
                if (armSwingRequireBothHands) return; // 한 손만으로는 걷지 않음 (걸음으로 세지 않아 곧 멈춤)
                speed *= armSwingOneHandFactor;
            }
            swingTarget = speed * armSwingTestMultiplier;
            lastStepTime = now;
        }

        /// <summary>몸을 기울이거나 실제로 걸어도 충돌 캡슐이 머리 아래에 오도록</summary>
        void FitCapsuleToHead()
        {
            if (!head) return;
            Vector3 local = transform.InverseTransformPoint(head.position);
            float h = Mathf.Clamp(local.y, 1.0f, 2.1f);
            body.height = h;
            body.center = new Vector3(local.x, h * 0.5f + body.skinWidth, local.z);
        }

        /// <summary>머리가 target(바닥 위치) 위에 오고, 수평 시선이 yaw(도)를 보도록 리그를 옮김</summary>
        public void TeleportTo(Vector3 feetTarget, float yaw)
        {
            bool was = body.enabled;
            body.enabled = false;
            float headYaw = Mathf.Atan2(HeadForwardFlat.x, HeadForwardFlat.z) * Mathf.Rad2Deg;
            transform.RotateAround(HeadPosition, Vector3.up, Mathf.DeltaAngle(headYaw, yaw));
            Vector3 offset = HeadPosition - transform.position; offset.y = 0f;
            transform.position = feetTarget - offset;
            pitch = 0f;
            if (!IsXR && rig && rig.trackingSpace) rig.trackingSpace.localRotation = Quaternion.identity;
            fallSpeed = 0f;
            body.enabled = was;
        }

        public void TeleportTo(Transform anchor, Transform lookAt)
        {
            if (!anchor) return;
            Vector3 d = lookAt ? lookAt.position - anchor.position : anchor.forward;
            d.y = 0f;
            TeleportTo(anchor.position, d.sqrMagnitude > 1e-4f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : anchor.eulerAngles.y);
        }

        /// <summary>손이 target에 닿았는지 (헤드셋), 또는 가까이서 버튼을 눌렀는지</summary>
        public bool Reached(Transform target, float buttonRange = 2.5f)
        {
            if (!target) return false;
            Vector3 p = target.position;
            if (IsXR && (Vector3.Distance(RightHandPosition, p) < handTouchDistance || Vector3.Distance(LeftHandPosition, p) < handTouchDistance)) return true;
            return InteractDown && Vector3.Distance(HeadPosition, p) < buttonRange;
        }

        public void Haptic(float amplitude, float seconds, bool bothHands = true)
        {
            if (hapticRoutine != null) StopCoroutine(hapticRoutine);
            hapticRoutine = StartCoroutine(HapticRoutine(amplitude, seconds, bothHands));
        }

        IEnumerator HapticRoutine(float amplitude, float seconds, bool both)
        {
            var mask = both ? OVRInput.Controller.Touch : OVRInput.Controller.RTouch;
            OVRInput.SetControllerVibration(1f, Mathf.Clamp01(amplitude), mask);
            yield return new WaitForSeconds(Mathf.Min(seconds, 1.9f));
            OVRInput.SetControllerVibration(0f, 0f, mask);
            hapticRoutine = null;
        }

        /// <summary>화면을 검게(1) 또는 밝게(0). 헤드셋에서는 OVRScreenFade 사용</summary>
        public Coroutine Fade(float to, float seconds)
        {
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(FadeRoutine(to, seconds));
            return fadeRoutine;
        }

        float fadeLevel;
        IEnumerator FadeRoutine(float to, float seconds)
        {
            float from = fadeLevel, t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                fadeLevel = Mathf.Lerp(from, to, t / Mathf.Max(seconds, 0.01f));
                if (fader) fader.SetUIFade(fadeLevel);
                yield return null;
            }
            fadeLevel = to;
            if (fader) fader.SetUIFade(fadeLevel);
            fadeRoutine = null;
        }

        void OnGUI()
        {
            if (IsXR || fadeLevel <= 0.001f) return;
            var c = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, fadeLevel);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = c;
        }

        void OnDisable()
        {
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.Touch);
        }
    }
}
