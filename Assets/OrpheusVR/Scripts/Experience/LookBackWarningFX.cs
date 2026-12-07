using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 뒤돌아봄 경고 연출. 문구 대신
    ///  ① 화면 가장자리가 붉게 물듦 (많이 돌수록 진하고 안쪽까지)
    ///  ② 삐삐삐 경고음이 반복되며 점점 빨라짐 (확정 카운트다운 중엔 더 빠르게)
    ///  ③ 비프마다 양손 컨트롤러가 짧게 진동 (소리와 같은 박자, 돌수록 세짐)
    /// 비네트는 카메라 앞 쿼드 + 가벼운 셰이더라 포스트 프로세싱 없이 Quest에서 동작.
    /// 경고음은 코드로 만든 짧은 사인파라 별도 오디오 에셋이 필요 없음.
    /// </summary>
    public class LookBackWarningFX : MonoBehaviour
    {
        public LookBackJudge judge;
        public OrpheusPlayer player;
        [Tooltip("Resources/WarningVignette 머티리얼 (비우면 자동 로드)")]
        public Material vignetteMaterial;

        [Header("비네트")]
        [Tooltip("카메라에서 쿼드까지 거리 (m). near clip보다 멀어야 함")]
        public float quadDistance = 0.3f;
        [Tooltip("눈 사이 간격·FOV 오차를 덮는 여유 배율")]
        public float quadMargin = 1.15f;
        public float fadeSpeed = 4f;

        [Header("경고음")]
        public float beepFrequency = 880f;
        [Tooltip("약 -20 LUFS (효과음 기준 -18~-23). 심장박동 루프와 함께 들림")]
        [Range(0f, 1f)] public float beepVolume = 0.22f;
        [Tooltip("경고 시작(약할 때) 간격 (초)")]
        public float slowInterval = 0.75f;
        [Tooltip("후방에 가까울 때 간격 (초)")]
        public float fastInterval = 0.22f;
        [Tooltip("확정 카운트다운(120° 이상) 막바지 간격 (초)")]
        public float holdInterval = 0.08f;
        [Tooltip("합성 비프 경고음 (녹음된 SFX-01 심장박동·드론 위에 함께 재생)")]
        public bool beepEnabled = true;

        [Header("진동 (비프와 같은 박자)")]
        public bool hapticEnabled = true;
        [Tooltip("경고 시작(약할 때) 진동 세기")]
        [Range(0f, 1f)] public float hapticMin = 0.3f;
        [Tooltip("후방·확정 카운트다운 막바지 진동 세기")]
        [Range(0f, 1f)] public float hapticMax = 0.9f;
        [Tooltip("한 번 진동 길이 (초). 비프 간격보다 짧게")]
        public float hapticPulse = 0.07f;

        static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        Camera cam;
        Transform quad;
        MeshRenderer quadRenderer;
        Material mat;
        AudioSource source;
        AudioClip beep;
        float shown, nextBeep;

        void Start()
        {
            if (!player) player = FindFirstObjectByType<OrpheusPlayer>();
            if (!judge) judge = FindFirstObjectByType<LookBackJudge>();
            cam = player && player.head ? player.head.GetComponent<Camera>() : null;
            if (!cam) cam = Camera.main;

            if (!vignetteMaterial) vignetteMaterial = Resources.Load<Material>("WarningVignette");
            if (cam && vignetteMaterial)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "LookBack warning vignette";
                Destroy(go.GetComponent<Collider>());
                quad = go.transform;
                quad.SetParent(cam.transform, false);
                quad.localPosition = new Vector3(0f, 0f, quadDistance);
                quad.localRotation = Quaternion.identity;
                quadRenderer = go.GetComponent<MeshRenderer>();
                quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                quadRenderer.receiveShadows = false;
                mat = new Material(vignetteMaterial);
                mat.SetFloat(IntensityId, 0f);
                quadRenderer.sharedMaterial = mat;
                quadRenderer.enabled = false;
            }
            else Debug.LogWarning("[LookBackWarningFX] 카메라 또는 WarningVignette 머티리얼이 없어 비네트를 끕니다.");

            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = beepVolume;
            beep = MakeBeep(beepFrequency, 0.09f);
        }

        void OnDestroy()
        {
            if (mat) Destroy(mat);
            if (beep) Destroy(beep);
        }

        void LateUpdate()
        {
            bool active = judge && judge.armed && judge.IsWarning;
            float w = active ? judge.Warning01 : 0f;
            float hold = active ? judge.Hold01 : 0f;

            // 비네트: 경고 강도 + 카운트다운 중엔 두근거리듯 맥동
            float target = active ? Mathf.Clamp01(0.25f + 0.75f * w) : 0f;
            if (hold > 0f) target = Mathf.Clamp01(target + hold * 0.25f * (0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(8f, 20f, hold))));
            shown = Mathf.MoveTowards(shown, target, Time.deltaTime * fadeSpeed);
            if (quadRenderer)
            {
                bool vis = shown > 0.001f;
                if (quadRenderer.enabled != vis) quadRenderer.enabled = vis;
                if (vis)
                {
                    FitQuad();
                    mat.SetFloat(IntensityId, shown);
                }
            }

            // 경고음 + 진동: 돌수록, 그리고 확정 카운트다운이 진행될수록 간격이 짧아짐
            if (!active || (!beepEnabled && !hapticEnabled)) { nextBeep = 0f; return; }
            if (Time.time >= nextBeep)
            {
                float k = Mathf.Max(w, hold);
                if (beepEnabled)
                {
                    source.pitch = Mathf.Lerp(1f, 1.35f, k);
                    source.PlayOneShot(beep, Mathf.Lerp(0.6f, 1f, w));
                }
                if (hapticEnabled && player) player.Haptic(Mathf.Lerp(hapticMin, hapticMax, k), hapticPulse);
                float interval = Mathf.Lerp(slowInterval, fastInterval, w);
                if (hold > 0f) interval = Mathf.Lerp(Mathf.Min(interval, fastInterval), holdInterval, hold);
                nextBeep = Time.time + interval;
            }
        }

        // 쿼드가 이 거리에서 화면(한쪽 눈 시야)을 꼭 맞게 덮도록 크기 조정 → 셰이더의 uv가 화면 좌표가 됨
        void FitQuad()
        {
            if (!cam) return;
            float d = Mathf.Max(quadDistance, cam.nearClipPlane + 0.02f);
            quad.localPosition = new Vector3(0f, 0f, d);
            float h = 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * quadMargin;
            quad.localScale = new Vector3(h * cam.aspect, h, 1f);
        }

        static AudioClip MakeBeep(float freq, float seconds)
        {
            const int rate = 44100;
            int n = Mathf.CeilToInt(rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, t / 0.005f) * Mathf.Clamp01((seconds - t) / 0.03f); // 클릭 없는 짧은 엔벌로프
                data[i] = env * (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.8f + Mathf.Sin(4f * Mathf.PI * freq * t) * 0.2f);
            }
            var clip = AudioClip.Create("LookBackBeep", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
