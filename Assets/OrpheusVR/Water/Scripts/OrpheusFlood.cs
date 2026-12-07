using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OrpheusVR
{
    /// <summary>
    /// S2-3 침수 연출 (Quest3_물효과_구현가이드 기준).
    /// 벽 균열(굉음·진동·조명 깜빡임) → 물줄기 폭발 → 3초 안에 허벅지까지 급격히 차오름 → 가슴 높이까지 맥동하며 상승
    /// → 바위 공명(flow.drained) 시 소용돌이치며 빠짐.
    /// 수면: 격자 평면 1장 + OrpheusVR/Flood Water 셰이더 (노멀 스크롤 + 프레넬 + 큐브맵 반사, 굴절·Depth 없음).
    /// 폭포·물보라·안개·돌: 파티클. 물소리·균열음·첨벙: 실행 시 합성한 클립.
    /// OrpheusFlow와 씬 파일은 고치지 않음: 공개 상태(flooding, drained, water)를 보고 반응하며, 이 컴포넌트는 실행 시 자동으로 붙음.
    /// 수위는 flow.water 위치를 LateUpdate에서 덮어써서 제어 (상한: 가슴 높이, 눈높이 - headClearance).
    /// </summary>
    public class OrpheusFlood : MonoBehaviour
    {
        [System.Serializable]
        public struct Crack
        {
            [Tooltip("통로 z 위치")] public float z;
            [Tooltip("벽에서 터지는 높이 (월드 y)")] public float height;
            [Tooltip("+1 오른쪽 벽(x+), -1 왼쪽 벽, 0 천장")] public int side;
            [Tooltip("물줄기 세기 배율")] public float power;
            [Tooltip("균열 후 터지기까지 (초)")] public float delay;
        }

        [Header("연결 (비우면 자동)")]
        public OrpheusFlow flow;

        [Header("수위 (갑자기 차오르는 곡선)")]
        [Tooltip("균열음 → 물이 쏟아지기까지")] public float crackPause = 0.6f;
        [Tooltip("이 시간 안에 surgeDepth까지 (급격)")] public float surgeSeconds = 3f;
        [Tooltip("발 기준 급상승 깊이 (m)")] public float surgeDepth = 0.65f;
        [Tooltip("이후 가슴 높이까지")] public float fillSeconds = 10f;
        [Tooltip("발 기준 최종 깊이 (m). 가이드: 가슴 높이, 눈높이를 넘기지 않기")] public float chestDepth = 1.15f;
        [Tooltip("눈높이보다 최소 이만큼 아래")] public float headClearance = 0.45f;
        public float drainSeconds = 4.5f;

        [Header("수면 격자")]
        public Vector2 boundsMin = new Vector2(17f, 53f);
        public Vector2 boundsMax = new Vector2(39f, 85f);
        public float cellSize = 0.5f;

        [Header("물줄기")]
        public float corridorX = 29f;
        public Crack[] cracks =
        {
            new Crack { z = 61.5f, height = 7.0f, side = 1, power = 1.1f, delay = 0f },
            new Crack { z = 65.5f, height = 7.6f, side = -1, power = 1f, delay = 0.9f },
            new Crack { z = 70.5f, height = 6.6f, side = 1, power = 0.8f, delay = 2.2f },
            new Crack { z = 74f, height = 0f, side = 0, power = 0.9f, delay = 1.6f },
        };
        public float jetSpeed = 5.2f;
        [Tooltip("본체에서 떨어져 나오는 물방울 입자 수 (초당, power 1 기준)")]
        public int jetRate = 170;

        [Header("떨어지는 돌")]
        public int rocksAtCrack = 10;
        public float rocksPerSecond = 2.2f;

        [Header("소리")]
        [Range(0f, 1f)] public float rushVolume = 0.85f;
        [Range(0f, 1f)] public float jetVolume = 0.9f;
        [Range(0f, 1f)] public float crackVolume = 1f;
        [Range(0f, 1f)] public float splashVolume = 0.6f;

        [Header("안개")]
        public Color floodFogColor = new Color(0.015f, 0.085f, 0.095f);
        public Color underwaterFogColor = new Color(0.01f, 0.11f, 0.12f);
        public float underwaterFogDensity = 0.45f;

        [Header("상태 (읽기 전용)")]
        public float level;
        public string phaseName = "Idle";

        enum Phase { Idle, Rising, Draining, Done }
        Phase phase = Phase.Idle;

        const string WaterMatPath = "OrpheusFloodWater", SprayMatPath = "OrpheusFloodSpray";

        class Jet
        {
            public Crack c;
            public Vector3 origin, dir;
            public ParticleSystem stream, splash, mist, burst, ripples, boil;
            public AudioSource sound;
            public Vector3 impact;
            public float rate; // 0~1 현재 세기
            public bool started;
            // 물줄기 본체: 포물선을 따라가는 튜브 메시 (안쪽 물기둥 + 바깥 물보라 껍질)
            public Mesh mesh;
            public Renderer coreRenderer, sheathRenderer;
            public Material coreMat, sheathMat;
            public Vector3[] verts, normals;
            public Color[] colors;
            public Vector2[] uvs;
            public float startTime, lastLevel = -999f, lastScale = -1f;
        }

        readonly List<Jet> jets = new List<Jet>();
        readonly List<Light> lights = new List<Light>();
        readonly List<float> lightBase = new List<float>();
        Material waterMat, sprayMat, rockMat, ringMat, softMat, dropMat;
        Texture2D noiseTex;
        GameObject surface;
        Renderer originalRenderer;
        ParticleSystem rocks, rockSplash, feetSplash;
        AudioSource rushBed;
        AudioLowPassFilter rushFilter, listenerFilter;
        readonly List<AudioSource> oneShots = new List<AudioSource>();
        int oneShotIndex;
        AudioClip rushClip, spoutClip, crackClip, splashClip;

        float t0, startLevel, surgeLevel, maxLevel, drainFrom, drainStart, waterBase;
        float turbulence, foam, standEye = 1.6f, nextRumble, nextRock, nextStep, nextHand;
        Vector3 lastFeet;
        Color fogColorBase; bool fogSaved;
        bool underActive; float underSavedDensity, underWritten;
        readonly List<KeyValuePair<float, Vector3>> pendingSplashes = new List<KeyValuePair<float, Vector3>>();

        // ── 씬 파일 수정 없이 붙이기 (OrpheusSoundscape와 같은 방식) ───────
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttach();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryAttach();

        static void TryAttach()
        {
            if (FindFirstObjectByType<OrpheusFlood>()) return;
            var f = FindFirstObjectByType<OrpheusFlow>();
            if (!f || !f.water) return;
            var go = new GameObject("OrpheusFlood");
            go.AddComponent<OrpheusFlood>().flow = f;
        }

        // ── 조립 ─────────────────────────────────────────────
        void Start()
        {
            if (!flow) flow = FindFirstObjectByType<OrpheusFlow>();
            if (!flow || !flow.water) { enabled = false; return; }

            var wm = Resources.Load<Material>(WaterMatPath);
            var sm = Resources.Load<Material>(SprayMatPath);
            if (!wm || !sm) { Debug.LogWarning("[OrpheusFlood] Resources 머티리얼이 없어 물 효과를 끔"); enabled = false; return; }
            waterMat = new Material(wm);
            sprayMat = sm;
            noiseTex = MakeNoiseTexture(256);
            waterMat.SetTexture("_NoiseTex", noiseTex);
            ringMat = new Material(sprayMat) { name = "Flood ripple ring" }; ringMat.SetFloat("_Ring", 1f);
            softMat = new Material(sprayMat) { name = "Flood soft" }; softMat.SetFloat("_Soft", 1f);
            dropMat = new Material(sprayMat) { name = "Flood droplet" }; dropMat.SetFloat("_Drop", 1f); dropMat.SetFloat("_Boost", 1.15f);
            waterMat.SetVector("_Bounds", new Vector4(boundsMin.x, boundsMin.y, boundsMax.x, boundsMax.y));

            waterBase = flow.water.position.y;
            originalRenderer = flow.water.GetComponent<Renderer>();

            BuildSurface();
            BuildAudio();
            BuildRocks();
            feetSplash = MakeSplash(transform, "Feet splash", 0.6f, 40);
            CollectLights();
            // 물줄기(파티클 24개·메시·머티리얼)를 균열 순간이 아니라 시작할 때 미리 만들어 둠 (침수 시작 끊김 방지)
            BuildJets();
            surface.SetActive(false);
            StartCoroutine(WarmupShaders());
            Debug.Log("[OrpheusFlood] 준비: 물줄기 " + cracks.Length + "곳, 조명 " + lights.Count + "개");
        }

        void OnDestroy()
        {
            if (fogSaved) RenderSettings.fogColor = fogColorBase;
            if (underActive) RenderSettings.fogDensity = underSavedDensity;
            RestoreLights();
            if (originalRenderer) originalRenderer.enabled = true;
            if (listenerFilter) listenerFilter.enabled = false;
        }

        // ── 매 프레임 ─────────────────────────────────────────
        void LateUpdate()
        {
            if (!flow) return;
            float dt = Time.deltaTime;
            TrackStandingEye();

            switch (phase)
            {
                case Phase.Idle:
                    if (flow.flooding && !flow.drained) BeginFlood();
                    break;
                case Phase.Rising:
                    if (flow.drained) { BeginDrain(); break; }
                    UpdateRising(dt);
                    break;
                case Phase.Draining:
                    UpdateDraining(dt);
                    break;
            }
            phaseName = phase.ToString();
            if (phase == Phase.Idle || phase == Phase.Done) return;

            // 수위 적용: flow.water도 같이 (다른 스크립트가 읽어도 일관)
            Vector3 wp = flow.water.position; wp.y = level; flow.water.position = wp;
            surface.transform.position = new Vector3(0f, level, 0f);

            UpdateJets(dt);
            UpdatePendingSplashes();
            UpdatePlayerInWater();
            UpdateUnderwater();
            UpdateMaterial();
        }

        // ── 단계 ─────────────────────────────────────────────
        void BeginFlood()
        {
            phase = Phase.Rising;
            t0 = Time.time;
            float feet = FloorUnderPlayer();
            // 플레이어가 침수 구간 밖에 있으면(디버그 점프 등) 원래 수면 기준으로
            Vector3 fp = flow.player ? flow.player.FeetPosition : Vector3.zero;
            if (!flow.player || fp.x < boundsMin.x || fp.x > boundsMax.x || fp.z < boundsMin.y || fp.z > boundsMax.y || feet < waterBase - 1f)
                feet = waterBase + 0.55f;
            startLevel = Mathf.Max(waterBase, feet - 0.3f);
            surgeLevel = feet + surgeDepth;
            maxLevel = Mathf.Min(waterBase + flow.floodRise, feet + chestDepth);
            surgeLevel = Mathf.Max(surgeLevel, startLevel + 0.3f);
            maxLevel = Mathf.Max(maxLevel, surgeLevel);
            level = startLevel;

            if (originalRenderer) originalRenderer.enabled = false;
            surface.SetActive(true);
            if (!fogSaved) { fogColorBase = RenderSettings.fogColor; fogSaved = true; }

            // 균열: 굉음 + 강한 진동 + 조명 깜빡 + 돌·먼지
            if (jets.Count > 0) PlayAt(crackClip, jets[0].origin, crackVolume, 0.95f, 1f);
            PlayAt(crackClip, flow.player ? flow.player.HeadPosition : jets[0].origin, crackVolume * 0.45f, 0.8f, 0f);
            Haptic(0.95f, 0.6f);
            foreach (var j in jets) if (j.c.delay <= 0.01f) StartJet(j);
            for (int i = 0; i < rocksAtCrack; i++) EmitRock(true);
            nextRumble = Time.time + 0.6f;
            nextRock = Time.time + 0.5f;
            Debug.Log("[OrpheusFlood] 균열! 수위 " + startLevel.ToString("F2") + " → " + surgeLevel.ToString("F2") + " (3초) → " + maxLevel.ToString("F2"));
        }

        void UpdateRising(float dt)
        {
            float since = Time.time - t0;
            float e = since - crackPause;
            float target;
            if (e <= 0f) { target = startLevel; turbulence = 0.15f; foam = 0.2f; }
            else if (e < surgeSeconds)
            {
                float u = e / surgeSeconds;
                target = Mathf.Lerp(startLevel, surgeLevel, 1f - Mathf.Pow(1f - u, 2.6f));
                turbulence = 1f; foam = 0.95f;
            }
            else
            {
                float u = Mathf.Clamp01((e - surgeSeconds) / fillSeconds);
                // 물이 몰려올 때마다 단계적으로 밀려 오르는 느낌 (계단 + 작은 출렁임)
                float steps = u * 4f;
                float stepped = (Mathf.Floor(steps) + Mathf.SmoothStep(0f, 1f, Mathf.Repeat(steps, 1f))) / 4f;
                float s = Mathf.Lerp(Mathf.SmoothStep(0f, 1f, u), stepped, 0.6f);
                target = Mathf.Lerp(surgeLevel, maxLevel, s) + 0.03f * Mathf.Sin(since * 1.9f) * (1f - u * 0.6f);
                turbulence = Mathf.Lerp(0.85f, 0.45f, u);
                foam = Mathf.Lerp(0.7f, 0.35f, u);
            }
            // 눈높이 안전 상한 (서 있는 눈높이 기준, 쪼그려도 물이 내려가지 않게)
            Vector3 hp = flow.player ? flow.player.FeetPosition : Vector3.zero;
            bool inZone = flow.player && hp.x >= boundsMin.x && hp.x <= boundsMax.x && hp.z >= boundsMin.y && hp.z <= boundsMax.y;
            float cap = inZone ? FloorUnderPlayer() + standEye - headClearance : float.MaxValue;
            target = Mathf.Min(target, Mathf.Max(cap, surgeLevel - 0.2f));
            level = target < level ? Mathf.MoveTowards(level, target, 0.6f * dt) : target;

            foreach (var j in jets)
            {
                if (!j.started && since >= j.c.delay) StartJet(j);
                if (j.started) j.rate = Mathf.MoveTowards(j.rate, e < surgeSeconds ? 1f : 0.75f, dt * 2f);
            }

            // 진동: 급상승 동안 연속 우르릉, 이후 물이 밀려올 때마다 (경고 진동 중에는 양보)
            bool warning = flow.judge && flow.judge.armed && flow.judge.IsWarning;
            if (!warning && Time.time >= nextRumble)
            {
                if (e < surgeSeconds) { Haptic(0.35f + Random.value * 0.3f, 0.3f); nextRumble = Time.time + 0.32f; }
                else { Haptic(0.22f + Random.value * 0.15f, 0.25f); nextRumble = Time.time + Random.Range(1.2f, 2.2f); }
            }
            if (Time.time >= nextRock && since < crackPause + surgeSeconds + fillSeconds)
            {
                EmitRock(false);
                nextRock = Time.time + Random.Range(0.4f, 1.6f) / Mathf.Max(0.1f, rocksPerSecond * 0.5f);
            }

            FlickerLights(since);
            RenderSettings.fogColor = Color.Lerp(fogColorBase, floodFogColor, Mathf.Clamp01(since / 4f));

            if (rushBed)
            {
                float vol = e < 0f ? 0f : e < surgeSeconds ? rushVolume : Mathf.Lerp(rushVolume, rushVolume * 0.7f, (e - surgeSeconds) / fillSeconds);
                rushBed.volume = Mathf.MoveTowards(rushBed.volume, vol, dt * 1.5f);
                rushBed.pitch = Mathf.Lerp(rushBed.pitch, e < surgeSeconds ? 1.08f : 0.98f, dt);
                if (!rushBed.isPlaying && e >= -0.1f) rushBed.Play();
            }
        }

        void BeginDrain()
        {
            phase = Phase.Draining;
            drainFrom = level;
            drainStart = Time.time;
            foreach (var j in jets) if (j.burst) j.burst.Stop();
            RestoreLights();
            Haptic(0.45f, 0.8f);
        }

        void UpdateDraining(float dt)
        {
            float u = Mathf.Clamp01((Time.time - drainStart) / drainSeconds);
            level = Mathf.Lerp(drainFrom, startLevel - 0.25f, Mathf.SmoothStep(0f, 1f, u));
            turbulence = Mathf.Lerp(0.55f, 0f, u);
            foam = Mathf.Lerp(0.45f, 0f, u);
            foreach (var j in jets) j.rate = Mathf.MoveTowards(j.rate, 0f, dt / 1.6f);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, fogColorBase, dt * 1.5f);
            if (rushBed)
            {
                rushBed.volume = Mathf.Lerp(rushVolume * 0.7f, 0f, u);
                rushBed.pitch = Mathf.Lerp(1f, 0.75f, u);
                if (rushFilter) rushFilter.cutoffFrequency = Mathf.Lerp(6000f, 500f, u);
            }
            if (u >= 1f)
            {
                phase = Phase.Done;
                foreach (var j in jets)
                {
                    if (j.stream) j.stream.Stop(); if (j.splash) j.splash.Stop(); if (j.mist) j.mist.Stop();
                    if (j.ripples) j.ripples.Stop(); if (j.boil) j.boil.Stop();
                    if (j.coreRenderer) j.coreRenderer.enabled = j.sheathRenderer.enabled = false;
                    if (j.sound) j.sound.Stop();
                }
                if (rushBed) rushBed.Stop();
                RenderSettings.fogColor = fogColorBase;
                if (underActive) { RenderSettings.fogDensity = underSavedDensity; underActive = false; if (listenerFilter) listenerFilter.enabled = false; }
                surface.SetActive(false);
                Vector3 wp = flow.water.position; wp.y = waterBase; flow.water.position = wp;
            }
        }

        // ── 셰이더 미리 데우기 ────────────────────────────────
        // 퀘스트(Vulkan)는 어떤 셰이더·머티리얼 조합이 처음 화면에 그려질 때 파이프라인을 만드느라 프레임이 멈춤.
        // 시작 직후 눈앞에 0.1mm 크기로 한 번씩 그려서 미리 만들어 둠 (보이지 않음).
        System.Collections.IEnumerator WarmupShaders()
        {
            yield return null; yield return null;
            var cam = Camera.main;
            if (!cam) yield break;
            var holder = new GameObject("Flood shader warmup");
            holder.transform.SetParent(cam.transform, false);
            holder.transform.localPosition = new Vector3(0f, 0f, 1.5f);
            holder.transform.localScale = Vector3.one * 1e-4f;
            var sf = surface ? surface.GetComponent<MeshFilter>() : null;
            if (sf) AddWarm(holder.transform, sf.sharedMesh, waterMat);
            if (jets.Count > 0) AddWarm(holder.transform, jets[0].mesh, jets[0].coreMat);

            var systems = new List<ParticleSystem> { rocks, rockSplash, feetSplash };
            if (jets.Count > 0) { var j = jets[0]; systems.AddRange(new[] { j.stream, j.burst, j.splash, j.mist, j.ripples, j.boil }); }
            Vector3 p = cam.transform.position + cam.transform.forward * 1.5f;
            for (int f = 0; f < 3; f++)
            {
                foreach (var ps in systems)
                {
                    if (!ps) continue;
                    var ep = new ParticleSystem.EmitParams { position = p, velocity = Vector3.zero, startSize = 1e-4f, startLifetime = 0.15f, applyShapeToPosition = false };
                    if (ps.main.startSize3D) ep.startSize3D = Vector3.one * 1e-4f;
                    ps.Emit(ep, 1);
                }
                yield return null;
            }
            Destroy(holder);
            yield return new WaitForSeconds(0.2f);
            foreach (var ps in systems) if (ps && phase == Phase.Idle) ps.Clear();
        }

        static void AddWarm(Transform parent, Mesh mesh, Material mat)
        {
            if (!mesh || !mat) return;
            var go = new GameObject("warm " + mat.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbesAndSkybox;
        }

        // ── 물줄기 ───────────────────────────────────────────
        void BuildJets()
        {
            foreach (var c in cracks)
            {
                var j = new Jet { c = c };
                Vector3 probe = new Vector3(corridorX, c.side == 0 ? 6f : c.height, c.z);
                RaycastHit h;
                if (c.side == 0)
                {
                    if (!Physics.Raycast(probe, Vector3.up, out h, 15f)) continue;
                    j.origin = h.point - Vector3.up * 0.15f;
                    j.dir = Vector3.down;
                }
                else
                {
                    Vector3 side = c.side > 0 ? Vector3.right : Vector3.left;
                    if (!Physics.Raycast(probe, side, out h, 15f)) continue;
                    Vector3 n = h.normal; n.y = 0f;
                    if (n.sqrMagnitude < 0.01f) n = -side;
                    n.Normalize();
                    j.origin = h.point + n * 0.12f;
                    j.dir = (n + Vector3.up * 0.22f).normalized;
                }
                var root = new GameObject("Flood jet " + jets.Count).transform;
                root.SetParent(transform, false);
                root.position = j.origin;
                root.rotation = Quaternion.LookRotation(j.dir, Mathf.Abs(j.dir.y) > 0.9f ? Vector3.forward : Vector3.up);
                j.stream = MakeStream(root, c.side == 0, c.power);
                j.burst = MakeBurst(root);
                var sp = new GameObject("Impact").transform; sp.SetParent(transform, false);
                j.splash = MakeSplash(sp, "Splash", c.power, 130);
                j.mist = MakeMist(sp, c.power);
                j.ripples = MakeRipples(sp, c.power);
                j.boil = MakeFoamBoil(sp, c.power);
                BuildCore(j, jets.Count);
                j.sound = MakeSource(root.gameObject, spoutClip ? spoutClip : rushClip, true, 1f, 1.5f, 16f);
                j.sound.pitch = (spoutClip ? 1f : 1.15f) + jets.Count * 0.07f;
                jets.Add(j);
            }
        }

        void StartJet(Jet j)
        {
            j.started = true;
            j.rate = 0.3f;
            j.stream.Play(); j.splash.Play(); j.mist.Play(); j.ripples.Play(); j.boil.Play();
            j.startTime = Time.time;
            j.coreRenderer.enabled = j.sheathRenderer.enabled = true;
            j.burst.Emit(40);
            j.sound.volume = 0f; j.sound.Play();
            PlayAt(crackClip, j.origin, crackVolume * 0.5f, 1.15f, 1f);
            for (int i = 0; i < 3; i++) EmitRockAt(j.origin + Random.insideUnitSphere * 0.4f, j.dir * Random.Range(1.5f, 3f));
        }

        void UpdateJets(float dt)
        {
            float g = Physics.gravity.magnitude;
            for (int i = 0; i < jets.Count; i++)
            {
                var j = jets[i];
                // 낙하점: 포물선과 수면의 교점
                float speed = jetSpeed * j.c.power * (j.c.side == 0 ? 0.25f : 1f);
                Vector3 v = j.dir * speed;
                float dy = j.origin.y - level;
                float tHit = dy > 0f ? (v.y + Mathf.Sqrt(v.y * v.y + 2f * g * dy)) / g : 0f;
                j.impact = j.origin + new Vector3(v.x, 0f, v.z) * tHit; j.impact.y = level + 0.03f;
                j.splash.transform.position = j.impact;

                if (!j.started) { SetImpact(i, Vector4.zero); continue; }
                var em = j.stream.emission; em.rateOverTime = jetRate * j.c.power * j.rate;
                var se = j.splash.emission; se.rateOverTime = 110f * j.c.power * j.rate;
                var me = j.mist.emission; me.rateOverTime = 5f * j.c.power * j.rate;
                var re = j.ripples.emission; re.rateOverTime = 2.6f * j.c.power * j.rate;
                var be = j.boil.emission; be.rateOverTime = 7f * j.c.power * j.rate;
                // 본체: 세기에 따라 굵기·불투명도, 터질 때 균열에서 수면까지 뻗어 나감
                float scale = Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(j.rate));
                if (Mathf.Abs(level - j.lastLevel) > 0.01f || Mathf.Abs(scale - j.lastScale) > 0.03f) UpdateCoreMesh(j, v, tHit, g, scale);
                float reveal = Mathf.Clamp01((Time.time - j.startTime) / 0.45f) * 1.2f;
                j.coreMat.SetFloat("_Intensity", Mathf.Clamp01(j.rate * 1.15f));
                j.coreMat.SetFloat("_Reveal", reveal);
                j.sheathMat.SetFloat("_Intensity", Mathf.Clamp01(j.rate) * 0.5f);
                j.sheathMat.SetFloat("_Reveal", reveal);
                j.sound.volume = Mathf.MoveTowards(j.sound.volume, jetVolume * j.rate, dt * 2f);
                SetImpact(i, new Vector4(j.impact.x, j.impact.y, j.impact.z, (1.6f + 1.4f * j.c.power) * j.rate));
            }
        }

        void SetImpact(int i, Vector4 v) { if (i < 4) waterMat.SetVector("_Impact" + i, v); }

        // ── 떨어지는 돌 (천장 균열 파편) ──────────────────────
        void EmitRock(bool burst)
        {
            Vector3 head = flow.player ? flow.player.HeadPosition : new Vector3(corridorX, 5f, 62f);
            Vector3 fwd = flow.player ? flow.player.HeadForwardFlat : Vector3.forward;
            // 시야 안쪽 1.5~6m, 좌우로 흩어져서 (머리 위로는 떨어지지 않게)
            Vector3 p = head + fwd * Random.Range(1.8f, burst ? 5f : 7f) + Vector3.Cross(Vector3.up, fwd) * Random.Range(-3.5f, 3.5f);
            RaycastHit h;
            float top = Physics.Raycast(p + Vector3.up * 0.5f, Vector3.up, out h, 12f) ? h.point.y - 0.2f : p.y + 4f;
            p.y = top;
            EmitRockAt(p, new Vector3(Random.Range(-0.4f, 0.4f), -0.5f, Random.Range(-0.4f, 0.4f)));
        }

        void EmitRockAt(Vector3 p, Vector3 v)
        {
            if (!rocks) return;
            float g = Physics.gravity.magnitude;
            float dy = p.y - level;
            float t = dy > 0f ? (v.y + Mathf.Sqrt(v.y * v.y + 2f * g * dy)) / g : 0.1f;
            var ep = new ParticleSystem.EmitParams
            {
                position = p,
                velocity = v,
                startLifetime = t,
                startSize3D = new Vector3(Random.Range(0.08f, 0.26f), Random.Range(0.06f, 0.2f), Random.Range(0.08f, 0.24f)),
                rotation3D = Random.insideUnitSphere * 180f,
                angularVelocity3D = Random.insideUnitSphere * 360f,
                startColor = Color.white,
            };
            rocks.Emit(ep, 1);
            Vector3 hit = p + new Vector3(v.x, 0f, v.z) * t; hit.y = level + 0.02f;
            pendingSplashes.Add(new KeyValuePair<float, Vector3>(Time.time + t, hit));
        }

        void UpdatePendingSplashes()
        {
            for (int i = pendingSplashes.Count - 1; i >= 0; i--)
            {
                if (Time.time < pendingSplashes[i].Key) continue;
                Vector3 p = pendingSplashes[i].Value; p.y = level + 0.02f;
                var ep = new ParticleSystem.EmitParams { position = p, applyShapeToPosition = true };
                rockSplash.Emit(ep, 14);
                PlayAt(splashClip, p, splashVolume * 0.7f, Random.Range(0.9f, 1.3f), 1f);
                pendingSplashes.RemoveAt(i);
            }
        }

        // ── 플레이어: 첨벙·손 담그기 진동 ─────────────────────
        void UpdatePlayerInWater()
        {
            if (!flow.player) return;
            Vector3 feet = flow.player.FeetPosition;
            float depth = level - FloorUnderPlayer();
            float spd = dtSafe() > 0f ? Vector3.Distance(new Vector3(feet.x, 0f, feet.z), new Vector3(lastFeet.x, 0f, lastFeet.z)) / dtSafe() : 0f;
            lastFeet = feet;
            if (depth > 0.08f && spd > 0.35f && Time.time >= nextStep)
            {
                Vector3 p = new Vector3(feet.x, level + 0.02f, feet.z) + flow.player.HeadForwardFlat * 0.35f;
                var ep = new ParticleSystem.EmitParams { position = p, applyShapeToPosition = true };
                feetSplash.Emit(ep, 10);
                PlayAt(splashClip, p, splashVolume * 0.5f, Random.Range(1.1f, 1.4f), 0.6f);
                nextStep = Time.time + Mathf.Lerp(0.55f, 0.35f, Mathf.InverseLerp(0.35f, 2f, spd));
            }
            if (phase == Phase.Rising && Time.time >= nextHand)
            {
                bool l = flow.player.LeftHandPosition.y < level, r = flow.player.RightHandPosition.y < level;
                bool warning = flow.judge && flow.judge.armed && flow.judge.IsWarning;
                if ((l || r) && !warning) { flow.player.Haptic(0.18f, 0.12f, l && r || l); nextHand = Time.time + 0.5f; }
            }
        }

        float dtSafe() => Mathf.Max(Time.deltaTime, 1e-4f);

        void UpdateUnderwater()
        {
            bool under = flow.player && flow.player.HeadPosition.y < level - 0.02f;
            if (under)
            {
                if (!underActive) { underSavedDensity = RenderSettings.fogDensity; underActive = true; }
                else if (!Mathf.Approximately(RenderSettings.fogDensity, underWritten)) underSavedDensity = RenderSettings.fogDensity;
                RenderSettings.fogDensity = underWritten = underwaterFogDensity;
                RenderSettings.fogColor = underwaterFogColor;
                if (!listenerFilter) { var al = FindFirstObjectByType<AudioListener>(); if (al) { listenerFilter = al.gameObject.AddComponent<AudioLowPassFilter>(); listenerFilter.cutoffFrequency = 650f; } }
                if (listenerFilter) listenerFilter.enabled = true;
            }
            else if (underActive)
            {
                if (Mathf.Approximately(RenderSettings.fogDensity, underWritten)) RenderSettings.fogDensity = underSavedDensity;
                underActive = false;
                if (listenerFilter) listenerFilter.enabled = false;
            }
        }

        void UpdateMaterial()
        {
            waterMat.SetFloat("_Turbulence", turbulence);
            waterMat.SetFloat("_Foam", foam);
            // 물이 벽 균열 쪽에서 플레이어 뒤쪽(입구)으로 밀려 내려가는 방향
            waterMat.SetVector("_Flow", phase == Phase.Draining ? new Vector4(0.3f, 1f, 0.2f, 0f) : new Vector4(-0.25f, -1f, 0.14f, 0f));
            for (int i = 0; i < 4; i++)
            {
                if (i < lights.Count && lights[i] && lights[i].isActiveAndEnabled)
                {
                    var l = lights[i];
                    waterMat.SetVector("_LPos" + i, new Vector4(l.transform.position.x, l.transform.position.y, l.transform.position.z, 1f / Mathf.Max(0.5f, l.range)));
                    waterMat.SetColor("_LCol" + i, l.color.linear * l.intensity * 0.35f);
                }
                else waterMat.SetColor("_LCol" + i, Color.black);
            }
        }

        // ── 조명 깜빡임 ───────────────────────────────────────
        void CollectLights()
        {
            Vector3 c = new Vector3((boundsMin.x + boundsMax.x) * 0.5f, waterBase + 2f, (boundsMin.y + boundsMax.y) * 0.5f);
            var all = FindObjectsByType<Light>(FindObjectsSortMode.None);
            var picked = new List<Light>();
            foreach (var l in all)
            {
                if (l.type != LightType.Point && l.type != LightType.Spot) continue;
                Vector3 p = l.transform.position;
                if (p.x < boundsMin.x - 2f || p.x > boundsMax.x + 2f || p.z < boundsMin.y - 2f || p.z > boundsMax.y + 2f) continue;
                picked.Add(l);
            }
            picked.Sort((a, b) => Vector3.Distance(a.transform.position, c).CompareTo(Vector3.Distance(b.transform.position, c)));
            foreach (var l in picked) { lights.Add(l); lightBase.Add(l.intensity); }
        }

        void FlickerLights(float since)
        {
            for (int i = 0; i < lights.Count; i++)
            {
                if (!lights[i]) continue;
                float k;
                if (since < 1.3f)
                {
                    // 균열 직후: 꺼졌다 켜졌다 (멀미 없게 짧고 굵게)
                    float n = Mathf.PerlinNoise(i * 3.1f, since * 14f);
                    k = n > 0.55f ? 1.25f : n < 0.3f ? 0.08f : 0.6f;
                }
                else
                {
                    float n = Mathf.PerlinNoise(i * 3.1f, since * 2.2f);
                    k = n < 0.22f ? 0.35f : 1f; // 가끔 흔들림
                }
                lights[i].intensity = Mathf.Lerp(lights[i].intensity, lightBase[i] * k, 0.5f);
            }
        }

        void RestoreLights()
        {
            for (int i = 0; i < lights.Count; i++) if (lights[i]) lights[i].intensity = lightBase[i];
        }

        // ── 수면 격자 메시 ────────────────────────────────────
        void BuildSurface()
        {
            surface = new GameObject("Flood water surface");
            surface.transform.SetParent(transform, false);
            int nx = Mathf.Max(2, Mathf.CeilToInt((boundsMax.x - boundsMin.x) / cellSize) + 1);
            int nz = Mathf.Max(2, Mathf.CeilToInt((boundsMax.y - boundsMin.y) / cellSize) + 1);
            var verts = new Vector3[nx * nz];
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                    verts[z * nx + x] = new Vector3(Mathf.Lerp(boundsMin.x, boundsMax.x, x / (nx - 1f)), 0f, Mathf.Lerp(boundsMin.y, boundsMax.y, z / (nz - 1f)));
            var tris = new int[(nx - 1) * (nz - 1) * 6];
            int k = 0;
            for (int z = 0; z < nz - 1; z++)
                for (int x = 0; x < nx - 1; x++)
                {
                    int a = z * nx + x, b = a + 1, c = a + nx, d = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c; tris[k++] = d;
                }
            var mesh = new Mesh { name = "Flood grid" };
            if (verts.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts; mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(new Vector3((boundsMin.x + boundsMax.x) * 0.5f, 0f, (boundsMin.y + boundsMax.y) * 0.5f),
                                     new Vector3(boundsMax.x - boundsMin.x, 1f, boundsMax.y - boundsMin.y));
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = surface.AddComponent<MeshRenderer>();
            mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbesAndSkybox;
        }

        // ── 파티클 ───────────────────────────────────────────
        ParticleSystem NewSystem(Transform parent, string name, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sprayMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = -10f;
            var em = ps.emission; em.rateOverTime = 0f;
            return ps;
        }

        // 수면에 닿으면 사라짐 (평면 충돌, 가벼움)
        void DieOnWater(ParticleSystem ps)
        {
            var c = ps.collision;
            c.enabled = true;
            c.type = ParticleSystemCollisionType.Planes;
            c.AddPlane(surface.transform);
            c.lifetimeLoss = 1f;
            c.bounce = 0f;
            c.radiusScale = 0.3f;
        }

        static ParticleSystem.MinMaxGradient Grad(Color a, Color b) => new ParticleSystem.MinMaxGradient(a, b);

        static Gradient FadeGradient(float inT, float outT, float peak)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, inT), new GradientAlphaKey(peak, outT), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        ParticleSystem MakeStream(Transform root, bool ceiling, float power)
        {
            var ps = NewSystem(root, "Droplets", Mathf.RoundToInt(200 * power));
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.5f);
            float sp = jetSpeed * power * (ceiling ? 0.25f : 1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(sp * 0.75f, sp * 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.026f);
            main.gravityModifier = 1f;
            main.startColor = Grad(new Color(0.9f, 0.98f, 1f, 0.9f), new Color(0.55f, 0.88f, 0.95f, 0.65f));
            var sh = ps.shape; sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = ceiling ? 6f : 13f; sh.radius = ceiling ? 0.5f : 0.18f;
            DieOnWater(ps);
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.4f));
            var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeGradient(0.08f, 0.8f, 1f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.5f; noise.frequency = 1.2f; noise.quality = ParticleSystemNoiseQuality.Low;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f; r.lengthScale = 1.2f;
            r.maxParticleSize = 0.2f;
            r.sharedMaterial = dropMat;
            return ps;
        }

        ParticleSystem MakeBurst(Transform root)
        {
            var ps = NewSystem(root, "Crack burst", 80);
            var main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.2f);
            main.gravityModifier = 0.8f;
            main.startColor = Grad(new Color(0.85f, 0.97f, 1f, 0.6f), new Color(0.55f, 0.62f, 0.64f, 0.35f)); // 물보라 + 옅은 돌먼지
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 45f; sh.radius = 0.3f;
            var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeGradient(0.02f, 0.5f, 1f);
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1.3f;
            return ps;
        }

        ParticleSystem MakeSplash(Transform parent, string name, float power, int max)
        {
            var ps = NewSystem(parent, name, max);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 4f * Mathf.Max(0.6f, power));
            main.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.03f);
            main.gravityModifier = 1f;
            main.startColor = Grad(new Color(0.92f, 0.99f, 1f, 0.95f), new Color(0.6f, 0.9f, 0.96f, 0.7f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 28f; sh.radius = 0.35f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeGradient(0.02f, 0.6f, 1f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.04f; r.lengthScale = 1.1f;
            if (dropMat) r.sharedMaterial = dropMat;
            return ps;
        }

        ParticleSystem MakeMist(Transform parent, float power)
        {
            var ps = NewSystem(parent, "Mist", 16);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.4f * power);
            main.gravityModifier = -0.03f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Grad(new Color(0.6f, 0.85f, 0.9f, 0.13f), new Color(0.4f, 0.7f, 0.75f, 0.09f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.6f;
            var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeGradient(0.2f, 0.6f, 1f);
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.5f));
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = softMat;
            return ps;
        }

        // 낙하점에서 수면으로 퍼지는 물결 고리 (수평 빌보드)
        ParticleSystem MakeRipples(Transform parent, float power)
        {
            var ps = NewSystem(parent, "Ripples", 14);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.8f * power);
            main.startColor = Grad(new Color(0.8f, 0.96f, 1f, 0.5f), new Color(0.5f, 0.85f, 0.9f, 0.35f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.35f; sh.rotation = new Vector3(90f, 0f, 0f);
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f, 0f, 6f), new Keyframe(1f, 4.2f, 1.5f, 0f)));
            var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeGradient(0.06f, 0.35f, 1f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.sharedMaterial = ringMat;
            r.maxParticleSize = 5f;
            return ps;
        }

        // 낙하점의 하얗게 끓는 거품 (수평 빌보드)
        ParticleSystem MakeFoamBoil(Transform parent, float power)
        {
            var ps = NewSystem(parent, "Foam boil", 16);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.5f * power);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Grad(new Color(0.9f, 0.98f, 1f, 0.38f), new Color(0.65f, 0.9f, 0.95f, 0.25f));
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.4f; sh.rotation = new Vector3(90f, 0f, 0f);
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));
            var col = ps.colorOverLifetime; col.enabled = true; col.color = FadeGradient(0.1f, 0.5f, 1f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.sharedMaterial = softMat;
            r.maxParticleSize = 3f;
            return ps;
        }

        // ── 물줄기 본체 (튜브 메시) ───────────────────────────
        const int CoreSides = 10, CoreSegments = 22;

        void BuildCore(Jet j, int index)
        {
            int ring = CoreSides + 1, count = ring * (CoreSegments + 1);
            j.verts = new Vector3[count]; j.normals = new Vector3[count]; j.colors = new Color[count]; j.uvs = new Vector2[count];
            var tris = new int[CoreSides * CoreSegments * 6];
            int k = 0;
            for (int s = 0; s < CoreSegments; s++)
                for (int q = 0; q < CoreSides; q++)
                {
                    int a = s * ring + q, b = a + 1, c = a + ring, d = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c; tris[k++] = d;
                }
            j.mesh = new Mesh { name = "Flood jet core " + index };
            j.mesh.MarkDynamic();
            j.mesh.vertices = j.verts; j.mesh.normals = j.normals; j.mesh.colors = j.colors; j.mesh.uv = j.uvs;
            j.mesh.triangles = tris;

            float speed = jetSpeed * j.c.power * (j.c.side == 0 ? 0.25f : 1f);
            j.coreMat = new Material(sprayMat) { name = "Flood jet core" };
            j.coreMat.EnableKeyword("FLOOD_STREAM");
            j.coreMat.SetTexture("_NoiseTex", noiseTex);
            j.coreMat.SetFloat("_Seed", index * 0.37f);
            j.coreMat.SetFloat("_Speed", Mathf.Max(3f, speed * 0.9f));
            j.coreMat.SetFloat("_Expand", 0f);
            j.coreMat.SetFloat("_Boost", 0.9f);
            j.sheathMat = new Material(j.coreMat) { name = "Flood jet sheath" };
            j.sheathMat.SetFloat("_Expand", 0.1f * j.c.power);
            j.sheathMat.SetFloat("_Speed", Mathf.Max(3f, speed * 1.2f));
            j.sheathMat.SetFloat("_Boost", 0.65f);
            j.sheathMat.SetFloat("_Seed", index * 0.37f + 0.5f);

            j.coreRenderer = MakeCoreRenderer("Jet core " + index, j.mesh, j.coreMat);
            j.sheathRenderer = MakeCoreRenderer("Jet sheath " + index, j.mesh, j.sheathMat);
        }

        Renderer MakeCoreRenderer(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false); // 정점은 월드 좌표 (부모는 원점·단위 변환)
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            mr.enabled = false;
            return mr;
        }

        void UpdateCoreMesh(Jet j, Vector3 v, float tHit, float g, float scale)
        {
            j.lastLevel = level; j.lastScale = scale;
            bool ceiling = j.c.side == 0;
            float r0 = (ceiling ? 0.08f : 0.05f) * j.c.power, r1 = (ceiling ? 0.26f : 0.34f) * j.c.power;
            // 벽에서 나오는 물은 옆으로 넓은 물살(타원), 천장은 둥근 기둥
            float wide = ceiling ? 1f : 1.4f, flat = ceiling ? 1f : 0.7f;
            int ring = CoreSides + 1;
            Vector3 prev = j.origin;
            float len = 0f;
            for (int s = 0; s <= CoreSegments; s++)
            {
                float u = s / (float)CoreSegments, t = u * Mathf.Max(tHit, 0.05f);
                Vector3 p = j.origin + v * t + Vector3.down * (0.5f * g * t * t);
                Vector3 T = (v + Vector3.down * (g * t)).normalized;
                if (s > 0) len += Vector3.Distance(p, prev);
                prev = p;
                Vector3 side = Vector3.Cross(T, Vector3.up);
                if (side.sqrMagnitude < 1e-3f) side = Vector3.Cross(T, Vector3.forward);
                side.Normalize();
                Vector3 nrm = Vector3.Cross(side, T).normalized;
                float r = Mathf.Lerp(r0, r1, Mathf.Sqrt(u)) * scale;
                float alpha = Mathf.SmoothStep(0f, 1f, len / 0.9f) * Mathf.Lerp(1f, 0.7f, Mathf.SmoothStep(0.85f, 1f, u));
                for (int q = 0; q <= CoreSides; q++)
                {
                    float ang = q / (float)CoreSides * Mathf.PI * 2f;
                    float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    int i = s * ring + q;
                    j.verts[i] = p + (side * (cs * wide) + nrm * (sn * flat)) * r;
                    j.normals[i] = (side * (cs / wide) + nrm * (sn / flat)).normalized;
                    j.uvs[i] = new Vector2(q / (float)CoreSides, len);
                    j.colors[i] = new Color(1f, u, 1f, alpha);
                }
            }
            j.mesh.vertices = j.verts; j.mesh.normals = j.normals; j.mesh.uv = j.uvs; j.mesh.colors = j.colors;
            j.mesh.RecalculateBounds();
        }

        void BuildRocks()
        {
            var rr = flow.resonanceStone ? flow.resonanceStone.GetComponentInChildren<Renderer>() : null;
            if (!rr && flow.pathStones != null && flow.pathStones.Length > 0 && flow.pathStones[0]) rr = flow.pathStones[0].GetComponentInChildren<Renderer>();
            rockMat = rr ? rr.sharedMaterial : null;

            rocks = NewSystem(transform, "Falling rocks", 60);
            var main = rocks.main;
            main.gravityModifier = 1f;
            main.startSize3D = true;
            main.startRotation3D = true;
            var r = rocks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = MakeRockMesh();
            if (rockMat) r.sharedMaterial = rockMat;
            r.alignment = ParticleSystemRenderSpace.World;
            DieOnWater(rocks);
            rocks.Play();

            rockSplash = MakeSplash(transform, "Rock splash", 0.8f, 80);
            rockSplash.Play();
        }

        static Mesh MakeRockMesh()
        {
            // 찌그러진 정이십면체 (60 정점, 각진 면)
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            var rnd = new System.Random(7);
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized * (0.42f + (float)rnd.NextDouble() * 0.16f);
            int[] f = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                        3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            var verts = new Vector3[f.Length]; var tris = new int[f.Length];
            for (int i = 0; i < f.Length; i++) { verts[i] = v[f[i]]; tris[i] = i; }
            var m = new Mesh { name = "Rock chip", vertices = verts, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ── 소리 (녹음이 Resources/Audio에 있으면 그것을, 없으면 실행 시 합성) ──────────
        void BuildAudio()
        {
            rushClip = Resources.Load<AudioClip>("Audio/SFX/Water/SFX_16_WaterRush_Loop"); // SFX-16 물 콸콸 배경
            if (!rushClip) rushClip = SynthRush();
            spoutClip = Resources.Load<AudioClip>("Audio/SFX/Water/SFX_17_WaterSpout_Loop"); // SFX-17 물 유입 위치음
            crackClip = Resources.Load<AudioClip>("Audio/SFX/SFX_15_WallCrack"); // SFX-15 벽 균열
            if (!crackClip) crackClip = SynthCrack();
            splashClip = SynthSplash();
            rushBed = MakeSource(gameObject, rushClip, true, 0f, 1f, 20f);
            rushBed.spatialBlend = 0f;
            rushFilter = gameObject.AddComponent<AudioLowPassFilter>();
            rushFilter.cutoffFrequency = 6000f;
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("Flood one-shot " + i);
                go.transform.SetParent(transform, false);
                oneShots.Add(MakeSource(go, null, false, 1f, 1.2f, 18f));
            }
        }

        static AudioSource MakeSource(GameObject go, AudioClip clip, bool loop, float vol, float minD, float maxD)
        {
            var s = go.AddComponent<AudioSource>();
            s.clip = clip; s.loop = loop; s.volume = vol; s.playOnAwake = false;
            s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minD; s.maxDistance = maxD; s.dopplerLevel = 0f;
            return s;
        }

        void PlayAt(AudioClip clip, Vector3 pos, float vol, float pitch, float spatial)
        {
            if (!clip || oneShots.Count == 0) return;
            var s = oneShots[oneShotIndex]; oneShotIndex = (oneShotIndex + 1) % oneShots.Count;
            s.transform.position = pos; s.spatialBlend = spatial; s.pitch = pitch;
            s.PlayOneShot(clip, vol);
        }

        const int SR = 22050;

        static AudioClip SynthRush()
        {
            // 콸콸: 저역 우르릉 + 중역 쏴아, 4초 루프 (끝을 처음과 겹쳐 이음매 없음)
            int n = SR * 4, fade = SR / 2;
            var buf = new float[n + fade];
            var r = new System.Random(11);
            float lp1 = 0, lp2 = 0, lp3 = 0, mod = 0.5f, modT = 0.5f;
            for (int i = 0; i < buf.Length; i++)
            {
                float w = (float)(r.NextDouble() * 2 - 1);
                lp1 += (w - lp1) * 0.035f;   // ~120Hz
                lp2 += (w - lp2) * 0.25f;    // ~1.1kHz
                lp3 += (w - lp3) * 0.08f;    // ~300Hz
                if (i % 2205 == 0) modT = 0.35f + (float)r.NextDouble() * 0.65f;
                mod += (modT - mod) * 0.0006f;
                float mid = (lp2 - lp3) * (0.6f + 0.6f * mod);
                buf[i] = lp1 * 3.2f + mid * 1.4f + w * 0.05f;
            }
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = buf[i];
            for (int i = 0; i < fade; i++) { float a = i / (float)fade; data[i] = buf[i] * a + buf[n + i] * (1 - a); }
            Normalize(data, 0.8f);
            var c = AudioClip.Create("Flood rush", n, 1, SR, false); c.SetData(data, 0); return c;
        }

        static AudioClip SynthCrack()
        {
            // 균열: 짧은 딱딱 깨지는 소리들 + 낮은 굉음 꼬리
            int n = (int)(SR * 2.6f);
            var d = new float[n];
            var r = new System.Random(23);
            float lp = 0, lp2 = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float w = (float)(r.NextDouble() * 2 - 1);
                lp += (w - lp) * 0.02f; lp2 += (lp - lp2) * 0.05f;
                float boom = lp2 * 14f * Mathf.Exp(-t * 1.6f) * Mathf.Min(1f, t * 60f);
                d[i] = boom + Mathf.Sin(t * 2 * Mathf.PI * 38f) * 0.35f * Mathf.Exp(-t * 2.5f);
            }
            for (int k = 0; k < 16; k++)
            {
                int start = (int)(SR * (k < 4 ? k * 0.03f : 0.05f + r.NextDouble() * 0.7)); int len = (int)(SR * (0.01 + r.NextDouble() * 0.04));
                float amp = (float)(0.4 + r.NextDouble() * 0.6) * (k < 4 ? 1f : 0.5f);
                float hp = 0;
                for (int i = 0; i < len && start + i < n; i++)
                {
                    float w = (float)(r.NextDouble() * 2 - 1); float hi = w - hp; hp += (w - hp) * 0.3f;
                    d[start + i] += hi * amp * Mathf.Exp(-i / (len * 0.3f));
                }
            }
            Normalize(d, 0.95f);
            var c = AudioClip.Create("Flood crack", n, 1, SR, false); c.SetData(d, 0); return c;
        }

        static AudioClip SynthSplash()
        {
            int n = (int)(SR * 0.7f);
            var d = new float[n];
            var r = new System.Random(5);
            float lp = 0, lp2 = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float w = (float)(r.NextDouble() * 2 - 1);
                lp += (w - lp) * 0.45f; lp2 += (w - lp2) * 0.06f;
                float env = Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * 8f);
                float bubble = Mathf.Sin(2 * Mathf.PI * (380f + 900f * t) * t) * 0.25f * Mathf.Exp(-t * 14f);
                d[i] = ((lp - lp2) * 1.5f + lp2 * 0.6f) * env + bubble;
            }
            Normalize(d, 0.85f);
            var c = AudioClip.Create("Flood splash", n, 1, SR, false); c.SetData(d, 0); return c;
        }

        static void Normalize(float[] d, float peak)
        {
            float m = 1e-5f; foreach (var x in d) m = Mathf.Max(m, Mathf.Abs(x));
            float k = peak / m; for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        // ── 수면 텍스처 (실행 시 생성): rg=노멀, b=거품, a=물빛 ─────────
        static Texture2D MakeNoiseTexture(int size)
        {
            var h = new float[size * size];
            var foam = new float[size * size];
            var caus = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    h[y * size + x] = Fbm(u, v, 5, 4, 1);
                    float f1 = 1f - Mathf.Abs(Value(u, v, 9, 7) * 2f - 1f);
                    float f2 = 1f - Mathf.Abs(Value(u, v, 19, 8) * 2f - 1f);
                    foam[y * size + x] = Mathf.Pow(f1, 3f) * 0.7f + Mathf.Pow(f2, 4f) * 0.5f;
                    float c1 = 1f - Mathf.Abs(Fbm(u, v, 6, 2, 13) * 2f - 1f);
                    caus[y * size + x] = Mathf.Pow(c1, 5f);
                }
            var px = new Color32[size * size];
            const float strength = 6f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int xl = (x + size - 1) % size, xr = (x + 1) % size, yd = (y + size - 1) % size, yu = (y + 1) % size;
                    float dx = (h[y * size + xr] - h[y * size + xl]) * strength;
                    float dy = (h[yu * size + x] - h[yd * size + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    int i = y * size + x;
                    px[i] = new Color32((byte)(Mathf.Clamp01(n.x * 0.5f + 0.5f) * 255), (byte)(Mathf.Clamp01(n.y * 0.5f + 0.5f) * 255),
                                        (byte)(Mathf.Clamp01(foam[i]) * 255), (byte)(Mathf.Clamp01(caus[i]) * 255));
                }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Flood noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 2 };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        static float Fbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float s = 0, a = 0.5f, norm = 0; int p = basePeriod;
            for (int o = 0; o < octaves; o++) { s += Value(u, v, p, seed + o * 17) * a; norm += a; a *= 0.5f; p *= 2; }
            return s / norm;
        }

        // 주기 period로 이어지는 값 노이즈 (타일링)
        static float Value(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(x0, y0, period, seed), b = Hash(x0 + 1, y0, period, seed), c = Hash(x0, y0 + 1, period, seed), d = Hash(x0 + 1, y0 + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Hash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period; y = ((y % period) + period) % period;
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }

        // ── 보조 ─────────────────────────────────────────────
        float FloorUnderPlayer()
        {
            if (!flow.player) return waterBase;
            Vector3 head = flow.player.HeadPosition;
            RaycastHit h;
            float feet = flow.player.FeetPosition.y;
            if (Physics.Raycast(head, Vector3.down, out h, 4f, ~0, QueryTriggerInteraction.Ignore) && h.point.y > feet - 0.6f && h.point.y < head.y - 0.5f)
                return h.point.y;
            return feet;
        }

        void TrackStandingEye()
        {
            if (!flow.player) return;
            float eye = flow.player.HeadPosition.y - flow.player.FeetPosition.y;
            // 최근 가장 높았던 눈높이를 천천히 잊음 (쪼그려 앉아도 물이 따라 내려가지 않게)
            if (eye > 0.9f && eye < 2.2f) standEye = Mathf.Max(eye, standEye - Time.deltaTime * 0.02f);
            standEye = Mathf.Clamp(standEye, 1.3f, 1.9f);
        }

        void Haptic(float amp, float sec) { if (flow.player) flow.player.Haptic(amp, sec); }
    }
}
