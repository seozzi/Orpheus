using System.Collections;
using UnityEngine;
using UnityEngine.Video;

namespace OrpheusVR
{
    /// <summary>
    /// 새 성공 엔딩 (2026-12-09): 침실에서 눈을 뜨면 창밖을 보고 있고(새소리), 뒤에 에우리디케가 서 있음.
    /// ① 뒤에서 "오르페우스, 뒤를 돌아봐!" → ② 플레이어가 돌아보면(또는 시간이 지나면) 팔을 벌리며 "나 돌아왔어!"
    /// 영상(그린 스크린이면 크로마키)은 쿼드에 씌우고, 목소리는 그녀 자리에서 나는 3D 소리.
    /// OrpheusEnding이 실행 중에 만들어 씀 (엔딩 씬 수정 없음).
    /// 에셋: Resources/Ending/eurydice_return (VideoClip), Resources/Audio/VO/Eurydice/VO_28·VO_29 (AudioClip)
    /// </summary>
    public class EndingEurydiceReturn : MonoBehaviour
    {
        public const string VideoPath = "Ending/eurydice_return";
        public const string TurnClipPath = "Audio/VO/Eurydice/VO_28_Eury_TurnAround";
        public const string BackClipPath = "Audio/VO/Eurydice/VO_29_Eury_ImBack";
        public const string TurnLine = "오르페우스, 뒤를 돌아봐!";
        public const string BackLine = "나 돌아왔어!";

        [Tooltip("그녀 키 (m). 영상 프레임 높이 = 키 / characterFill")]
        public float height = 1.62f;
        [Tooltip("영상 프레임 높이 중 사람이 차지하는 비율")]
        public float characterFill = 0.92f;
        [Tooltip("프레임 아래 여백이 전체 여백에서 차지하는 비율 (발 위치 맞춤)")]
        public float bottomMarginShare = 0.2f;
        [Tooltip("영상이 그린 스크린이면 크로마키")]
        public bool chromaKey = true;
        // eurydice_wait_then_wave (16s): 0~9s 손 모으고 서 있음 → 9.3s 손을 내림 → 10s 손을 들어 흔듦
        [Tooltip("'나 돌아왔어!' 전까지 멈춰 둘 프레임 (서 있는 모습, 초)")]
        public float holdAtSeconds = 1f;
        [Tooltip("돌아보면 영상을 이 시각부터 재생 (손을 들기 조금 전)")]
        public float welcomeStartSeconds = 8.6f;
        [Tooltip("'나 돌아왔어!' 음성이 시작되는 영상 시각 (손을 들기 시작하는 순간)")]
        public float backLineAtVideoSeconds = 9.6f;

        VideoPlayer vp;
        RenderTexture raw, keyed;
        Material keyMat, showMat;
        Renderer quad;
        AudioSource voice;
        AudioClip turnClip, backClip;
        long lastFrame = -1;
        float appear;

        public bool HasVideo => vp;
        public float VideoLength => vp && vp.clip ? (float)vp.clip.length : 0f;

        /// <summary>그녀를 position에 세우고 facePoint(플레이어 자리)를 보게 함. sourceMaterial은 잠든 그녀 재질(셰이더·투명도 그대로 복사)</summary>
        public static EndingEurydiceReturn Create(Transform parent, Vector3 position, Vector3 facePoint, Material sourceMaterial)
        {
            var go = new GameObject("Eurydice - returned (runtime)");
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            Vector3 to = facePoint - position; to.y = 0f;
            if (to.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
            var e = go.AddComponent<EndingEurydiceReturn>();
            e.Build(sourceMaterial);
            return e;
        }

        void Build(Material source)
        {
            turnClip = Resources.Load<AudioClip>(TurnClipPath);
            backClip = Resources.Load<AudioClip>(BackClipPath);
            var clip = Resources.Load<VideoClip>(VideoPath);

            var v = new GameObject("Voice");
            v.transform.SetParent(transform, false);
            v.transform.localPosition = Vector3.up * (height - 0.12f);
            voice = v.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.dopplerLevel = 0f;
            OrpheusSpatialAudio.Setup(voice, 1.5f, 20f);

            if (!clip) { Debug.LogWarning("[OrpheusEnding] 에우리디케 귀환 영상(Resources/" + VideoPath + ")이 없습니다. 목소리만 재생합니다."); return; }

            int w = (int)clip.width, h = (int)clip.height;
            raw = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "Eurydice return raw" };
            raw.Create();
            var keyShader = Shader.Find("Hidden/OrpheusVR/Hologram Chroma Key");
            if (chromaKey && keyShader)
            {
                keyMat = new Material(keyShader);
                keyed = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "Eurydice return keyed", useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Clamp };
                keyed.Create();
                keyMat.SetFloat("_LinearIO", keyed.sRGB ? 1f : 0f);
            }

