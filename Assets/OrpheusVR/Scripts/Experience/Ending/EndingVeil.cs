using System.Collections;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 머리(카메라)를 감싸는 작은 구에 단색을 칠해 화면 전체를 흰빛/검정으로 덮음.
    /// 깊이 무시 셰이더라 가구·벽에 가려지지 않고, 헤드셋·데스크톱 미리보기 모두 같은 방식으로 동작.
    /// OVRScreenFade는 검정 전용이라 흰빛 전환용으로 따로 둠.
    /// </summary>
    public class EndingVeil : MonoBehaviour
    {
        MeshRenderer view;
        Material mat;
        Color color = Color.white;
        float alpha;
        Coroutine routine;

        public float Alpha => alpha;

        public static EndingVeil Create(Transform head)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Ending veil (screen fade)";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(head, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * 0.5f; // 근평면(0.1m 안팎)보다 바깥
            var v = go.AddComponent<EndingVeil>();
            v.view = go.GetComponent<MeshRenderer>();
            v.view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            v.view.receiveShadows = false;
            v.mat = OverlayMaterial(4000);
            v.view.sharedMaterial = v.mat;
            v.Apply();
            return v;
        }

        void OnDestroy() { if (mat) Destroy(mat); }

        /// <summary>깊이 무시 오버레이 재질 복사본. 셰이더가 빌드에서 빠지지 않도록 Resources의 재질을 원본으로 씀</summary>
        public static Material OverlayMaterial(int queue)
        {
            var src = Resources.Load<Material>("Ending/EndingOverlay");
            var m = src ? new Material(src) : new Material(Shader.Find("OrpheusVR/Ending Overlay"));
            m.renderQueue = queue;
            return m;
        }

        public void Set(Color c, float a)
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            color = c; alpha = a; Apply();
        }

        public Coroutine FadeTo(Color c, float a, float seconds)
        {
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(FadeRoutine(c, a, seconds));
            return routine;
        }

        IEnumerator FadeRoutine(Color c, float to, float seconds)
        {
            Color fromC = color; float fromA = alpha;
            // 거의 투명한 상태에서 색을 바꾸면 색이 섞여 보이지 않도록 바로 교체
            if (fromA < 0.02f) fromC = c;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / Mathf.Max(seconds, 0.01f));
                color = Color.Lerp(fromC, c, k);
                alpha = Mathf.Lerp(fromA, to, k);
                Apply();
                yield return null;
            }
            color = c; alpha = to; Apply();
            routine = null;
        }

        void Apply()
        {
            if (!mat) return;
            var c = color; c.a = alpha;
            mat.SetColor("_Color", c);
            view.enabled = alpha > 0.001f;
        }
    }
}
