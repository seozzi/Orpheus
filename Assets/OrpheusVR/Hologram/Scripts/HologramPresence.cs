using UnityEngine;

namespace OrpheusVR.Hologram
{
    /// <summary>
    /// 2D 홀로그램이 '돌아가는 입간판'처럼 보이지 않게 하는 공용 부품 (에우리디케·하데스·정령).
    /// - idle: 호흡(발 기준 세로 늘어남), 좌우 기울임, 떠 있는 캐릭터는 상하 부유
    /// - 시선 따라 돌 때 약간 늦게 돌아 무게감
    /// - 발밑 빛 웅덩이, 주변 빛 알갱이 파티클, 셰이더의 말하기(_Speak) 값
    /// - actor(EurydiceHologramActor)가 있으면 그 디졸브를 따르고, 없으면 FadeTo로 직접 디졸브
    /// Update에서 Find/GetComponent 없음. 참조는 빌더 메뉴(Tools > Orpheus VR > Characters)가 연결.
    /// </summary>
    [DefaultExecutionOrder(50)] // EurydiceHologramActor.LateUpdate(빌보드) 다음에 실행
    public class HologramPresence : MonoBehaviour
    {
        [Tooltip("캐릭터 PNG가 그려진 쿼드 (발 기준 피벗)")]
        public Renderer image;
        [Tooltip("있으면 이 액터의 디졸브·불투명도를 따름 (에우리디케)")]
        public EurydiceHologramActor actor;

        [Header("빌보드 (actor가 없을 때)")]
        public bool billboard = true;
        public Transform viewer;

        [Header("Idle 루프")]
        [Tooltip("호흡 세기 (세로 비율)")] public float breathe = 0.012f;
        [Tooltip("호흡 주기 (Hz). 사람 0.2~0.3")] public float breatheRate = 0.24f;
        [Tooltip("좌우 기울임 (도)")] public float swayDegrees = 1.1f;
        public float swayRate = 0.11f;
        [Tooltip("상하 부유 (m). 하데스·정령용")] public float bobHeight = 0f;
        public float bobRate = 0.18f;
        [Tooltip("시선 따라 돌 때 늦음 (클수록 빠름, 0이면 즉시)")] public float facingSharpness = 5f;

        [Header("주변 연출")]
        public Renderer groundGlow;
        public float groundIntensity = 1f;
        public ParticleSystem motes;
        public float motesRate = 9f;

        [Header("두께 (뒤로 겹치는 빛 껍질, VR에서 깊이감)")]
        [Tooltip("OrpheusVR/Hologram Shell 머티리얼. 비우면 껍질 없음")]
        public Material shellMaterial;
        [Range(0, 4)] public int shells = 3;
        [Tooltip("껍질 간격 (m, 캐릭터 뒤쪽으로)")] public float shellSpacing = 0.045f;
        public float shellStrength = 0.3f;

        [Header("말하기 (하데스 입 모양 프레임, 선택)")]
        public bool speaking;
        public Texture2D[] talkFrames;
        public float talkFps = 9f;
        [Tooltip("실제 음성 음량(0~1)으로 입을 움직임. 0 미만이면 음성 정보 없음 → 말하는 동안 무작위로 프레임 교체")]
        [System.NonSerialized] public float mouthLevel = -1f;
        [Tooltip("이 음량보다 작으면 입을 다문 프레임(0번)")]
        public float mouthOpenThreshold = 0.12f;
        [Tooltip("정령 등 변형 텍스처. 비우면 머티리얼 텍스처")]
        public Texture2D overrideTexture;

        [Header("디졸브 (actor 없을 때)")]
        [Range(0, 1)] public float opacity = 0.7f;
        public float fadeSeconds = 0.8f;

        public float Visibility { get; private set; }
        public bool Visible => Visibility > 0.01f;

        static readonly int SpeakId = Shader.PropertyToID("_Speak"), SeedId = Shader.PropertyToID("_Seed"),
            DissolveId = Shader.PropertyToID("_Dissolve"), StrengthId = Shader.PropertyToID("_Strength"), OpacityId = Shader.PropertyToID("_Opacity"),
            MainTexId = Shader.PropertyToID("_MainTex"), IntensityId = Shader.PropertyToID("_Intensity");