            vp = gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.source = VideoSource.VideoClip;
            vp.clip = clip;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = raw;
            vp.audioOutputMode = VideoAudioOutputMode.None;
            vp.isLooping = false;
            vp.waitForFirstFrame = true;
            vp.skipOnDrop = true;
            vp.Prepare();

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Image";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            float frameH = height / Mathf.Max(0.3f, characterFill);
            q.transform.localScale = new Vector3(frameH * w / h, frameH, 1f);
            q.transform.localPosition = Vector3.up * (frameH * 0.5f - (frameH - height) * bottomMarginShare); // 발이 바닥에 닿도록 (아래 여백이 위보다 적음)
            q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // 쿼드 앞면(-z)이 플레이어 쪽(+z)으로
            quad = q.GetComponent<MeshRenderer>();
            quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quad.receiveShadows = false;
            showMat = source ? new Material(source) : new Material(Shader.Find("OrpheusVR/Eurydice Unlit Dissolve"));
            showMat.SetTexture("_MainTex", keyed ? (Texture)keyed : raw);
            if (showMat.HasProperty("_Dissolve")) showMat.SetFloat("_Dissolve", 1f);
            quad.sharedMaterial = showMat;
            quad.enabled = false;
        }

        void OnDestroy()
        {
            if (raw) { raw.Release(); Destroy(raw); }
            if (keyed) { keyed.Release(); Destroy(keyed); }
            if (keyMat) Destroy(keyMat);
            if (showMat) Destroy(showMat);
        }

        void LateUpdate()
        {
            if (!vp || !keyMat || !keyed) return;
            long f = vp.frame;
            if (f == lastFrame || f < 0) return;
            lastFrame = f;
            Graphics.Blit(raw, keyed, keyMat);
        }

        /// <summary>서 있는 모습으로 조용히 나타남 (첫 프레임에 멈춤)</summary>
        public IEnumerator Appear(float seconds)
        {
            if (!vp) yield break;
            float t0 = Time.time;
            while (!vp.isPrepared && Time.time - t0 < 5f) yield return null;
            vp.time = Mathf.Max(0f, holdAtSeconds);
            vp.Play();
            // 첫 프레임이 실제로 그려질 때까지 재생한 뒤 멈춤 (바로 멈추면 프레임이 안 나와 안 보임)
            float waitFrame = Time.realtimeSinceStartup;
            while (vp.frame < 0 && Time.realtimeSinceStartup - waitFrame < 3f) yield return null;
            vp.Pause(); // 서 있는 프레임에서 대기
            lastFrame = -1;
            quad.enabled = true;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                appear = Mathf.SmoothStep(0f, 1f, t / seconds);
                if (showMat.HasProperty("_Dissolve")) showMat.SetFloat("_Dissolve", 1f - appear);
                yield return null;
            }
            if (showMat.HasProperty("_Dissolve")) showMat.SetFloat("_Dissolve", 0f);
        }

        /// <summary>① 뒤에서 부름. 소리 길이만큼 기다림</summary>
        public IEnumerator CallFromBehind(OrpheusSubtitle subtitle)
        {
            yield return Speak(turnClip, TurnLine, subtitle);
        }

        /// <summary>② 팔을 벌리며 "나 돌아왔어!" — 영상 재생과 목소리를 맞춤</summary>
        public IEnumerator Welcome(OrpheusSubtitle subtitle)
        {
            float voiceAt = backLineAtVideoSeconds;
            if (vp)
            {
                vp.time = welcomeStartSeconds;
                vp.Play();
                if (voiceAt > 0f)
                {
                    float limit = Time.time + (voiceAt - welcomeStartSeconds) + 1.5f; // 탐색이 늦어도 목소리가 밀리지 않게
                    while (vp.time < voiceAt && Time.time < limit) yield return null;
                }
            }
            var speak = StartCoroutine(Speak(backClip, BackLine, subtitle));
            yield return speak;
            // 영상이 끝날 때까지 (마지막 프레임에 멈춰 팔 벌린 채로 남음)
            float guard = Time.time + VideoLength + 1f;
            while (vp && vp.isPlaying && Time.time < guard) yield return null;
        }

        IEnumerator Speak(AudioClip clip, string line, OrpheusSubtitle subtitle)
        {
            if (clip)
            {
                voice.Stop();
                voice.clip = clip;
                voice.volume = 1f;
                voice.Play();
                OrpheusSpatialAudio.Apply(voice, 9f);
                yield return new WaitForSeconds(clip.length + 0.15f);
            }
            else
            {
                // 녹음이 없으면 자막으로라도
                if (subtitle) subtitle.Say("에우리디케", line, 2.5f);
                yield return new WaitForSeconds(2.5f);
            }
        }
    }
}
