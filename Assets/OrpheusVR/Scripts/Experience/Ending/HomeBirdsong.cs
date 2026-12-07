using System.Collections;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 엔딩 침실 창밖에서 들리는 새소리 (짹짹). 녹음 파일 없이 코드로 짧은 지저귐을 합성해 창 근처 3D 소리로 재생.
    /// EndingHome이 Awake에서 자동으로 붙임. 동굴 앰비언스는 침실로 넘어갈 때 동굴과 함께 꺼짐.
    /// </summary>
    public class HomeBirdsong : MonoBehaviour
    {
        [Tooltip("소리가 나는 곳 (비우면 침실의 창 'Window (west) and view'를 찾고, 없으면 플레이어 시작점 옆)")]
        public Transform source;
        [Tooltip("창 안쪽 기준에서 창밖으로 밀어내는 거리 (m)")]
        public float outside = 1.2f;
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("공간 음향 플러그인 게인 (dB)")]
        public float gainDb = 6f;
        [Tooltip("지저귐 묶음 사이 쉬는 시간 (초)")]
        public Vector2 gap = new Vector2(1.2f, 4.5f);
        [Tooltip("새 두 마리처럼 두 곳에서 번갈아")]
        public float secondBirdOffset = 1.6f;

        AudioSource[] birds;
        AudioClip[] calls;

        void Start()
        {
            Vector3 at = FindWindow();
            calls = new[] { MakeCall(3, 3400f, 4600f, 0.07f, 11), MakeCall(5, 4200f, 5600f, 0.05f, 23), MakeCall(2, 2800f, 4200f, 0.11f, 37), MakeCall(4, 5000f, 6200f, 0.04f, 51) };
            birds = new AudioSource[2];
            for (int i = 0; i < birds.Length; i++)
            {
                var go = new GameObject("Bird " + i);
                go.transform.SetParent(transform, false);
                go.transform.position = at + (i == 0 ? Vector3.zero : new Vector3(0f, 0.6f, secondBirdOffset));
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                OrpheusSpatialAudio.Setup(a, 3f, 25f); // 창밖 방향에서 들리는 공간 음향
                birds[i] = a;
            }
            StartCoroutine(Sing());
        }

        Vector3 FindWindow()
        {
            if (source) return source.position;
            var home = GetComponent<EndingHome>();
            Transform w = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Window (west) and view") { w = t; break; }
            if (w)
            {
                // 창 그룹 아래 렌더러 중 창틀(가장 작은 것들)의 중심을 창 위치로 사용
                var rs = w.GetComponentsInChildren<Renderer>(true);
                Bounds b = default; bool has = false;
                foreach (var r in rs)
                {
                    if (r.bounds.size.magnitude > 6f) continue; // 방을 감싼 파노라마 구 제외
                    if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                }
                if (has)
                {
                    Vector3 c = b.center;
                    Vector3 roomCenter = home && home.spawn ? home.spawn.position : transform.position;
                    Vector3 outDir = c - roomCenter; outDir.y = 0f;
                    return c + (outDir.sqrMagnitude > 1e-4f ? outDir.normalized : Vector3.left) * outside + Vector3.up * 0.4f;
                }
            }
            return (home && home.spawn ? home.spawn.position : transform.position) + new Vector3(-3f, 2f, 0f);
        }

        IEnumerator Sing()
        {
            yield return new WaitForSeconds(Random.Range(0.5f, 1.5f));
            while (true)
            {
                var a = birds[Random.Range(0, birds.Length)];
                int phrase = Random.Range(1, 4);
                for (int i = 0; i < phrase; i++)
                {
                    var c = calls[Random.Range(0, calls.Length)];
                    a.pitch = Random.Range(0.9f, 1.12f);
                    a.PlayOneShot(c, volume * Random.Range(0.6f, 1f));
                    OrpheusSpatialAudio.Apply(a, gainDb);
                    yield return new WaitForSeconds(c.length / a.pitch + Random.Range(0.05f, 0.25f));
                }
                yield return new WaitForSeconds(Random.Range(gap.x, gap.y));
            }
        }

        /// <summary>짹짹: 짧게 위로 휘는 음 n번 (피치 스윕 + 빠른 떨림 + 짧은 엔벨로프)</summary>
        static AudioClip MakeCall(int chirps, float f0, float f1, float chirpLen, int seed)
        {
            const int SR = 44100;
            var rng = new System.Random(seed);
            float spacing = chirpLen * 1.7f;
            int n = Mathf.CeilToInt((chirps * spacing + 0.05f) * SR);
            var data = new float[n];
            for (int k = 0; k < chirps; k++)
            {
                int start = Mathf.RoundToInt(k * spacing * SR);
                int len = Mathf.RoundToInt(chirpLen * (0.8f + 0.4f * (float)rng.NextDouble()) * SR);
                float a0 = f0 * (0.95f + 0.1f * (float)rng.NextDouble()), a1 = f1 * (0.95f + 0.1f * (float)rng.NextDouble());
                double phase = 0;
                for (int i = 0; i < len && start + i < n; i++)
                {
                    float t = (float)i / len;
                    float f = Mathf.Lerp(a0, a1, Mathf.Sin(t * Mathf.PI * 0.5f)) + 180f * Mathf.Sin(2f * Mathf.PI * 38f * i / SR);
                    phase += 2.0 * Mathf.PI * f / SR;
                    float env = Mathf.Sin(t * Mathf.PI); env *= env;
                    data[start + i] += (float)System.Math.Sin(phase) * env * 0.5f;
                }
            }
            var clip = AudioClip.Create("Bird call " + seed, n, 1, SR, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
