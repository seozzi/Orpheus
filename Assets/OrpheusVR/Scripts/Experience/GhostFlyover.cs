using UnityEngine;
using UnityEngine.Video;

namespace OrpheusVR
{
    /// <summary>
    /// 유령 한 명이 앞에서 스윽 나타나 플레이어 머리 위로 슥 지나가는 연출 (그린 스크린 영상 1회).
    /// 영상 시점은 스크린이 '앞쪽 위 → 바로 머리 위 → 뒤쪽'으로 지나간다는 전제로 만들어짐 (팀 제작).
    /// 그래서 쿼드를 머리 중심의 세로 원호(앞-위-뒤) 위로 영상 길이에 맞춰 옮기고, 늘 머리를 향하게(머리 위에선 내려다보게) 함.
    /// VideoPlayer → 원본 RT → 크로마키 Blit(새 프레임일 때만) → 알파 RT → Character Grounded 셰이더 쿼드.
    /// 지나가는 동안만 디코딩. Update에서 Find/GetComponent 없음 (참조는 SpiritChorus·Setup이 연결).
    /// </summary>
    public class GhostFlyover : MonoBehaviour
    {
        public VideoClip clip;
        [Tooltip("Hidden/OrpheusVR/Hologram Chroma Key 머티리얼 (인스턴스로 복제해 이 영상의 초록색을 씀)")]
        public Material keyMaterial;
        [Tooltip("영상 배경 초록 (감마 값)")]
        public Color keyColor = new Color(0.13f, 0.96f, 0.09f);
        [Tooltip("영상을 씌울 쿼드 (Character Grounded 머티리얼)")]
        public MeshRenderer image;

        [Header("지나가는 길 (머리 중심 세로 원호: 앞 위 → 머리 위 → 뒤)")]
        [Tooltip("쿼드 높이 (m). 영상 프레임 전체 높이")] public float quadHeight = 2.4f;
        [Tooltip("시작 각도 (앞쪽 수평에서 위로, 도)")] public float startAngle = 25f;
        [Tooltip("끝 각도 (180 = 뒤쪽 수평)")] public float endAngle = 155f;
        [Tooltip("머리 위(90°)를 지나는 시점 (영상 길이 비율). 영상에서 머리 위로 넘어가며 천이 말리는 순간")]
        [Range(0.3f, 0.95f)] public float overheadAt = 0.8f;
        [Tooltip("머리에서의 거리: 앞·뒤 끝 / 머리 위")] public float farRadius = 2.6f, overheadRadius = 1.8f;
        [Tooltip("좌우로 살짝 비껴 지나감 (m, 부호 = 방향)")] public float side = 0.25f;
        [Range(0, 1)] public float opacity = 0.9f;
        public float fadeIn = 0.4f, fadeOut = 0.45f;

        public bool Playing { get; private set; }

        static readonly int OpacityId = Shader.PropertyToID("_Opacity"), DissolveId = Shader.PropertyToID("_Dissolve"),
            MainTexId = Shader.PropertyToID("_MainTex"), KeyColorId = Shader.PropertyToID("_KeyColor"), LinearId = Shader.PropertyToID("_LinearIO");

