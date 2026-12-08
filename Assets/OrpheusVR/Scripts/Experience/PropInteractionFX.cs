using System.Collections;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 리라·모래시계 상호작용 반응 (OrpheusFlow는 고치지 않고 공개 상태만 봄).
    /// - 리라: lyrePlayed 순간 줄 떨림(미세 진동) + 줄·보석 발광 펄스 + 금빛 반짝이.
    /// - 모래시계: 선택 전에는 흰 외곽선 맥동, 손대면(choseWait) 외곽선 끔 → 뒤집기 → 기다리는 동안 모래 흐름·은은한 빛·모래 소리.
    ///   '홀로 나감'을 고르면 외곽선만 끔.
    /// 씬의 모델은 정적 배칭되어 움직일 수 없으므로, 시작할 때 Resources/PropFX의 동적 복제본으로 바꿔 끼운다.
    /// 효과음은 사운드스케이프와 겹치지 않게 모래시계 복제본에 단 별도 AudioSource로 낸다(코드 합성 클립).
    /// </summary>
    public class PropInteractionFX : MonoBehaviour
    {
        public OrpheusFlow flow;
        public string lyreModelName = "Lyre model (PR-01)";
        public string hourglassModelName = "Hourglass model (PR-04)";

        [Header("리라")]
        public float lyreShakeSeconds = 2.6f;
        public float lyreShakeDegrees = 1.4f;
        public float lyreShakeHz = 14f;
        public Color lyreGlow = new Color(1f, 0.72f, 0.35f);
        public float lyreGlowBase = 1.6f, lyreGlowPeak = 7f;

        [Header("모래시계")]
        public float flipSeconds = 1.4f;
        public Color hourglassGlow = new Color(1f, 0.75f, 0.45f);
        public float hourglassGlowBase = 0.35f, hourglassGlowPeak = 1.4f;
        public float sandVolume = 0.35f, knockVolume = 0.6f;

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        Transform lyre, hourglass;
        Renderer[] lyreRenderers, hourRenderers;
        Material[][] hourOriginalMats;
        MaterialPropertyBlock mpb;
        ParticleSystem lyreSparks, sandStream;
        AudioSource hourAudio;
        AudioClip sandClip, knockClip;
        Material sparkMat;
        bool wasLyre, wasWait, outlineOn = true, sandOn;
        Vector3 hourCenterLocal;
        HourglassSand hourSand; // 뒤집은 뒤에도 모래가 아래로 가게 (모델에 붙은 모래 대신)

        // ── 자동 부착: 씬을 고치지 않고 OrpheusFlow 옆에 붙음 ──
        static bool booted;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!booted) { booted = true; UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => Attach(); }
            Attach();
        }

        static void Attach()
        {
            var f = FindFirstObjectByType<OrpheusFlow>();
            if (f && !f.GetComponent<PropInteractionFX>()) f.gameObject.AddComponent<PropInteractionFX>().flow = f;
        }

        void Start()
        {
            if (!flow) flow = GetComponent<OrpheusFlow>();
            mpb = new MaterialPropertyBlock();
            sparkMat = Resources.Load<Material>("PropFX/M_PropFX_Spark");
            lyre = SwapForDynamic(lyreModelName, "PropFX/LyreFX");
            hourglass = SwapForDynamic(hourglassModelName, "PropFX/HourglassFX");

            if (lyre)
            {
                lyreRenderers = lyre.GetComponentsInChildren<Renderer>();
                lyreSparks = MakeSparks(lyre, Bounds(lyreRenderers));
            }
            if (hourglass)
            {
                hourSand = HourglassSand.Attach(hourglass);
                hourRenderers = hourglass.GetComponentsInChildren<Renderer>();
                hourOriginalMats = new Material[hourRenderers.Length][];
                for (int i = 0; i < hourRenderers.Length; i++) hourOriginalMats[i] = hourRenderers[i].sharedMaterials;
                var b = Bounds(hourRenderers);
                hourCenterLocal = hourglass.InverseTransformPoint(b.center);
                sandStream = MakeSand(hourglass, b);
                hourAudio = hourglass.gameObject.AddComponent<AudioSource>();
                hourAudio.playOnAwake = false;
                hourAudio.spatialBlend = 1f;
                hourAudio.rolloffMode = AudioRolloffMode.Linear;
                hourAudio.minDistance = 0.5f; hourAudio.maxDistance = 8f;
                hourAudio.dopplerLevel = 0f;
                sandClip = Resources.Load<AudioClip>("Audio/SFX/SFX_27_Sand"); // 모래시계 녹음 (SFX-27)
                if (!sandClip) sandClip = MakeSandClip();
                knockClip = MakeKnockClip();
            }
        }

        void Update()
        {
            if (!flow) return;
            if (flow.lyrePlayed && !wasLyre && lyre) StartCoroutine(LyreReact());
            wasLyre = flow.lyrePlayed;

            if (flow.choseWait && !wasWait && hourglass) StartCoroutine(HourglassReact());
            wasWait = flow.choseWait;

            // 선택이 끝났거나(홀로 나감 포함) 그녀를 잃었으면 외곽선을 끈다
            if (outlineOn && (flow.choseWait || flow.lost || flow.stage >= OrpheusFlow.Stage.ExitWalk)) SetOutline(false);

            // 모래는 기다리는 동안만 흐름
            bool wantSand = flow.stage == OrpheusFlow.Stage.Waiting && !flipping;
            if (wantSand != sandOn) SetSand(wantSand);
        }

        // ── 리라 ──────────────────────────────────────────
        IEnumerator LyreReact()
        {
            if (lyreSparks) lyreSparks.Play();
            Quaternion baseRot = lyre.rotation; // 피벗이 바닥 중심이라 받침 위에서 흔들림
            float t = 0f;
            while (t < lyreShakeSeconds)
            {
                t += Time.deltaTime;
                float k = 1f - t / lyreShakeSeconds; // 점점 잦아듦
                float a = Mathf.Sin(t * lyreShakeHz * Mathf.PI * 2f) * lyreShakeDegrees * k * k;
                lyre.rotation = Quaternion.AngleAxis(a, Vector3.forward) * Quaternion.AngleAxis(a * 0.4f, Vector3.up) * baseRot;
                // 빛: 빠르게 올랐다가 현의 여운처럼 맥동하며 줄어듦
                float pulse = Mathf.Lerp(lyreGlowBase, lyreGlowPeak, k * (0.75f + 0.25f * Mathf.Sin(t * 9f)));
                SetEmission(lyreRenderers, lyreGlow * pulse);
                yield return null;
            }
            lyre.rotation = baseRot;
            ClearEmission(lyreRenderers);
        }

        // ── 모래시계 ─────────────────────────────────────
        bool flipping;

        IEnumerator HourglassReact()
        {
            SetOutline(false);
            flipping = true;
            if (knockClip) hourAudio.PlayOneShot(knockClip, knockVolume * 0.7f);
            // 몸체 중심을 축으로 180° 뒤집기 (앞뒤 축 기준, 천천히 들어 올렸다 내려놓는 느낌)
            Vector3 pivot = hourglass.TransformPoint(hourCenterLocal);
            Vector3 axis = Vector3.forward;
            if (flow && flow.player) { var f = hourglass.position - flow.player.HeadPosition; f.y = 0f; if (f.sqrMagnitude > 0.01f) axis = f.normalized; }
            float done = 0f;
            while (done < 180f)
            {
                float step = Mathf.Min(180f - done, 180f / flipSeconds * Time.deltaTime * Ease(done / 180f));
                hourglass.RotateAround(pivot, axis, step);
                done += step;
                yield return null;
            }
            if (hourSand) hourSand.Flipped();
            if (knockClip) hourAudio.PlayOneShot(knockClip, knockVolume);
            flipping = false;

            // 기다리는 동안 은은한 빛 맥동
            while (flow.stage == OrpheusFlow.Stage.Waiting)
            {
                float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.2f);
                SetEmission(hourRenderers, hourglassGlow * Mathf.Lerp(hourglassGlowBase, hourglassGlowPeak, p));
                yield return null;
            }
            // 회복: 빛이 서서히 원래대로
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                SetEmission(hourRenderers, hourglassGlow * Mathf.Lerp(hourglassGlowPeak, hourglassGlowBase, t / 1.2f));
                yield return null;
            }
            ClearEmission(hourRenderers);
        }

        static float Ease(float x) => Mathf.Lerp(0.35f, 1.6f, Mathf.Sin(Mathf.Clamp01(x) * Mathf.PI)); // 시작·끝은 느리게

        void SetOutline(bool on)
        {
            outlineOn = on;
            if (hourRenderers == null) return;
            for (int i = 0; i < hourRenderers.Length; i++)
            {
                var src = hourOriginalMats[i];
                if (on) { hourRenderers[i].sharedMaterials = src; continue; }
                int keep = 0;
                foreach (var m in src) if (m && !m.shader.name.Contains("Interact Outline")) keep++;
                var arr = new Material[keep]; int k = 0;
                foreach (var m in src) if (m && !m.shader.name.Contains("Interact Outline")) arr[k++] = m;
                hourRenderers[i].sharedMaterials = arr;
            }
        }

        void SetSand(bool on)
        {
            sandOn = on;
            if (hourSand) hourSand.draining = on;
            if (sandStream) { if (on) sandStream.Play(); else sandStream.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
            if (!hourAudio || !sandClip) return;
            if (on) { hourAudio.clip = sandClip; hourAudio.loop = true; hourAudio.volume = sandVolume; hourAudio.Play(); }
            else StartCoroutine(FadeOutAudio(hourAudio, 0.8f));
        }

        static IEnumerator FadeOutAudio(AudioSource a, float sec)
        {
            float v0 = a.volume;
            for (float t = 0; t < sec; t += Time.deltaTime) { a.volume = v0 * (1f - t / sec); yield return null; }
            a.Stop(); a.loop = false; a.volume = v0;
        }

        // ── 공통 ──────────────────────────────────────────
        void SetEmission(Renderer[] rs, Color c)
        {
            if (rs == null) return;
            foreach (var r in rs)
            {
                if (!r || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(EmissionId)) continue;
                r.GetPropertyBlock(mpb, 0);
                mpb.SetColor(EmissionId, c);
                r.SetPropertyBlock(mpb, 0); // 0번(본 재질)에만
            }
        }

        void ClearEmission(Renderer[] rs)
        {
            if (rs == null) return;
            foreach (var r in rs) if (r) r.SetPropertyBlock(null, 0);
        }

        /// <summary>씬의 정적 모델을 숨기고 같은 자리에 움직일 수 있는 복제본을 둔다.</summary>
        Transform SwapForDynamic(string sceneName, string resource)
        {
            var src = GameObject.Find(sceneName);
            if (!src) return null;
            var prefab = Resources.Load<GameObject>(resource);
            if (!prefab) return null;
            var go = Instantiate(prefab, src.transform.parent, false);
            go.name = sceneName + " (dynamic)";
            go.transform.localPosition = src.transform.localPosition;
            go.transform.localRotation = src.transform.localRotation;
            go.transform.localScale = src.transform.localScale;
            foreach (var r in src.GetComponentsInChildren<Renderer>()) r.enabled = false;
            return go.transform;
        }

        static Bounds Bounds(Renderer[] rs)
        {
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds();
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        ParticleSystem MakeSparks(Transform parent, Bounds b)
        {
            var go = new GameObject("Lyre sparks");
            go.transform.SetParent(transform, false);
            go.transform.position = b.center;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.duration = 1.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.035f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.95f, 0.8f));
            main.gravityModifier = -0.04f;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 18), new ParticleSystem.Burst(0.5f, 10), new ParticleSystem.Burst(1.0f, 6) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(b.size.x * 0.6f, b.size.y * 0.6f, 0.05f);
            Fade(ps);
            SetupRenderer(ps);
            return ps;
        }

        ParticleSystem MakeSand(Transform hour, Bounds b)
        {
            var go = new GameObject("Hourglass sand stream");
            go.transform.SetParent(transform, false);
            // 목(가운데 잘록한 곳)에서 아래로 떨어지는 가는 모래 줄기
            go.transform.position = b.center + Vector3.up * 0.01f;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = true;
            float fall = b.size.y * 0.36f;
            main.startSpeed = 0.35f;
            main.startLifetime = fall / 0.35f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.011f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.45f), new Color(1f, 0.93f, 0.7f));
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 60f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 1.5f; sh.radius = 0.004f;
            Fade(ps);
            SetupRenderer(ps);
            return ps;
        }

        static void Fade(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        void SetupRenderer(ParticleSystem ps)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = sparkMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ── 코드 합성 효과음 ─────────────────────────────
        static AudioClip MakeSandClip()
        {
            // 고르게 사락거리는 모래: 밝은 잡음 + 잔 알갱이 톡톡, 2초 반복(끝과 처음을 부드럽게 이음)
            const int rate = 22050; int n = rate * 2;
            var d = new float[n]; var rnd = new System.Random(7);
            float lp = 0f, hpPrev = 0f, hpOut = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rnd.NextDouble() * 2 - 1);
                lp += (w - lp) * 0.35f;                     // 너무 거칠지 않게
                hpOut = 0.92f * (hpOut + lp - hpPrev); hpPrev = lp; // 저음 제거
                float grain = rnd.NextDouble() < 0.004 ? (float)(rnd.NextDouble() * 0.8) : 0f;
                float mod = 0.75f + 0.25f * Mathf.Sin(i / (float)rate * Mathf.PI * 2f * 1.5f);
                d[i] = (hpOut * 0.5f + grain) * mod;
            }
            int x = rate / 10; // 반복 이음 크로스페이드
            for (int i = 0; i < x; i++) { float t = i / (float)x; d[i] = d[i] * t + d[n - x + i] * (1 - t); }
            var c = AudioClip.Create("Hourglass sand (synth)", n - x, 1, rate, false);
            var o = new float[n - x]; System.Array.Copy(d, o, n - x); c.SetData(o, 0);
            return c;
        }

        static AudioClip MakeKnockClip()
        {
            // 나무 받침에 유리·나무가 닿는 짧고 둥근 소리
            const int rate = 22050; int n = (int)(rate * 0.35f);
            var d = new float[n]; var rnd = new System.Random(3);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float body = Mathf.Sin(2f * Mathf.PI * 180f * t) * Mathf.Exp(-t * 22f)
                           + 0.5f * Mathf.Sin(2f * Mathf.PI * 410f * t) * Mathf.Exp(-t * 35f)
                           + 0.25f * Mathf.Sin(2f * Mathf.PI * 1250f * t) * Mathf.Exp(-t * 60f);
                float click = (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-t * 400f) * 0.4f;
                d[i] = (body + click) * 0.6f;
            }
            var c = AudioClip.Create("Hourglass knock (synth)", n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
