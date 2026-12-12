using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 엔딩 씬(Orpheus_Ending_Home)의 고대 그리스 침실. 생성기(Tools > Orpheus VR > Build Ending Home)가 참조를 연결함.
    /// 성공이면 침대에 에우리디케가 잠들어 있고, 실패면 그 자리가 비어 있음.
    /// </summary>
    public class EndingHome : MonoBehaviour
    {
        public static EndingHome Current { get; private set; }

        [Header("플레이어")]
        public Transform spawn;
        public Transform lookAt;

        [Header("침대")]
        [Tooltip("잠든 에우리디케 (성공일 때만 켬)")]
        public GameObject sleepingEurydice;
        [Tooltip("숨 쉬듯 아주 조금 움직일 부분 (잠든 그녀의 이미지)")]
        public Transform breathing;
        [Tooltip("그녀가 없는 자리에 남은 흔적 (실패일 때만 켬)")]
        public GameObject emptyPlace;
        [Tooltip("잠든 그녀를 몸의 긴 축을 따라 플레이어 쪽으로 기울이는 각도 (도). 0이면 침대에 평평히")]
        [Range(0f, 70f)] public float tiltTowardViewer = 38f;

        [Header("벽 부조")]
        public JourneyTablet tablet;

        [Header("엔딩 문구 위치 (없으면 플레이어 앞)")]
        public Transform lineAnchor;

        [Header("창밖을 보며 눈뜸 (2026-12-09 엔딩 수정)")]
        [Tooltip("켜면 침대 대신 창 앞에서 창밖을 보며 눈을 뜨고, 성공이면 뒤에 서 있는 에우리디케가 부름. 끄면 예전 침대 엔딩")]
        public bool wakeAtWindow = true;
        [Tooltip("눈뜨는 자리 (방 기준 로컬, m). 창은 서쪽 벽 x = -3")]
        public Vector3 windowSpawnLocal = new Vector3(-1.9f, 0f, 0.15f);
        [Tooltip("바라보는 곳: 창 너머")]
        public Vector3 windowLookLocal = new Vector3(-4f, 1.5f, 0.15f);
        [Tooltip("뒤에 서 있는 에우리디케 자리 (로컬). 상자와 바구니 사이 빈 바닥")]
        public Vector3 returnSpotLocal = new Vector3(0.7f, 0f, -0.35f);

        Transform windowSpawn, windowLook;

        /// <summary>눈뜨는 자리와 바라볼 곳 (wakeAtWindow면 창 앞)</summary>
        public Transform WakeSpawn { get { EnsureWindowAnchors(); return wakeAtWindow ? windowSpawn : spawn; } }
        public Transform WakeLookAt { get { EnsureWindowAnchors(); return wakeAtWindow ? windowLook : lookAt; } }
        public Vector3 ReturnSpot => transform.TransformPoint(returnSpotLocal);

        void EnsureWindowAnchors()
        {
            if (windowSpawn) return;
            windowSpawn = new GameObject("Player spawn (window, runtime)").transform;
            windowSpawn.SetParent(transform, false);
            windowSpawn.localPosition = windowSpawnLocal;
            windowLook = new GameObject("Look at (window view, runtime)").transform;
            windowLook.SetParent(transform, false);
            windowLook.localPosition = windowLookLocal;
        }

        /// <summary>잠든 그녀 재질 (귀환 영상 쿼드가 같은 셰이더·투명도를 씀)</summary>
        public Material EurydiceMaterial
        {
            get
            {
                if (!breathing) return null;
                var r = breathing.GetComponent<Renderer>();
                return r ? r.sharedMaterial : null;
            }
        }

        Vector3 breathBase;

        void Awake()
        {
            Current = this;
            if (breathing) breathBase = breathing.localScale;
            if (!GetComponent<HomeBirdsong>()) gameObject.AddComponent<HomeBirdsong>(); // 창밖 새소리
        }

        void OnDestroy() { if (Current == this) Current = null; }

        public void Prepare(JourneyRecord r)
        {
            bool brought = r != null && r.Brought;
            // 창 엔딩: 침대에 누운 그녀는 쓰지 않음 (성공이면 뒤에 서 있는 그녀로 대신)
            bool sleeping = brought && !wakeAtWindow;
            if (sleepingEurydice) sleepingEurydice.SetActive(sleeping);
            if (sleeping) TiltTowardViewer();
            if (emptyPlace) emptyPlace.SetActive(!brought);
        }

        bool tilted;

        /// <summary>
        /// 평평한 2D 이미지라 침대에 반듯이 누이면 침대 옆에서는 거의 옆면만 보임 →
        /// 머리-발 축을 중심으로 플레이어(눈 뜨는 자리) 쪽으로 기울여, 옆으로 돌아누운 듯 얼굴과 몸이 보이게.
        /// 기울이면 한쪽 끝이 매트리스에 묻히므로 그만큼 들어 올림.
        /// </summary>
        void TiltTowardViewer()
        {
            if (tilted || !breathing || !sleepingEurydice || tiltTowardViewer <= 0f) return;
            tilted = true;
            var she = sleepingEurydice.transform;
            Vector3 viewer = spawn ? spawn.position : she.position + Vector3.up;
            Vector3 axis = breathing.right; // 이미지 가로(긴 쪽) = 머리-발 방향
            Vector3 normal = -breathing.forward; // 쿼드가 보이는 면 쪽 (Unity 쿼드는 -z 면이 앞)
            if (Vector3.Dot(normal, Vector3.up) < 0f) normal = -normal;
            Vector3 toViewer = viewer - breathing.position;
            Vector3 side = Vector3.Cross(axis, Vector3.up).normalized; // 침대 가로 방향
            float sign = Vector3.Dot(toViewer, side) >= 0f ? 1f : -1f;
            // 돌렸을 때 면이 플레이어 쪽(side*sign)으로 향하는 방향을 고름
            Quaternion q = Quaternion.AngleAxis(tiltTowardViewer, axis);
            if (Vector3.Dot(q * normal, side * sign) < 0f) q = Quaternion.AngleAxis(-tiltTowardViewer, axis);
            she.rotation = q * she.rotation;
            float halfShort = breathing.lossyScale.y * 0.5f;
            she.position += Vector3.up * halfShort * Mathf.Sin(tiltTowardViewer * Mathf.Deg2Rad) * 0.45f; // 이미지 위아래 여백이 있어 다 올리면 떠 보임
        }

        void Update()
        {
            if (!breathing || !sleepingEurydice || !sleepingEurydice.activeInHierarchy) return;
            float k = 1f + 0.012f * Mathf.Sin(Time.time * 1.35f); // 느린 숨 (약 4.6초 주기)
            breathing.localScale = new Vector3(breathBase.x * k, breathBase.y, breathBase.z);
        }
    }
}