        VideoPlayer vp;
        RenderTexture raw, output;
        Material key;
        MaterialPropertyBlock block;
        Transform head;
        Vector3 fwd, right, origin;
        float t0, length;
        long lastFrame = -1;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            if (image) image.enabled = false;
            if (!clip) return;
            int w = (int)clip.width, h = (int)clip.height;
            raw = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = clip.name + " raw" };
            raw.Create();
            output = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Clamp, name = clip.name + " keyed" };
            output.Create();
            if (keyMaterial)
            {
                key = new Material(keyMaterial);
                key.SetColor(KeyColorId, keyColor.linear); // 머티리얼 색은 Linear로 넘어가고 셰이더가 감마로 되돌림
                key.SetFloat(LinearId, output.sRGB ? 1f : 0f);
            }
            vp = gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.source = VideoSource.VideoClip;
            vp.clip = clip;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = raw;
            vp.audioOutputMode = VideoAudioOutputMode.None;
            vp.isLooping = false;
            vp.skipOnDrop = true;
            vp.waitForFirstFrame = true;
            vp.Prepare();
            length = (float)clip.length;
            if (image)
            {
                image.transform.localScale = new Vector3(quadHeight * w / h, quadHeight, 1f);
                image.GetPropertyBlock(block);
                block.SetTexture(MainTexId, output);
                block.SetFloat(DissolveId, 0f);
                block.SetFloat(OpacityId, 0f);
                image.SetPropertyBlock(block);
            }
        }

        void OnDestroy()
        {
            if (raw) { raw.Release(); Destroy(raw); }
            if (output) { output.Release(); Destroy(output); }
            if (key) Destroy(key);
        }

        /// <summary>플레이어 시선 앞에서 출발해 머리 위로 지나감. 지나가는 시간(초) 반환</summary>
        public float Play(Transform viewerHead, Vector3 forwardFlat)
        {
            if (!vp || !image || !viewerHead) return 0f;
            head = viewerHead;
            fwd = forwardFlat.sqrMagnitude > 1e-4f ? forwardFlat.normalized : Vector3.forward;
            right = Vector3.Cross(Vector3.up, fwd);
            origin = head.position;
            vp.frame = 0;
            vp.Play();
            lastFrame = -1;
            t0 = Time.time;
            Playing = true;
            Place(0f);
            return length;
        }

        public void Stop()
        {
            if (!Playing) return;
            Playing = false;
            if (vp) vp.Pause();
            if (image) image.enabled = false;
        }

        void Place(float u)
        {
            // 원점은 시작 때 머리 위치, 플레이어가 걸어가면 따라옴 (늘 머리 위를 지나가도록)
            origin = Vector3.Lerp(origin, head.position, 1f - Mathf.Exp(-3f * Time.deltaTime));
            // 각도: overheadAt에서 정확히 90°가 되도록 u^k
            float k = Mathf.Log((90f - startAngle) / Mathf.Max(endAngle - startAngle, 1f)) / Mathf.Log(overheadAt);
            float th = (startAngle + (endAngle - startAngle) * Mathf.Pow(u, k)) * Mathf.Deg2Rad;
            float r = Mathf.Lerp(farRadius, overheadRadius, Mathf.Sin(th)); // 머리 위일수록 가까이
            Vector3 dir = fwd * Mathf.Cos(th) + Vector3.up * Mathf.Sin(th);
            Vector3 p = origin + dir * r + right * (side * Mathf.Sin(u * Mathf.PI));
            image.transform.position = p;
            // 화면 위쪽 = 원호 진행 방향 (앞에선 하늘, 머리 위에선 뒤쪽): 앞에서 위로 넘어가며 자연스럽게 내려다보는 각도
            Vector3 tangentUp = -fwd * Mathf.Sin(th) + Vector3.up * Mathf.Cos(th);
            Vector3 away = p - head.position;
            if (away.sqrMagnitude > 1e-4f) image.transform.rotation = Quaternion.LookRotation(away, tangentUp); // forward = 보는 사람 반대쪽
        }

        void LateUpdate()
        {
            if (!Playing) return;
            float el = Time.time - t0;
            if (el >= length + 0.05f) { Stop(); return; }
            float u = Mathf.Clamp01(el / Mathf.Max(length, 0.01f));
            Place(u);

            if (vp.frame >= 0 && vp.frame != lastFrame && key)
            {
                lastFrame = vp.frame;
                Graphics.Blit(raw, output, key);
                if (!image.enabled) image.enabled = true; // 첫 프레임이 키잉된 뒤에 보이기 (초록 번쩍임 방지)
            }
            float a = Mathf.Clamp01(el / Mathf.Max(fadeIn, 0.01f)) * Mathf.Clamp01((length - el) / Mathf.Max(fadeOut, 0.01f));
            image.GetPropertyBlock(block);
            block.SetFloat(OpacityId, opacity * a);
            image.SetPropertyBlock(block);
        }
    }
}