        MaterialPropertyBlock block, groundBlock, shellBlock;
        Renderer[] shellRenderers = new Renderer[0];
        Transform img;
        Vector3 baseScale, lastScale, basePos;
        Quaternion smoothRot;
        bool hasRot;
        float seed, speak, dissolve = 1f, dissolveTarget = 1f;
        int talkFrame = -1;
        float nextTalk;

        void Awake()
        {
            seed = Random.Range(0f, 100f);
            block = new MaterialPropertyBlock();
            groundBlock = new MaterialPropertyBlock();
            if (image)
            {
                img = image.transform;
                baseScale = lastScale = img.localScale;
                basePos = img.localPosition;
                BuildShells();
            }
            if (!viewer && Camera.main) viewer = Camera.main.transform;
        }

        /// <summary>이미지 쿼드 뒤에 같은 메시로 얇은 가산 껍질을 몇 장 만듦 (1회). 이미지의 자식이라 호흡·기울임·부유를 같이 따라감</summary>
        void BuildShells()
        {
            var mf = image.GetComponent<MeshFilter>();
            if (!shellMaterial || shells <= 0 || !mf) return;
            shellBlock = new MaterialPropertyBlock();
            shellRenderers = new Renderer[shells];
            for (int k = 0; k < shells; k++)
            {
                var go = new GameObject("Hologram shell " + (k + 1));
                go.transform.SetParent(img, false);
                float d = shellSpacing * (k + 1);
                go.transform.localPosition = new Vector3(0f, 0f, d); // 루트 forward = 보는 사람 반대쪽
                go.transform.localScale = new Vector3(1f + 0.012f * (k + 1), 1f + 0.008f * (k + 1), 1f);
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = shellMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                shellRenderers[k] = r;
            }
        }

