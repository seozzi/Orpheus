using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 모래시계 모래를 중력에 맞게 보여 줌.
    /// 원본 모델(PR-04)은 모래가 몸체 메시에 붙어 있어, PropInteractionFX가 180° 뒤집으면
    /// 위 유리 천장에 모래가 매달리고 아래 유리엔 원뿔이 거꾸로 달린 채로 남았다.
    /// 그래서 몸체 메시에서 모래 조각(유리 안쪽의 가운데 조각 3개)을 빼고, 유리 단면을 따라
    /// 회전체로 만든 모래를 대신 둔다. 뒤집힌 뒤에는 위쪽 칸이 가득 찬 채로 아래로 흘러내린다.
    /// 모델 좌표: z가 위(0~0.18), 목은 z=0.09, 받침·기둥·유리는 위아래 대칭.
    /// </summary>
    public class HourglassSand : MonoBehaviour
    {
        const float Neck = 0.09f, Height = 0.18f;
        const int Seg = 24;

        public float drainPerSecond = 0.025f;   // 기다리는 동안 위 칸이 줄어드는 속도(비율/초)
        [HideInInspector] public bool draining;

        float topFill = 0.35f, bottomFill = 0.65f; // 처음 모습: 원본 모델처럼 아래가 더 참
        bool flipped;                             // 모델 위아래가 바뀌었는지 (z+ 쪽이 아래)
        float zBottom;                            // 아래 칸 바닥 (유리 안쪽 시작)
        float[] radius;                           // 유리 반지름 표 (z 0~Height를 Bins칸)
        const int Bins = 72;
        Mesh mesh;

        /// <summary>모래시계 몸체 메시에서 모래를 빼고, 대신 움직이는 모래를 붙인다.</summary>
        public static HourglassSand Attach(Transform hourglass)
        {
            MeshFilter body = null, glass = null;
            foreach (var mf in hourglass.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                if (mf.name.ToLowerInvariant().EndsWith("_glass")) glass = mf; else body = mf;
            }
            if (!body || !glass) return null;
            Vector2 sandUV;
            if (!StripSand(body, out sandUV)) return null;

            var go = new GameObject("Hourglass sand (gravity)");
            go.transform.SetParent(body.transform, false);
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = body.GetComponent<Renderer>().sharedMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var s = go.AddComponent<HourglassSand>();
            s.Init(glass.sharedMesh, sandUV);
            return s;
        }

        /// <summary>뒤집기 동작이 끝났을 때 부름. 위로 올라간 칸의 모래가 바닥으로 쏟아진 상태가 된다.</summary>
        public void Flipped()
        {
            flipped = !flipped;
            float t = topFill; topFill = bottomFill; bottomFill = t;
            Rebuild();
        }

        Vector2 uv;

        void Init(Mesh glassMesh, Vector2 sandUV)
        {
            uv = sandUV;
            radius = new float[Bins + 1];
            float zMin = float.MaxValue;
            foreach (var v in glassMesh.vertices)
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(v.z / Height * Bins), 0, Bins);
                radius[i] = Mathf.Max(radius[i], new Vector2(v.x, v.y).magnitude);
                zMin = Mathf.Min(zMin, v.z);
            }
            // 빈 칸은 이웃 값으로 채움
            for (int i = 1; i <= Bins; i++) if (radius[i] <= 0f) radius[i] = radius[i - 1];
            for (int i = Bins - 1; i >= 0; i--) if (radius[i] <= 0f) radius[i] = radius[i + 1];
            zBottom = zMin + 0.004f;
            mesh = new Mesh { name = "Hourglass sand" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            Rebuild();
        }

        void Update()
        {
            if (!draining || topFill <= 0.04f) return;
            float d = Mathf.Min(topFill - 0.04f, drainPerSecond * Time.deltaTime);
            topFill -= d; bottomFill = Mathf.Min(1f, bottomFill + d);
            Rebuild();
        }

        float R(float z) // 유리 안쪽에 들어가게 조금 줄인 반지름
        {
            float f = Mathf.Clamp(z / Height * Bins, 0, Bins);
            int i = Mathf.Min((int)f, Bins - 1);
            return Mathf.Lerp(radius[i], radius[i + 1], f - i) * 0.9f;
        }

        void Rebuild()
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float bulb = Neck - zBottom;

            // 아래 칸: 바닥부터 벽을 따라 올라가 원뿔 꼭대기로 쌓인 더미
            if (bottomFill > 0.01f)
            {
                float level = zBottom + bottomFill * 0.7f * bulb;
                var prof = new List<Vector2> { new Vector2(0f, zBottom) };
                for (int k = 0; k <= 8; k++) { float z = Mathf.Lerp(zBottom, level, k / 8f); prof.Add(new Vector2(R(z), z)); }
                prof.Add(new Vector2(0f, Mathf.Min(level + R(level) * 0.55f, Neck - 0.004f)));
                Lathe(prof, verts, tris);
            }
            // 위 칸: 목에서부터 벽을 따라 찬 모래, 윗면은 가운데가 살짝 꺼짐(흘러내리는 자리)
            if (topFill > 0.01f)
            {
                float level = Neck + 0.003f + topFill * 0.85f * bulb;
                var prof = new List<Vector2> { new Vector2(0f, Neck - 0.002f) };
                for (int k = 0; k <= 8; k++) { float z = Mathf.Lerp(Neck, level, k / 8f); prof.Add(new Vector2(Mathf.Max(R(z), 0.0015f), z)); }
                prof.Add(new Vector2(0f, level - Mathf.Min(R(level) * 0.35f, level - Neck)));
                Lathe(prof, verts, tris);
            }

            if (flipped) // 모델이 뒤집혀 있으면 z를 거울로 돌려 중력 방향을 맞춤(감는 방향도 뒤집음)
            {
                for (int i = 0; i < verts.Count; i++) { var v = verts[i]; v.z = Height - v.z; verts[i] = v; }
                for (int i = 0; i < tris.Count; i += 3) { int t = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = t; }
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            var uvs = new List<Vector2>(verts.Count);
            for (int i = 0; i < verts.Count; i++) uvs.Add(uv);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

        /// <summary>(반지름, z) 단면을 z축으로 돌려 닫힌 회전체를 만든다. 바깥쪽이 앞면.</summary>
        static void Lathe(List<Vector2> prof, List<Vector3> verts, List<int> tris)
        {
            int b = verts.Count, n = prof.Count;
            for (int s = 0; s <= Seg; s++)
            {
                float a = s * Mathf.PI * 2f / Seg; float c = Mathf.Cos(a), si = Mathf.Sin(a);
                foreach (var p in prof) verts.Add(new Vector3(p.x * c, p.x * si, p.y));
            }
            for (int s = 0; s < Seg; s++)
                for (int k = 0; k < n - 1; k++)
                {
                    int i0 = b + s * n + k, i1 = i0 + 1, j0 = i0 + n, j1 = j0 + 1;
                    tris.Add(i0); tris.Add(j0); tris.Add(i1);
                    tris.Add(i1); tris.Add(j0); tris.Add(j1);
                }
        }

        /// <summary>
        /// 몸체 메시 복사본에서 모래 조각(유리 안 가운데에 있고 높이가 있는 연결 조각)을 지운다.
        /// 받침판·마개(납작)·기둥(가운데에서 벗어남)은 남긴다. 모래 색 UV를 돌려준다.
        /// </summary>
        static bool StripSand(MeshFilter mf, out Vector2 sandUV)
        {
            sandUV = Vector2.zero;
            var src = mf.sharedMesh;
            if (!src.isReadable) return false;
            var v = src.vertices; var t = src.triangles; var uvs = src.uv;
            int n = v.Length;
            var p = new int[n]; for (int i = 0; i < n; i++) p[i] = i;
            int Find(int x) { while (p[x] != x) { p[x] = p[p[x]]; x = p[x]; } return x; }
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++)
            {
                var k = Vector3Int.RoundToInt(v[i] * 1e5f);
                if (weld.TryGetValue(k, out int j)) p[Find(i)] = Find(j); else weld[k] = i;
            }
            for (int i = 0; i < t.Length; i += 3) { p[Find(t[i])] = Find(t[i + 1]); p[Find(t[i + 1])] = Find(t[i + 2]); }
            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (bounds.TryGetValue(r, out var bb)) { bb.Encapsulate(v[i]); bounds[r] = bb; }
                else bounds[r] = new Bounds(v[i], Vector3.zero);
            }
            var sand = new HashSet<int>();
            foreach (var kv in bounds)
            {
                var bb = kv.Value;
                bool centered = new Vector2(bb.center.x, bb.center.y).magnitude < 0.003f;
                bool inside = bb.extents.x < 0.03f && bb.min.z > 0.012f && bb.max.z < Height - 0.012f;
                if (centered && inside && bb.extents.z > 0.008f) sand.Add(kv.Key);
            }
            if (sand.Count == 0) return false;

            var keep = new List<int>(t.Length); var uvList = new List<Vector2>();
            for (int i = 0; i < t.Length; i += 3)
            {
                if (sand.Contains(Find(t[i]))) { if (uvs.Length == n) uvList.Add(uvs[t[i]]); continue; }
                keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]);
            }
            if (uvList.Count > 0)
            {
                uvList.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
                sandUV = uvList[uvList.Count / 2];
            }
            var m = Object.Instantiate(src);
            m.name = src.name + " (no sand)";
            m.SetTriangles(keep, 0);
            mf.sharedMesh = m;
            return true;
        }
    }
}
