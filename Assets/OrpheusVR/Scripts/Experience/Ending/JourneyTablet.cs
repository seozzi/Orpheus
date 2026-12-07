using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 침실 벽에 걸린 대리석 부조판. 그림과 움직임 위주로 여정을 보여 주고, 글자는 짧은 새김만 하나씩 떠오름.
    /// - 바탕: 동굴 귀환 길이 홈으로 새겨져 있음. 출발(하데스의 방)은 어두운 고리, 도착(지상)은 해 문양
    /// - 빛 구슬이 출발부터 내가 걸은 길을 따라가며 금빛 선을 그림. 에우리디케의 흉상(가슴 위)이 바로 뒤를 따라옴
    /// - 멈춰 선 곳에서 구슬이 잠깐 멈추고, 머문 시간만큼 점이 자라며 물결이 퍼짐. 뒤를 망설인 곳은 계속 숨 쉬는 고리
    /// - 실패: 그녀를 놓친 곳에서 그녀가 멈춰 희미하게 깜빡이고, 그 뒤 길은 차가운 은빛
    /// - 아래 시간 띠: 전체 걸린 시간이 구슬과 함께 차오름 (금 = 함께, 은 = 홀로). 그 아래 한 줄 요약
    /// 좌표: 이 오브젝트의 +z가 벽 안쪽(보는 사람 시선 방향), x 오른쪽, y 위. 그림은 z = -surfaceOffset 면에.
    /// </summary>
    public class JourneyTablet : MonoBehaviour
    {
        [Header("지도 영역 (로컬, m)")]
        public Vector2 mapCenter = new Vector2(0f, 0f);
        public Vector2 mapSize = new Vector2(1.36f, 0.44f);
        public float surfaceOffset = 0.004f;

        [Header("재질")]
        public Material grooveMaterial;   // 새겨진 홈 (어두운 돌)
        public Material goldMaterial;     // 함께 걸은 길 (금)
        public Material soloMaterial;     // 홀로 걸은 길 (차가운 은빛)
        public Material dotMaterial;      // 멈춘 곳
        public Material eurydiceMaterial; // 그녀의 작은 모습 (홀로그램 셰이더)
        public Texture2D eurydiceIcon;

        [Header("글자 (짧은 새김만, 구슬이 지나갈 때 하나씩 떠오름)")]
        [Tooltip("제목·장소 이름·요약 줄 (밝은 금빛 새김)")]
        public Color captionColor = new Color(0.86f, 0.72f, 0.48f);
        public Color gildedColor = new Color(0.62f, 0.42f, 0.12f);
        public Color lostColor = new Color(0.55f, 0.78f, 0.92f);
        public float labelSize = 0.0068f;
        public float totalsSize = 0.0085f;
        [Tooltip("시간 띠의 높이 (로컬 y)")]
        public float totalsY = -0.33f;

        [Header("연출")]
        [Tooltip("빛 구슬이 길 끝까지 가는 시간 (멈춤 제외)")]
        public float revealSeconds = 7f;
        [Tooltip("멈춰 선 곳마다 구슬이 머무는 시간의 합 상한")]
        public float maxPauseSeconds = 4f;

        // 겹쳐 그리는 층 (벽면에서 띄운 거리, m). 서로 4mm 이상 떨어뜨려 깜빡임 방지
        const float ZGroove = 0f, ZTrail = -0.006f, ZDot = -0.012f, ZRing = -0.016f, ZHead = -0.02f, ZIcon = -0.03f;

        Transform drawn;
        public bool Revealed { get; private set; }

        // 애니메이션 상태 (Update에서 씀)
        Transform sunRays, head;
        LineRenderer headHalo;
        Transform lostIcon; Material lostIconMat; float lostPulseStart;
        readonly List<LineRenderer> breathing = new List<LineRenderer>();
        readonly List<float> breathingRadius = new List<float>();
        readonly List<Material> runtimeMats = new List<Material>();
        List<Vector3> path; float[] cum; float pathLen;
        Transform glint; float glintStart = -1f;

        // 그녀: 원래 에우리디케 이미지를 가슴 위로 자른 흉상 (Resources/Ending/eurydice_bust, 아래쪽은 부드럽게 흐려짐)
        const float IconH = 0.14f;
        Texture2D bust;

        // 동굴 좌표(XZ) → 부조판 로컬 좌표. 경로가 가장 긴 축을 가로로 눕힘(왼쪽 = 하데스의 방, 오른쪽 = 지상)
        Vector3 origin; float scale = 1f; bool zIsLong = true; float flipU = 1f;

        public void Draw(JourneyRecord r)
        {
            StopAllCoroutines();
            if (drawn) Destroy(drawn.gameObject);
            breathing.Clear(); breathingRadius.Clear();
            lostIcon = null; head = null; glint = null; glintStart = -1f;
            if (!bust) bust = Resources.Load<Texture2D>("Ending/eurydice_bust");
            drawn = new GameObject("Journey inscription (runtime)").transform;
            drawn.SetParent(transform, false);
            Fit(r);

            Label("지상으로 돌아오는 길", new Vector3(0f, 0.41f, 0f), totalsSize * 1.15f, captionColor, TextAnchor.MiddleCenter);

            // 바탕: 동굴 길이 홈으로 새겨져 있음
            if (r.route.Length > 1) Line("Carved route", ToLocal(r.route), 0.034f, grooveMaterial, ZGroove);
            if (r.deadEnd.Length > 1) Line("Carved dead end", ToLocal(r.deadEnd), 0.02f, grooveMaterial, ZGroove);
            if (r.route.Length > 0)
            {
                // 출발: 어두운 고리 (하데스의 방)
                Vector3 s = Local(r.route[0]);
                Disc("Start - Hades", s, 0.03f, grooveMaterial, ZDot);
                Ring("Start ring", s, 0.034f, 0.006f, grooveMaterial, ZDot);
                Label("하데스의 방", s + new Vector3(0f, -0.05f, 0f), labelSize, captionColor, TextAnchor.UpperCenter);
                Label("지상", Local(r.route[r.route.Length - 1]) + new Vector3(0f, -0.075f, 0f), labelSize * 1.15f, captionColor, TextAnchor.UpperCenter);
                // 도착: 해 문양 (지상). 처음엔 새겨진 홈 색, 구슬이 닿으면 금빛으로 켜짐
                BuildSun(Local(r.route[r.route.Length - 1]));
            }

            StartCoroutine(Reveal(r));
        }

        IEnumerator Reveal(JourneyRecord r)
        {
            Revealed = false;
            path = ToLocal(r.points);
            int n = path.Count;

            // 시간 띠 (바닥에 새겨진 홈 + 차오르는 금/은)
            barY = totalsY;
            Line("Time bar groove", new List<Vector3> { new Vector3(barL, barY, 0f), new Vector3(barR, barY, 0f) }, 0.014f, grooveMaterial, ZGroove);
            barGold = Line("Time bar together", new List<Vector3> { new Vector3(barL, barY, 0f), new Vector3(barL, barY, 0f) }, 0.009f, goldMaterial, ZTrail);
            barSolo = Line("Time bar alone", new List<Vector3> { new Vector3(barL, barY, 0f), new Vector3(barL, barY, 0f) }, 0.007f, soloMaterial ? soloMaterial : goldMaterial, ZTrail);
            float total = Mathf.Max(r.totalSeconds, 0.01f);
            barShown = 0f;
            bool timesOk = r.times.Count == n && n > 0;

            if (n < 2)
            {
                SetBar(barGold, 0f, 1f);
                Finish(r);
                yield break;
            }

            // 길이 누적 (구슬은 일정한 속도로 이동)
            cum = new float[n];
            for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + Vector2.Distance(path[i - 1], path[i]);
            pathLen = Mathf.Max(cum[n - 1], 1e-4f);

            int split = r.hasLostMark && r.lostPointIndex >= 0 ? Mathf.Clamp(r.lostPointIndex, 1, n - 1) : n - 1;
            float sLost = r.hasLostMark ? cum[split] : float.MaxValue;
            tLost = r.hasLostMark ? Mathf.Clamp01(r.lostSeconds / total) : 1f;

            var gold = new Trail(Line("Walked together", null, 0.013f, goldMaterial, ZTrail), path, cum, 0, split);
            Trail solo = r.hasLostMark ? new Trail(Line("Walked alone", null, 0.008f, soloMaterial ? soloMaterial : goldMaterial, ZTrail), path, cum, split, n - 1) : null;

            // 멈춘 곳 → 길 위 위치(누적 길이)와 구슬이 머물 시간
            var stopS = new List<float>(); var stopPause = new List<float>(); float pauseSum = 0f;
            foreach (var st in r.stops)
            {
                int idx = Nearest(Local(st.position));
                stopS.Add(cum[idx]);
                float p = Mathf.Clamp(0.35f + st.seconds * 0.06f, 0.35f, 1.3f);
                stopPause.Add(p); pauseSum += p;
            }
            float pauseScale = pauseSum > maxPauseSeconds ? maxPauseSeconds / pauseSum : 1f;
            // 시간 띠 위의 멈춤 눈금
            for (int i = 0; i < r.stops.Count; i++)
            {
                int idx = Nearest(Local(r.stops[i].position));
                float f = timesOk ? Mathf.Clamp01(r.times[idx] / total) : cum[idx] / pathLen;
                Disc("Bar tick", new Vector3(Mathf.Lerp(barL, barR, f), barY, 0f), r.stops[i].lookedBack ? 0.016f : 0.011f, r.stops[i].lookedBack ? goldMaterial : dotMaterial, ZDot);
            }

            // 빛 구슬과 뒤따르는 그녀
            head = Disc("Light bead", path[0], 0.024f, goldMaterial, ZHead).transform;
            headHalo = Ring("Light bead halo", path[0], 0.02f, 0.003f, goldMaterial, ZHead);
            var follower = Icon(path[0], IconH);
            const float followGap = 0.07f;

            float speed = pathLen / Mathf.Max(revealSeconds, 0.5f);
            float s = 0f;
            int nextStop = 0;
            bool lostPlaced = false, soloStarted = false;
            // 멈춘 곳 순서대로 (길 위 위치 기준)
            var order = new List<int>(); for (int i = 0; i < stopS.Count; i++) order.Add(i);
            order.Sort((a, b) => stopS[a].CompareTo(stopS[b]));

            while (true)
            {
                float dt = Time.deltaTime;
                float target = s + speed * dt;
                // 다음 멈춘 곳에 닿으면 거기서 잠깐 머묾 (점이 자라고 물결)
                if (nextStop < order.Count && target >= stopS[order[nextStop]])
                {
                    int k = order[nextStop++];
                    s = stopS[k];
                    MoveHead(s, gold, solo, sLost, follower, followGap, ref lostPlaced, ref soloStarted, r);
                    float barGoal = TimeAt(s + 0.02f, timesOk, r, total); // 머문 시간만큼 띠가 차오름
                    yield return StopBloom(r.stops[k], PointAt(s), stopPause[k] * pauseScale, barGoal);
                    continue;
                }
                s = Mathf.Min(target, pathLen);
                MoveHead(s, gold, solo, sLost, follower, followGap, ref lostPlaced, ref soloStarted, r);
                barShown = Mathf.MoveTowards(barShown, TimeAt(s, timesOk, r, total), dt * 0.35f);
                SetBarSplit(barShown);
                if (s >= pathLen) break;
                yield return null;
            }
            // 시간 띠 마저 채움
            while (barShown < 0.999f)
            {
                barShown = Mathf.MoveTowards(barShown, 1f, Time.deltaTime * 0.5f);
                SetBarSplit(barShown);
                yield return null;
            }

            // 지상에 닿음: 해가 켜지고 물결
            LightSun();
            Ripple(path[n - 1], 0.05f, 0.12f, 1.6f, goldMaterial);
            if (r.Brought)
            {
                // 그녀가 바로 곁에 와서 섬
                Vector3 feet = path[n - 1] + new Vector3(-0.05f, 0f, 0f);
                Vector3 from = follower.localPosition, to = IconPos(feet, IconH);
                for (float t = 0f; t < 1f; t += Time.deltaTime / 0.8f) { follower.localPosition = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)); yield return null; }
                follower.localPosition = to;
                Label("함께", feet + new Vector3(0f, IconH + 0.035f, 0f), labelSize, gildedColor, TextAnchor.LowerCenter);
            }
            else if (!lostPlaced) follower.gameObject.SetActive(false);

            Finish(r);
        }

        void Finish(JourneyRecord r)
        {
            // 시간 띠 오른쪽 끝: 전체 걸린 시간. 아래 한 줄: 함께/홀로 걸은 시간과 멈춘 횟수
            Label(JourneyRecord.Clock(r.totalSeconds), new Vector3(barR + 0.03f, barY, 0f), totalsSize, gildedColor, TextAnchor.MiddleLeft);
            int hesitations = 0;
            foreach (var st in r.stops) if (st.lookedBack) hesitations++;
            string line;
            if (r.Brought) line = "함께 걸은 시간  " + JourneyRecord.Clock(r.totalSeconds);
            else if (r.hasLostMark) line = "함께  " + JourneyRecord.Clock(r.lostSeconds) + "   ·   홀로  " + JourneyRecord.Clock(r.totalSeconds - r.lostSeconds);
            else line = "지상까지  " + JourneyRecord.Clock(r.totalSeconds);
            line += "   ·   멈춰 선 순간 " + r.stops.Count + "번";
            if (hesitations > 0) line += "   ·   뒤를 망설인 순간 " + hesitations + "번";
            Label(line, new Vector3((barL + barR) * 0.5f, barY - 0.055f, 0f), labelSize, captionColor, TextAnchor.MiddleCenter);
            if (head) head.gameObject.SetActive(false);
            if (headHalo) headHalo.gameObject.SetActive(false);
            glintStart = Time.time + 1.5f;
            Revealed = true;
        }

        void MoveHead(float s, Trail gold, Trail solo, float sLost, Transform follower, float gap, ref bool lostPlaced, ref bool soloStarted, JourneyRecord r)
        {
            Vector3 p = PointAt(s);
            head.localPosition = Z(p, ZHead);
            headHalo.transform.localPosition = Z(p, ZHead);
            gold.Advance(Mathf.Min(s, sLost));
            if (solo != null && s > sLost)
            {
                solo.Advance(s);
                if (!soloStarted)
                {
                    soloStarted = true;
                    // 홀로 걷는 구슬은 차가운 빛
                    var sm = soloMaterial ? soloMaterial : goldMaterial;
                    head.GetComponent<MeshRenderer>().sharedMaterial = sm;
                    headHalo.sharedMaterial = sm;
                }
            }

            // 그녀는 구슬 조금 뒤를 따라옴. 놓친 곳에 닿으면 거기 멈춤
            if (!lostPlaced)
            {
                float fs = Mathf.Max(0f, s - gap);
                if (r.hasLostMark && fs >= sLost)
                {
                    lostPlaced = true;
                    PlaceLost(follower, PointAt(sLost), r);
                }
                else follower.localPosition = IconPos(PointAt(fs), IconH);
            }
        }

        // 멈춘 곳: 구슬이 머무는 동안 점이 자라고, 끝나면 물결이 퍼짐
        IEnumerator StopBloom(TrajectoryRecorder.Stop st, Vector3 at, float seconds, float barGoal)
        {
            float size = Mathf.Clamp(0.014f + st.seconds * 0.0025f, 0.014f, 0.042f);
            var dot = Disc(st.lookedBack ? "Hesitation" : "Stop", at, 0.001f, st.lookedBack ? goldMaterial : dotMaterial, ZDot).transform;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                dot.localScale = new Vector3(size * k, 0.002f, size * k);
                barShown = Mathf.MoveTowards(barShown, barGoal, Time.deltaTime * 0.35f);
                SetBarSplit(barShown);
                if (headHalo) { float h = 1f + 0.5f * Mathf.Sin(t * 9f); headHalo.transform.localScale = new Vector3(h, h, 1f); }
                yield return null;
            }
            dot.localScale = new Vector3(size, 0.002f, size);
            if (headHalo) headHalo.transform.localScale = Vector3.one;
            if (st.seconds >= 3f)
                Label(st.seconds.ToString("0") + "초" + (st.lookedBack ? " · 망설임" : ""), at + new Vector3(0f, -size * 0.5f - 0.025f, 0f), labelSize * 0.85f, gildedColor, TextAnchor.UpperCenter);
            Ripple(at, size * 0.5f, size * 0.5f + 0.05f, 1.1f, st.lookedBack ? goldMaterial : dotMaterial);
            if (st.lookedBack)
            {
                // 뒤를 망설인 곳: 계속 천천히 숨 쉬는 고리
                float rad = size * 0.5f + 0.012f;
                breathing.Add(Ring("Hesitation ring", at, rad, 0.003f, goldMaterial, ZRing));
                breathingRadius.Add(rad);
            }
        }

        void PlaceLost(Transform follower, Vector3 at, JourneyRecord r)
        {
            string what = r.outcome == JourneyRecord.Outcome.LeftHerBehind ? "그녀를 두고 떠난 곳" : "그녀를 놓친 곳";
            Label(what + "  ·  " + JourneyRecord.Clock(r.lostSeconds), at + new Vector3(-IconH * 0.55f - 0.01f, IconH * 0.4f, 0f), labelSize * 1.1f, lostColor, TextAnchor.MiddleRight); // 그녀 왼쪽 위 빈 곳에
            // 그녀가 그 자리에 멈춰 조금 커지고, 희미하게 깜빡이며 남음
            lostIcon = follower;
            StartCoroutine(GrowIcon(follower, at, IconH, IconH * 1.1f, 0.6f));
            var mr = follower.GetComponent<MeshRenderer>();
            lostIconMat = mr ? mr.sharedMaterial : null;
            lostPulseStart = Time.time;
            Ripple(at, 0.02f, 0.11f, 1.6f, soloMaterial ? soloMaterial : goldMaterial);
            Ring("Lost here ring", at, 0.028f, 0.004f, soloMaterial ? soloMaterial : goldMaterial, ZRing);
        }

        IEnumerator GrowIcon(Transform icon, Vector3 at, float h0, float h1, float seconds)
        {
            float aspect = Aspect();
            for (float t = 0f; t <= seconds; t += Time.deltaTime)
            {
                float h = Mathf.Lerp(h0, h1, Mathf.SmoothStep(0f, 1f, t / seconds));
                icon.localScale = new Vector3(h * aspect, h, 1f);
                icon.localPosition = IconPos(at, h);
                yield return null;
            }
            icon.localScale = new Vector3(h1 * aspect, h1, 1f);
            icon.localPosition = IconPos(at, h1);
        }

        void Update()
        {
            float t = Time.time;
            // 해 문양이 아주 천천히 돎
            if (sunRays) sunRays.localRotation = Quaternion.Euler(0f, 0f, -t * 8f);
            // 놓친 자리의 그녀는 숨 쉬듯 희미하게 깜빡임
            if (lostIcon && lostIconMat) lostIconMat.SetFloat("_Opacity", 0.55f + 0.3f * Mathf.Sin((t - lostPulseStart) * 2.2f));
            // 망설인 곳의 고리가 숨 쉼
            for (int i = 0; i < breathing.Count; i++)
            {
                if (!breathing[i]) continue;
                float k = 1f + 0.35f * (0.5f + 0.5f * Mathf.Sin(t * 1.6f + i * 1.3f));
                breathing[i].transform.localScale = new Vector3(k, k, 1f);
            }
            // 다 그려진 뒤: 작은 빛이 금빛 길을 따라 가끔 한 번씩 흐름
            if (glintStart > 0f && path != null && cum != null && t >= glintStart)
            {
                const float dur = 3.2f, every = 7f;
                float u = (t - glintStart) / dur;
                if (!glint) glint = Disc("Glint", path[0], 0.014f, Bright(), ZHead).transform;
                if (u <= 1f) { glint.gameObject.SetActive(true); glint.localPosition = Z(PointAt(Mathf.SmoothStep(0f, 1f, u) * pathLen), ZHead); }
                else { glint.gameObject.SetActive(false); glintStart = t + every - dur; }
            }
        }

        void OnDestroy()
        {
            foreach (var m in runtimeMats) if (m) Destroy(m);
        }

        // ── 해 문양 ───────────────────────────────────────
        MeshRenderer sunDisc; readonly List<Renderer> sunParts = new List<Renderer>();

        void BuildSun(Vector3 at)
        {
            sunParts.Clear();
            sunDisc = Disc("Sun - surface", at, 0.05f, grooveMaterial, ZDot).GetComponent<MeshRenderer>();
            sunParts.Add(sunDisc);
            sunRays = new GameObject("Sun rays").transform;
            sunRays.SetParent(drawn, false);
            sunRays.localPosition = Z(at, ZDot);
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f;
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                var ray = Line("Ray", new List<Vector3> { d * 0.036f, d * (i % 2 == 0 ? 0.062f : 0.052f) }, 0.006f, grooveMaterial, float.NaN);
                ray.transform.SetParent(sunRays, false);
                ray.transform.localPosition = Vector3.zero;
                sunParts.Add(ray);
            }
        }

        void LightSun()
        {
            foreach (var p in sunParts) if (p) p.sharedMaterial = goldMaterial;
        }

        // ── 시간 띠 ───────────────────────────────────────
        const float barL = -0.62f, barR = 0.5f;
        float barY, barShown, tLost = 1f;
        LineRenderer barGold, barSolo;

        void SetBar(LineRenderer lr, float f0, float f1)
        {
            lr.SetPosition(0, new Vector3(Mathf.Lerp(barL, barR, f0), barY, lr.GetPosition(0).z));
            lr.SetPosition(1, new Vector3(Mathf.Lerp(barL, barR, f1), barY, lr.GetPosition(1).z));
        }

        void SetBarSplit(float f)
        {
            SetBar(barGold, 0f, Mathf.Min(f, tLost));
            SetBar(barSolo, tLost, Mathf.Max(f, tLost));
        }

        float TimeAt(float s, bool timesOk, JourneyRecord r, float total)
        {
            if (!timesOk) return s / pathLen;
            int i = Index(s);
            if (i >= path.Count - 1) return Mathf.Clamp01(r.times[path.Count - 1] / total);
            float seg = cum[i + 1] - cum[i];
            float k = seg > 1e-6f ? (s - cum[i]) / seg : 0f;
            return Mathf.Clamp01(Mathf.Lerp(r.times[i], r.times[i + 1], k) / total);
        }

        // ── 길 위 위치 ────────────────────────────────────
        int Index(float s)
        {
            int lo = 0, hi = cum.Length - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (cum[mid] <= s) lo = mid; else hi = mid - 1; }
            return lo;
        }

        Vector3 PointAt(float s)
        {
            if (path == null || path.Count == 0) return Vector3.zero;
            int i = Index(Mathf.Clamp(s, 0f, pathLen));
            if (i >= path.Count - 1) return path[path.Count - 1];
            float seg = cum[i + 1] - cum[i];
            return Vector3.Lerp(path[i], path[i + 1], seg > 1e-6f ? (s - cum[i]) / seg : 0f);
        }

        int Nearest(Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < path.Count; i++) { float d = (path[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return best;
        }

        /// <summary>구슬을 따라 늘어나는 선. 이미 지나간 꼭짓점은 다시 쓰지 않음</summary>
        class Trail
        {
            readonly LineRenderer lr; readonly List<Vector3> pts; readonly float[] cum; readonly int from, to; int fixedUpTo;
            public Trail(LineRenderer lr, List<Vector3> pts, float[] cum, int from, int to)
            {
                this.lr = lr; this.pts = pts; this.cum = cum; this.from = from; this.to = to; fixedUpTo = from;
                lr.positionCount = 1; lr.SetPosition(0, Z(pts[from], ZTrail));
            }
            public void Advance(float s)
            {
                int i = fixedUpTo;
                while (i < to && cum[i + 1] <= s) i++;
                if (i != fixedUpTo)
                {
                    lr.positionCount = i - from + 2;
                    for (int k = fixedUpTo + 1; k <= i; k++) lr.SetPosition(k - from, Z(pts[k], ZTrail));
                    fixedUpTo = i;
                }
                else if (lr.positionCount < i - from + 2) lr.positionCount = i - from + 2;
                Vector3 tip = pts[i];
                if (i < to) { float seg = cum[i + 1] - cum[i]; tip = Vector3.Lerp(pts[i], pts[i + 1], seg > 1e-6f ? Mathf.Clamp01((s - cum[i]) / seg) : 0f); }
                lr.SetPosition(lr.positionCount - 1, Z(tip, ZTrail));
            }
        }

        // ── 좌표 ───────────────────────────────────────────
        void Fit(JourneyRecord r)
        {
            var all = new List<Vector3>(r.route);
            all.AddRange(r.deadEnd);
            all.AddRange(r.points);
            if (all.Count == 0) { origin = Vector3.zero; scale = 1f; return; }
            Vector3 min = all[0], max = all[0];
            foreach (var p in all) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            float sx = Mathf.Max(max.x - min.x, 0.01f), sz = Mathf.Max(max.z - min.z, 0.01f);
            zIsLong = sz >= sx;
            float longSpan = zIsLong ? sz : sx, shortSpan = zIsLong ? sx : sz;
            scale = Mathf.Min(mapSize.x / longSpan, mapSize.y / shortSpan);
            origin = (min + max) * 0.5f;
            // 출발이 왼쪽에 오도록
            Vector3 start = r.route.Length > 0 ? r.route[0] : all[0];
            float su = zIsLong ? start.z - origin.z : start.x - origin.x;
            flipU = su <= 0f ? 1f : -1f;
        }

        /// <summary>동굴 좌표 → 부조판 면 위 (z = 0, 층은 그릴 때 정함)</summary>
        Vector3 Local(Vector3 cave)
        {
            Vector3 d = cave - origin;
            // 진행 방향이 오른쪽(+u)일 때 걷는 사람의 왼쪽이 위(+v): 갈림길 왼쪽 길 = 위, 오른쪽 길 = 아래 (거울상 방지)
            // Unity 왼손 좌표계: +z로 걸을 때 왼쪽은 -x, +x로 걸을 때 왼쪽은 +z
            float u = (zIsLong ? d.z : d.x) * flipU, v = (zIsLong ? -d.x : d.z) * flipU;
            return new Vector3(mapCenter.x + u * scale, mapCenter.y + v * scale, 0f);
        }

        List<Vector3> ToLocal(IList<Vector3> cave)
        {
            var list = new List<Vector3>(cave.Count);
            foreach (var p in cave) list.Add(Local(p));
            return list;
        }

        static Vector3 Z(Vector3 p, float layer) => new Vector3(p.x, p.y, layer - 0.004f);

        // ── 그리기 도우미 ─────────────────────────────────
        /// <param name="layer">float.NaN이면 pts를 그대로 씀 (부모 기준 좌표)</param>
        LineRenderer Line(string name, List<Vector3> pts, float width, Material m, float layer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(drawn, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.alignment = LineAlignment.TransformZ;
            lr.widthMultiplier = width;
            lr.numCornerVertices = 3;
            lr.numCapVertices = 3;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (m) lr.sharedMaterial = m;
            if (pts != null)
            {
                lr.positionCount = pts.Count;
                for (int i = 0; i < pts.Count; i++) lr.SetPosition(i, float.IsNaN(layer) ? pts[i] : Z(pts[i], layer));
            }
            else lr.positionCount = 0;
            return lr;
        }

        LineRenderer Ring(string name, Vector3 center, float radius, float width, Material m, float layer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(drawn, false);
            go.transform.localPosition = Z(center, layer);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.alignment = LineAlignment.TransformZ;
            lr.loop = true;
            lr.widthMultiplier = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (m) lr.sharedMaterial = m;
            const int seg = 40;
            lr.positionCount = seg;
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2f / seg; lr.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius); }
            return lr;
        }

        /// <summary>점에서 퍼져 나가며 가늘어져 사라지는 물결 (투명 재질 없이 두께로 사라짐)</summary>
        void Ripple(Vector3 at, float r0, float r1, float seconds, Material m)
        {
            StartCoroutine(RippleRoutine(Ring("Ripple", at, 1f, 0.006f, m, ZRing), r0, r1, seconds));
        }

        IEnumerator RippleRoutine(LineRenderer lr, float r0, float r1, float seconds)
        {
            float w0 = lr.widthMultiplier;
            for (float t = 0f; t < seconds && lr; t += Time.deltaTime)
            {
                float k = t / seconds;
                float r = Mathf.Lerp(r0, r1, 1f - (1f - k) * (1f - k));
                lr.transform.localScale = new Vector3(r, r, 1f);
                lr.widthMultiplier = w0 * (1f - k);
                yield return null;
            }
            if (lr) Destroy(lr.gameObject);
        }

        GameObject Disc(string name, Vector3 at, float size, Material m, float layer)
        {
            var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(d.GetComponent<Collider>());
            d.name = name;
            d.transform.SetParent(drawn, false);
            d.transform.localPosition = Z(at, layer);
            d.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            d.transform.localScale = new Vector3(size, 0.002f, size);
            var mr = d.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (m) mr.sharedMaterial = m;
            return d;
        }

        Texture2D IconTexture => bust ? bust : eurydiceIcon;
        float Aspect() { var tex = IconTexture; return tex ? (float)tex.width / tex.height : 1f; }
        static Vector3 IconPos(Vector3 feet, float h) => new Vector3(feet.x, feet.y + h * 0.45f, ZIcon - 0.004f);

        Transform Icon(Vector3 at, float h)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Eurydice bust (follows the light)";
            q.transform.SetParent(drawn, false);
            q.transform.localScale = new Vector3(h * Aspect(), h, 1f);
            q.transform.localPosition = IconPos(at, h);
            var mr = q.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (eurydiceMaterial)
            {
                var m = new Material(eurydiceMaterial);
                runtimeMats.Add(m);
                if (IconTexture) m.SetTexture("_MainTex", IconTexture);
                m.SetFloat("_Dissolve", 0f);
                m.SetFloat("_Opacity", 1f);
                mr.sharedMaterial = m;
            }
            return q.transform;
        }

        Material bright;
        Material Bright()
        {
            if (bright || !goldMaterial) return bright ? bright : goldMaterial;
            bright = new Material(goldMaterial);
            runtimeMats.Add(bright);
            if (bright.HasProperty("_BaseColor")) bright.SetColor("_BaseColor", new Color(1f, 0.96f, 0.84f));
            return bright;
        }

        TextMesh Label(string text, Vector3 local, float size, Color c, TextAnchor anchor)
        {
            var tm = OrpheusText.Create(drawn, "Label", size, anchor);
            tm.transform.localPosition = Z(local, ZRing);
            tm.text = text;
            tm.color = c;
            StartCoroutine(FadeInText(tm, 0.9f)); // 새김 글자가 천천히 떠오름
            return tm;
        }

        IEnumerator FadeInText(TextMesh tm, float seconds)
        {
            Color c = tm.color;
            for (float t = 0f; t < seconds && tm; t += Time.deltaTime) { tm.color = new Color(c.r, c.g, c.b, c.a * t / seconds); yield return null; }
            if (tm) tm.color = c;
        }
    }
}
