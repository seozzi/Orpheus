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

        [Header("벽 부조")]
        public JourneyTablet tablet;

        [Header("엔딩 문구 위치 (없으면 플레이어 앞)")]
        public Transform lineAnchor;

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
            if (sleepingEurydice) sleepingEurydice.SetActive(brought);
            if (emptyPlace) emptyPlace.SetActive(!brought);
        }

        void Update()
        {
            if (!breathing || !sleepingEurydice || !sleepingEurydice.activeInHierarchy) return;
            float k = 1f + 0.012f * Mathf.Sin(Time.time * 1.35f); // 느린 숨 (약 4.6초 주기)
            breathing.localScale = new Vector3(breathBase.x * k, breathBase.y, breathBase.z);
        }
    }
}
