using System.Collections;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 하데스 방 돌아보기 연습에서 처음 70°를 넘었을 때 눈앞에 한 번만 띄우는 경고창.
    /// 실제 여정(연습 아님)에서는 쓰지 않음. 깊이 무시 오버레이라 벽·하데스에 가려지지 않음.
    /// </summary>
    public class LookBackPracticeNotice : MonoBehaviour
    {
        public OrpheusPlayer player;
        public string title = "이 정도 각도면 위험해요!";
        public string body = "여정 중에 이만큼 돌아보면 에우리디케를 잃어요";
        [Tooltip("눈앞 거리 (m)")] public float distance = 1.3f;
        [Tooltip("보이는 시간 (초)")] public float holdSeconds = 3f;
        public float fadeSeconds = 0.35f;
        [Tooltip("머리를 따라오는 속도")] public float followSpeed = 6f;

        public bool Shown { get; private set; }
        Transform root;
        Material panelMat, titleMat, bodyMat;

        /// <summary>한 번만 표시 (이미 띄웠으면 무시)</summary>
        public void ShowOnce()
        {
            if (Shown || !player) return;
            Shown = true;
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            Build();
            Place(1f);
            float a = 0f;
            for (float t = 0f; t < fadeSeconds; t += Time.deltaTime) { a = t / fadeSeconds; Apply(a); Place(Time.deltaTime * followSpeed); yield return null; }
            Apply(1f);
            for (float t = 0f; t < holdSeconds; t += Time.deltaTime) { Place(Time.deltaTime * followSpeed); yield return null; }
            for (float t = 0f; t < fadeSeconds; t += Time.deltaTime) { Apply(1f - t / fadeSeconds); Place(Time.deltaTime * followSpeed); yield return null; }
            Cleanup();
        }

        void Build()
        {
            root = new GameObject("LookBack practice notice").transform;
            // 어두운 판 (붉은 테두리 느낌은 판 두 장으로)
            var edge = MakeQuad("Edge", new Vector3(1.0f, 0.32f, 1f), new Color(0.75f, 0.12f, 0.08f, 0.9f), 4000, out var edgeMat);
            var panel = MakeQuad("Panel", new Vector3(0.98f, 0.30f, 1f), new Color(0.05f, 0.02f, 0.02f, 0.85f), 4001, out panelMat);
            edge.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            titleMat = edgeMat; // 판 테두리는 제목과 함께 페이드
            var titleTm = Text("Title", title, 0.013f, new Vector3(0f, 0.05f, -0.001f), new Color(1f, 0.55f, 0.42f, 1f), 4002, out var tMat);
            var bodyTm = Text("Body", body, 0.0085f, new Vector3(0f, -0.06f, -0.001f), new Color(0.95f, 0.92f, 0.88f, 1f), 4002, out bodyMat);
            extra = new[] { tMat };
        }

        Material[] extra;

        GameObject MakeQuad(string name, Vector3 scale, Color c, int queue, out Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            go.transform.localScale = scale;
            m = EndingVeil.OverlayMaterial(queue);
            m.SetFloat("_AlphaOnly", 0f);
            m.SetTexture("_MainTex", Texture2D.whiteTexture);
            m.SetColor("_Color", c);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        TextMesh Text(string name, string s, float size, Vector3 pos, Color c, int queue, out Material m)
        {
            var tm = OrpheusText.Create(root, name, size, TextAnchor.MiddleCenter);
            tm.transform.localPosition = pos;
            tm.text = s;
            m = EndingVeil.OverlayMaterial(queue);
            m.SetFloat("_AlphaOnly", 1f);
            if (tm.font && tm.font.material) m.SetTexture("_MainTex", tm.font.material.mainTexture);
            m.SetColor("_Color", c);
            tm.GetComponent<MeshRenderer>().sharedMaterial = m;
            return tm;
        }

        void Apply(float a)
        {
            foreach (var m in new[] { panelMat, titleMat, bodyMat })
                if (m) SetAlpha(m, a);
            if (extra != null) foreach (var m in extra) if (m) SetAlpha(m, a);
            // 동적 폰트 텍스처가 바뀔 수 있어 매번 맞춤
            if (root) foreach (var tm in root.GetComponentsInChildren<TextMesh>())
            {
                var mr = tm.GetComponent<MeshRenderer>();
                if (tm.font && tm.font.material && mr.sharedMaterial) mr.sharedMaterial.SetTexture("_MainTex", tm.font.material.mainTexture);
            }
        }

        readonly System.Collections.Generic.Dictionary<Material, float> baseAlpha = new System.Collections.Generic.Dictionary<Material, float>();
        void SetAlpha(Material m, float a)
        {
            Color c = m.GetColor("_Color");
            if (!baseAlpha.TryGetValue(m, out float b)) { b = c.a; baseAlpha[m] = b; }
            c.a = b * Mathf.Clamp01(a);
            m.SetColor("_Color", c);
        }

        void Place(float k)
        {
            if (!root || !player) return;
            Vector3 fwd = player.head ? player.head.forward : player.HeadForwardFlat;
            Vector3 flat = fwd; flat.y = 0f;
            if (flat.sqrMagnitude < 1e-4f) flat = player.HeadForwardFlat;
            flat.Normalize();
            Vector3 target = player.HeadPosition + flat * distance - Vector3.up * 0.08f;
            Quaternion rot = Quaternion.LookRotation(flat, Vector3.up);
            k = Mathf.Clamp01(k);
            root.position = Vector3.Lerp(root.position, target, k);
            root.rotation = Quaternion.Slerp(root.rotation, rot, k);
        }

        void Cleanup()
        {
            if (root) Destroy(root.gameObject);
            foreach (var m in baseAlpha.Keys) if (m) Destroy(m);
            baseAlpha.Clear();
        }

        void OnDestroy() { Cleanup(); }
    }
}
