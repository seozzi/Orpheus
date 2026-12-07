using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 동굴 리라를 받침돌 없이 공중에 띄워 둔다: 위아래로 천천히 떠오르고 아주 살짝 좌우로 흔들림.
    /// "S2-1 - Lyre pickup"(정적 아님)에 붙는다. 실제로 움직이는 것은 PropInteractionFX가 런타임에 만든
    /// 동적 복제본(같은 부모 아래)이므로, 부모를 움직이면 리라가 함께 뜬다.
    /// 상호작용 판정은 REF_Lyre 앵커 거리라서 이 움직임과 무관하다.
    /// </summary>
    public class LyreHover : MonoBehaviour
    {
        public float bobHeight = 0.06f;   // 위아래 진폭 (m)
        public float bobSeconds = 3.2f;   // 한 번 오르내리는 데 걸리는 시간
        public float swayDegrees = 2.5f;  // 좌우 기울기 (도)

        Vector3 basePos;
        Quaternion baseRot;

        void Awake()
        {
            basePos = transform.localPosition;
            baseRot = transform.localRotation;
        }

        void Update()
        {
            float t = Time.time * Mathf.PI * 2f / Mathf.Max(0.1f, bobSeconds);
            transform.localPosition = basePos + Vector3.up * (Mathf.Sin(t) * bobHeight);
            transform.localRotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.5f) * swayDegrees);
        }
    }
}
