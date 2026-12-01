using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 침실 벽에 걸린 대리석 부조판. 동굴 귀환 경로가 홈으로 새겨져 있고(바탕),
    /// 엔딩이 시작되면 내가 실제로 걸은 길이 금빛으로 차오르며 구간 시간·멈춘 곳·그녀를 놓친 곳이 새겨짐.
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

        [Header("글자")]
        public Color inscriptionColor = new Color(0.2f, 0.14f, 0.09f);
        public Color gildedColor = new Color(0.62f, 0.42f, 0.12f);
        public float labelSize = 0.0068f;
        public float totalsSize = 0.0085f;
        public float totalsY = -0.33f;

        [Header("연출")]
        public float revealSeconds = 7f;

        Transform drawn;
        Transform lostIcon;
        Material lostIconMat;
        float lostPulseStart;

        public bool Revealed { get; private set; }

        // 동굴 좌표(XZ) → 부조판 로컬 좌표. 경로가 가장 긴 축을 가로로 눕힘(왼쪽 = 하데스의 방, 오른쪽 = 지상)
        Vector3 origin; float scale = 1f; bool zIsLong = true; float flipU = 1f;

        public void Draw(JourneyRecord r)
        {
            if (drawn) Destroy(drawn.gameObject);
            drawn = new GameObject("Journey inscription (runtime)").transform;
            drawn.SetParent(transform, false);
            Fit(r);
            Label("지상으로 돌아오는 길", new Vector3(0f, 0.41f, 0f), totalsSize * 1.15f, inscriptionColor, TextAnchor.MiddleCenter, true);

            // 1) 바탕: 동굴 길이 홈으로 새겨져 있음
            if (r.route.Length > 1) Line("Carved route", ToLocal(r.route), 0.04f, grooveMaterial, true);
            if (r.deadEnd.Length > 1) Line("Carved dead end", ToLocal(r.deadEnd), 0.022f, grooveMaterial, true);
            if (r.route.Length > 1)
            {
                Label("하데스의 방", Local(r.route[0]) + new Vector3(0f, -0.055f, 0f), labelSize, inscriptionColor, TextAnchor.UpperCenter, true);
                Label("지상", Local(r.route[r.route.Length - 1]) + new Vector3(0f, -0.055f, 0f), labelSize * 1.15f, inscriptionColor, TextAnchor.UpperCenter, true);
            }

            StartCoroutine(Reveal(r));
        }

        IEnumerator Reveal(JourneyRecord r)
        {
            Revealed = false;
            var pts = ToLocal(r.points);
            int split = r.hasLostMark && r.lostPointIndex >= 0 ? Mathf.Clamp(r.lostPointIndex, 1, pts.Count) : pts.Count;
            var together = pts.GetRange(0, split);
            var alone = split < pts.Count ? pts.GetRange(split - 1, pts.Count - split + 1) : new List<Vector3>();

            var gold = Line("Walked together", new List<Vector3>(), 0.014f, goldMaterial, false);
            var solo = alone.Count > 1 ? Line("Walked alone", new List<Vector3>(), 0.009f, soloMaterial ? soloMaterial : goldMaterial, false) : null;

            // 금빛 길이 출발부터 차오름 (실제 걸은 시간 순서대로)
            float t = 0f;
            int total = Mathf.Max(pts.Count, 1);
            while (t < revealSeconds)
            {
                t += Time.deltaTime;
                int n = Mathf.Clamp(Mathf.CeilToInt(total * t / revealSeconds), 0, total);
                Fill(gold, together, Mathf.Min(n, together.Count));
                if (solo) Fill(solo, alone, Mathf.Clamp(n - together.Count + 1, 0, alone.Count));
                if (r.hasLostMark && !lostIcon && n >= split) PlaceLostMark(r);
                yield return null;
            }
            Fill(gold, together, together.Count);
            if (solo) Fill(solo, alone, alone.Count);
            if (r.hasLostMark && !lostIcon) PlaceLostMark(r);

            // 멈춰 선 곳: 머문 시간에 비례한 금 점, 3초 이상은 초 새김
            int hesitations = 0;
            foreach (var s in r.stops)
            {
                if (s.lookedBack) hesitations++;
                float size = Mathf.Clamp(0.012f + s.seconds * 0.0025f, 0.012f, 0.04f);
                Dot(Local(s.position), size, s.lookedBack ? goldMaterial : dotMaterial);
                if (s.seconds >= 3f)
                    Label(s.seconds.ToString("0") + "초" + (s.lookedBack ? " · 망설임" : ""), Local(s.position) + new Vector3(0f, -size * 0.5f - 0.03f, 0f), labelSize * 0.85f, gildedColor, TextAnchor.UpperCenter, false);
                yield return new WaitForSeconds(0.12f);
            }

            // 구간별 걸린 시간
            for (int i = 0; i < r.sections.Count; i++)
            {
                var sec = r.sections[i];
                float dur = sec.end - sec.start;
                if (dur <= 0.5f) continue;
                Label(sec.label + "  " + JourneyRecord.Clock(dur), Local(sec.at) + new Vector3(0f, 0.045f, 0f), labelSize, gildedColor, TextAnchor.LowerCenter, false);
                yield return new WaitForSeconds(0.25f);
            }

            // 맨 아래 새김: 전체 시간
            string totals;
            if (r.Brought)
                totals = "지상까지 함께 걸은 시간  " + JourneyRecord.Clock(r.totalSeconds);
            else if (r.hasLostMark)
                totals = "지상까지  " + JourneyRecord.Clock(r.totalSeconds) + "   ·   그중 홀로  " + JourneyRecord.Clock(r.totalSeconds - r.lostSeconds);
            else
                totals = "지상까지  " + JourneyRecord.Clock(r.totalSeconds);
            Label(totals, new Vector3(0f, totalsY, 0f), totalsSize, gildedColor, TextAnchor.MiddleCenter, false);
            Label("멈춰 선 순간 " + r.stops.Count + "번" + (hesitations > 0 ? "   ·   뒤를 망설인 순간 " + hesitations + "번" : ""), new Vector3(0f, totalsY - 0.065f, 0f), labelSize, inscriptionColor, TextAnchor.MiddleCenter, false);

            // 성공: 지상에 닿은 끝에 그녀가 바로 뒤에 함께 서 있음
            if (r.Brought && pts.Count > 1)
            {
                Vector3 end = pts[pts.Count - 1];
                Vector3 back = (pts[Mathf.Max(0, pts.Count - 6)] - end); back.z = 0f;
                Icon(end + (back.sqrMagnitude > 1e-6f ? back.normalized * 0.03f : Vector3.left * 0.03f), false);
                Label("함께", end + new Vector3(0f, 0.07f, 0f), labelSize, gildedColor, TextAnchor.LowerCenter, false);
            }
            Revealed = true;
        }

        void PlaceLostMark(JourneyRecord r)
        {
            Vector3 p = Local(r.lostAt);
            lostIcon = Icon(p, true);
            lostPulseStart = Time.time;
            string what = r.outcome == JourneyRecord.Outcome.LeftHerBehind ? "그녀를 두고 떠난 곳" : "그녀를 놓친 곳";
            Label(what + "  ·  " + JourneyRecord.Clock(r.lostSeconds), p + new Vector3(0.05f, -0.06f, 0f), labelSize * 1.1f, new Color(0.16f, 0.36f, 0.5f), TextAnchor.UpperLeft, false);
        }

        void Update()
        {
            // 놓친 자리의 그녀는 숨 쉬듯 희미하게 깜빡임
            if (!lostIcon || !lostIconMat) return;
            float k = 0.8f + 0.2f * Mathf.Sin((Time.time - lostPulseStart) * 2.2f);
            lostIconMat.SetFloat("_Opacity", k);
        }

        Transform Icon(Vector3 local, bool lost)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = lost ? "Eurydice - lost here" : "Eurydice - together";
            q.transform.SetParent(drawn, false);
            float h = lost ? 0.2f : 0.14f;
            float aspect = eurydiceIcon ? (float)eurydiceIcon.width / eurydiceIcon.height : 0.66f;
            q.transform.localScale = new Vector3(h * aspect, h, 1f);
            q.transform.localPosition = local + new Vector3(0f, h * 0.45f, -0.026f);
            var mr = q.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (eurydiceMaterial)
            {
                var m = new Material(eurydiceMaterial);
                if (eurydiceIcon) m.SetTexture("_MainTex", eurydiceIcon);
                m.SetFloat("_Dissolve", 0f);
                m.SetFloat("_Opacity", lost ? 0.8f : 1f);
                mr.sharedMaterial = m;
                if (lost) lostIconMat = m;
            }
            return q.transform;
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

        Vector3 Local(Vector3 cave)
        {
            Vector3 d = cave - origin;
            float u = (zIsLong ? d.z : d.x) * flipU, v = zIsLong ? d.x : -d.z;
            return new Vector3(mapCenter.x + u * scale, mapCenter.y + v * scale, -surfaceOffset);
        }

        List<Vector3> ToLocal(IList<Vector3> cave)
        {
            var list = new List<Vector3>(cave.Count);
            foreach (var p in cave) list.Add(Local(p));
            return list;
        }

        // ── 그리기 도우미 ─────────────────────────────────
        LineRenderer Line(string name, List<Vector3> pts, float width, Material m, bool full)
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
            if (full) { lr.positionCount = pts.Count; lr.SetPositions(pts.ToArray()); }
            else lr.positionCount = 0;
            return lr;
        }

        static void Fill(LineRenderer lr, List<Vector3> pts, int n)
        {
            if (!lr || lr.positionCount == n) return;
            lr.positionCount = n;
            for (int i = 0; i < n; i++) lr.SetPosition(i, pts[i] + new Vector3(0f, 0f, -0.008f)); // 새겨진 홈과 8mm 띄워 깜빡임(z-fighting) 방지
        }

        void Dot(Vector3 local, float size, Material m)
        {
            var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(d.GetComponent<Collider>());
            d.name = "Stop";
            d.transform.SetParent(drawn, false);
            d.transform.localPosition = local + new Vector3(0f, 0f, -0.014f);
            d.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            d.transform.localScale = new Vector3(size, 0.002f, size);
            var mr = d.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (m) mr.sharedMaterial = m;
        }

        TextMesh Label(string text, Vector3 local, float size, Color c, TextAnchor anchor, bool carved)
        {
            var tm = OrpheusText.Create(drawn, carved ? "Carved label" : "Gilded label", size, anchor);
            tm.transform.localPosition = local + new Vector3(0f, 0f, -0.018f);
            tm.text = text;
            tm.color = c;
            return tm;
        }
    }
}