        /// <summary>디졸브로 나타나기/사라지기 (actor가 없을 때)</summary>
        public void FadeTo(bool visible, float seconds = -1f)
        {
            dissolveTarget = visible ? 0f : 1f;
            if (seconds >= 0f) fadeSeconds = seconds;
            if (seconds == 0f) dissolve = dissolveTarget;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime, t = Time.time + seed;
            const float TAU = Mathf.PI * 2f;

            // 보이는 정도
            if (actor) Visibility = (1f - actor.Dissolve) * Mathf.Clamp01(actor.Opacity / 0.7f);
            else
            {
                dissolve = fadeSeconds <= 0f ? dissolveTarget : Mathf.MoveTowards(dissolve, dissolveTarget, dt / fadeSeconds);
                Visibility = (1f - dissolve) * Mathf.Clamp01(opacity / 0.7f);
            }

            // 빌보드 (actor는 자체 빌보드) + 늦게 돌기
            if (!actor && billboard)
            {
                if (!viewer && Camera.main) viewer = Camera.main.transform;
                if (viewer)
                {
                    Vector3 away = transform.position - viewer.position; away.y = 0f;
                    if (away.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(away);
                }
            }
            if (facingSharpness > 0f)
            {
                Quaternion target = transform.rotation;
                if (!hasRot || Visibility <= 0.01f) { smoothRot = target; hasRot = true; }
                smoothRot = Quaternion.Slerp(smoothRot, target, 1f - Mathf.Exp(-facingSharpness * dt));
                transform.rotation = smoothRot;
            }

            // idle: 이미지 쿼드만 움직임 (루트 위치·회전은 동행 로직 소유)
            if (img)
            {
                if (img.localScale != lastScale) baseScale = img.localScale; // SetPose가 바꿈
                bool fallen = actor && actor.CurrentPose == EurydiceHologramActor.Pose.Fallen;
                float br = Mathf.Sin(t * TAU * breatheRate * (fallen ? 1.6f : 1f));
                float b = breathe * (fallen ? 1.4f : 1f) * br;
                img.localScale = new Vector3(baseScale.x * (1f - b * 0.35f), baseScale.y * (1f + b), baseScale.z);
                lastScale = img.localScale;
                float sway = swayDegrees * (fallen ? 0.35f : 1f) *
                             (Mathf.Sin(t * TAU * swayRate) * 0.7f + Mathf.Sin(t * TAU * swayRate * 2.3f + 1.3f) * 0.3f);
                img.localRotation = Quaternion.Euler(0f, 0f, sway);
                float bob = bobHeight * (Mathf.Sin(t * TAU * bobRate) * 0.75f + Mathf.Sin(t * TAU * bobRate * 2.7f + 0.4f) * 0.25f);
                img.localPosition = basePos + Vector3.up * bob;

                speak = Mathf.MoveTowards(speak, speaking ? 1f : 0f, dt * 5f);
                image.GetPropertyBlock(block);
                block.SetFloat(SpeakId, speak);
                block.SetFloat(SeedId, seed);
                if (!actor) { block.SetFloat(DissolveId, dissolve); block.SetFloat(OpacityId, opacity); }
                Texture2D tex = overrideTexture;
                if (talkFrames != null && talkFrames.Length > 1 && speak > 0.5f && mouthLevel >= 0f)
                {
                    // 음성 싱크: 소리가 작으면(쉼·문장 사이) 입을 다물고, 소리가 나는 동안 열린 프레임을 talkFps로 번갈아
                    if (mouthLevel < mouthOpenThreshold) { talkFrame = 0; nextTalk = 0f; }
                    else if (talkFrame <= 0 || Time.time >= nextTalk)
                    {
                        int open = talkFrames.Length - 1; // 1..n-1 = 입 벌린 프레임
                        int pick = mouthLevel > 0.45f && open > 1 ? open : 1 + (talkFrame <= 0 ? 0 : talkFrame % open);
                        talkFrame = Mathf.Clamp(pick, 1, talkFrames.Length - 1);
                        nextTalk = Time.time + 1f / Mathf.Max(1f, talkFps);
                    }
                    tex = talkFrames[talkFrame];
                }
                else if (talkFrames != null && talkFrames.Length > 1 && speak > 0.5f)
                {
                    if (Time.time >= nextTalk)
                    {
                        int next = Random.Range(0, talkFrames.Length);
                        talkFrame = next == talkFrame ? (next + 1) % talkFrames.Length : next;
                        nextTalk = Time.time + 1f / Mathf.Max(1f, talkFps) * Random.Range(0.7f, 1.4f);
                    }
                    tex = talkFrames[talkFrame];
                }
                else if (talkFrames != null && talkFrames.Length > 0) tex = talkFrames[0];
                if (tex) block.SetTexture(MainTexId, tex);
                image.SetPropertyBlock(block);
                image.enabled = Visibility > 0.002f || (actor && actor.IsVisible);

                if (shellRenderers.Length > 0)
                {
                    Texture shown = block.GetTexture(MainTexId);
                    if (!shown) shown = image.sharedMaterial ? image.sharedMaterial.mainTexture : null;
                    float d = actor ? actor.Dissolve : dissolve;
                    for (int k = 0; k < shellRenderers.Length; k++)
                    {
                        var r = shellRenderers[k];
                        bool on = Visibility > 0.01f;
                        if (r.enabled != on) r.enabled = on;
                        if (!on) continue;
                        r.GetPropertyBlock(shellBlock);
                        if (shown) shellBlock.SetTexture(MainTexId, shown);
                        shellBlock.SetFloat(DissolveId, d);
                        // 뒤로 갈수록 흐리게, 천천히 숨쉬듯
                        float pulse = 0.8f + 0.2f * Mathf.Sin(t * 1.1f + k * 1.3f);
                        shellBlock.SetFloat(StrengthId, shellStrength * Visibility * pulse * (1f - 0.25f * k) * (1f + speak * 0.5f));
                        r.SetPropertyBlock(shellBlock);
                    }
                }
            }

            if (groundGlow)
            {
                bool on = Visibility > 0.01f;
                if (groundGlow.enabled != on) groundGlow.enabled = on;
                if (on)
                {
                    groundGlow.GetPropertyBlock(groundBlock);
                    groundBlock.SetFloat(IntensityId, Visibility * groundIntensity * (0.85f + 0.15f * Mathf.Sin(t * 1.7f)) * (1f + speak * 0.4f));
                    groundGlow.SetPropertyBlock(groundBlock);
                }
            }

            if (motes)
            {
                var em = motes.emission;
                em.rateOverTime = Visibility * motesRate * (1f + speak * 0.8f);
                if (Visibility > 0.01f && !motes.isPlaying) motes.Play();
            }
        }
    }
}
