using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OrpheusVR
{
    /// <summary>
    /// 체험 전체의 소리: 발걸음(오르페우스·에우리디케), 동굴 앰비언스(3D 다지점 + 리버브 존), 리라.
    /// 씬 파일을 고치지 않도록 Resources/OrpheusSoundscape 프리팹을 OrpheusFlow가 있는 씬에 자동으로 붙임.
    /// OrpheusFlow는 수정하지 않고 공개 상태(lyrePlayed, flooding, drained, stage)를 보고 반응.
    /// </summary>
    public class OrpheusSoundscape : MonoBehaviour
    {
        const string ResourcePath = "OrpheusSoundscape";

        [Header("연결 (비우면 Start에서 한 번 찾음)")]
        public OrpheusFlow flow;

        [Header("발걸음")]
        public AudioClip[] footstepClips;
        [Range(0f, 1f)] public float playerStepVolume = 0.75f;
        [Tooltip("에우리디케 발소리 (뒤에서 따라오는지 귀로 알 수 있게)")]
        public bool eurydiceSteps = true;
        [Range(0f, 1f)] public float eurydiceStepVolume = 0.45f;
        public float eurydicePitch = 1.12f;

        [Header("동굴 앰비언스")]
        public AudioClip ambienceClip;
        [Tooltip("모든 곳에서 깔리는 2D 바닥 소리 (동굴 어디서나 항상 들림, 침실에서는 동굴과 함께 꺼짐)")]
        [Range(0f, 1f)] public float bedVolume = 1f;
        [Tooltip("배경음을 이 시각(초)부터 재생 (앞부분이 너무 조용함)")]
        public float bedStartTime = 20f;
        [Tooltip("통로 벽에 붙는 3D 소리 지점 볼륨")]
        [Range(0f, 1f)] public float emitterVolume = 0.55f;
        [Tooltip("경유점 몇 개마다 3D 지점을 하나 둘지")]
        public int emitterEvery = 1;
        [Tooltip("통로 중심에서 벽 쪽으로 밀어내는 거리 (m), 좌우 번갈아")]
        public float emitterSideOffset = 2.2f;
        public float emitterHeight = 2.4f;
        public float emitterMinDistance = 4f;
        public float emitterMaxDistance = 25f;
        [Tooltip("지점마다 피치를 조금씩 달리해 같은 소리가 겹쳐 들리지 않게")]
        public Vector2 emitterPitchRange = new Vector2(0.9f, 1.04f);
        [Tooltip("동굴 잔향 (Unity AudioReverbZone, 경유점마다 구)")]
        public bool reverbZones = true;
        public AudioReverbPreset reverbPreset = AudioReverbPreset.Cave;
        [Tooltip("하데스 방은 더 넓은 잔향")]
        public AudioReverbPreset hadesRoomPreset = AudioReverbPreset.Arena;
        [Tooltip("침수 중 앰비언스를 키우는 배율")]
        public float floodAmbienceBoost = 1.35f;
        [Tooltip("리라 연주 직후 잠깐 앰비언스를 낮추는 정도 (정령이 조용해짐)")]
        [Range(0f, 1f)] public float lyreDuck = 0.25f;
        [Tooltip("대사(VO)가 나오는 동안 배경 앰비언스를 줄이는 비율")]
        [Range(0f, 1f)] public float voiceDuck = 0.35f;

        [Header("공간 음향 (Meta XR Audio)")]
        [Tooltip("3D 소리에 더하는 공간 음향 플러그인 게인 (dB, 0~20). Unity 볼륨 1보다 크게 키울 때")]
        public float spatialGainDb = 9f;
        [Tooltip("동굴 3D 앰비언스 지점에 더하는 게인 (dB)")]
        public float emitterGainDb = 6f;

        [Header("리라")]
        [Tooltip("S2-1에서 리라를 집어 연주할 때")]
        public AudioClip lyrePerformance;
        [Tooltip("S2-3 바위가 울리는 선율 (물이 차는 동안 반복)")]
        public AudioClip lyreStoneMelody;
        [Tooltip("엔딩에서 조용히 흐르는 선율 (비우면 생략)")]
        public AudioClip lyreEnding;
        [Tooltip("단음 (낮은 음 → 높은 음). 리라 위치 안내, 돌 공명에 사용")]
        public AudioClip[] lyreNotes;
        [Range(0f, 1f)] public float lyreVolume = 0.9f;
        [Tooltip("리라를 아직 안 집었을 때 리라 쪽에서 들리는 안내 단음 간격 (초). 0이면 끔")]
        public float lyreHintInterval = 6f;
        [Tooltip("이 거리(m) 안에 들어와야 안내 단음 시작")]
        public float lyreHintRange = 14f;
        [Range(0f, 1f)] public float lyreHintVolume = 0.35f;
        [Range(0f, 1f)] public float stoneMelodyVolume = 0.5f;
        [Range(0f, 1f)] public float endingVolume = 0.35f;
        [Tooltip("Resonate()의 돌 솟는 간격과 맞춤 (OrpheusFlow는 0.35초)")]
        public float stoneNoteStagger = 0.35f;

        AudioSource bed, lyreSource, stoneSource, hintSource;
        readonly Dictionary<AudioSource, float> gains = new Dictionary<AudioSource, float>();
        float nextGainApply;
        readonly List<AudioSource> emitters = new List<AudioSource>();
        readonly List<float> emitterBase = new List<float>();
        bool wasLyre, wasFlooding, wasDrained, endingPlayed;
        float floodTime = -1f, nextHint, duckUntil, ambienceGain = 1f;

        // ── 씬 파일 수정 없이 붙이기 ─────────────────────────────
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
            if (FindFirstObjectByType<OrpheusSoundscape>()) return;
            var f = FindFirstObjectByType<OrpheusFlow>();
            if (!f) return;
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (!prefab) { Debug.LogWarning("[OrpheusSoundscape] Resources/" + ResourcePath + " 프리팹이 없어 소리를 붙이지 못함"); return; }
            var go = Instantiate(prefab);
            go.name = "OrpheusSoundscape";
            go.GetComponent<OrpheusSoundscape>().flow = f;
        }

        // ── 조립 ─────────────────────────────────────────────
        void Start()
        {
            if (!flow) flow = FindFirstObjectByType<OrpheusFlow>();
            if (!flow) { enabled = false; return; }

            SetupFootsteps();
            SetupAmbience();
            // 전체 최종 증폭 (퀘스트 스피커에서 너무 작게 들리는 문제)
            var listener = FindFirstObjectByType<AudioListener>();
            if (listener && !listener.GetComponent<OrpheusMasterGain>()) listener.gameObject.AddComponent<OrpheusMasterGain>();

            Debug.Log("[OrpheusSoundscape] 시작: 앰비언스 지점 " + emitters.Count + "개, 발걸음 클립 " + (footstepClips != null ? footstepClips.Length : 0)
                      + "개, 앰비언스 " + (ambienceClip ? ambienceClip.name + "(" + ambienceClip.loadState + ")" : "없음")
                      + ", 리스너 " + (FindFirstObjectByType<AudioListener>() ? FindFirstObjectByType<AudioListener>().name : "없음")
                      + ", 스페이셜라이저 " + AudioSettings.GetSpatializerPluginName());

            lyreSource = MakeSource("Lyre", transform, 1f, false);
            lyreSource.minDistance = 3f; lyreSource.maxDistance = 30f;
            stoneSource = MakeSource("StoneMelody", transform, 1f, true);
            stoneSource.minDistance = 4f; stoneSource.maxDistance = 30f;
            hintSource = MakeSource("LyreHint", transform, 1f, false);
            hintSource.minDistance = 3f; hintSource.maxDistance = lyreHintRange + 8f;
            StartCoroutine(DiagnoseOutput());
        }

        /// <summary>기기 진단: 처음 30초 동안 5초마다 실제 출력 음량(RMS)과 리스너 상태를 로그로 남김 (adb logcat -s Unity)</summary>
        IEnumerator DiagnoseOutput()
        {
            var buf = new float[512];
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSecondsRealtime(5f);
                AudioListener.GetOutputData(buf, 0);
                float sum = 0f; foreach (var v in buf) sum += v * v;
                int playing = 0;
                foreach (var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) if (a.isPlaying) playing++;
                var cfg = AudioSettings.GetConfiguration();
                Debug.Log("[OrpheusSoundscape] 출력 RMS " + Mathf.Sqrt(sum / buf.Length).ToString("F4") + ", 재생 중 소스 " + playing
                          + ", 리스너 볼륨 " + AudioListener.volume + (AudioListener.pause ? " (일시정지)" : "")
                          + ", 배경 " + (bed ? (bed.isPlaying ? "재생" : "정지") + " vol " + bed.volume.ToString("F2") : "없음")
                          + ", " + cfg.sampleRate + "Hz/" + cfg.speakerMode + "/버퍼 " + cfg.dspBufferSize);
            }
        }

        void SetupFootsteps()
        {
            if (footstepClips == null || footstepClips.Length == 0) return;
            if (flow.player)
            {
                var go = new GameObject("Footsteps_Orpheus");
                go.transform.SetParent(transform, false);
                go.SetActive(false);
                var fs = go.AddComponent<OrpheusFootsteps>();
                fs.player = flow.player;
                fs.clips = footstepClips;
                fs.volume = playerStepVolume;
                fs.spatialBlend = 0.25f; // 내 발: 거의 2D (양쪽 귀에 고르게, 머리 돌려도 흔들리지 않게)
                go.SetActive(true);
            }
            if (eurydiceSteps && flow.eurydice && flow.eurydice.actor)
            {
                var go = new GameObject("Footsteps_Eurydice");
                go.transform.SetParent(transform, false);
                go.SetActive(false);
                var fs = go.AddComponent<OrpheusFootsteps>();
                fs.target = flow.eurydice.actor.transform;
                fs.companion = flow.eurydice;
                // 에우리디케 맨발 발소리(SFX-04)가 있으면 그것을, 없으면 내 발소리를 높여서
                var bare = Resources.Load<AudioClip>("Audio/SFX/Footsteps/SFX_04_Eury_Step");
                float pitch = bare ? 1f : eurydicePitch;
                fs.clips = bare ? new[] { bare } : footstepClips;
                fs.volume = eurydiceStepVolume;
                fs.spatialBlend = 1f; // 그녀의 발소리: 뒤에서 들리는 공간 음향
                fs.spatialGainDb = spatialGainDb;
                fs.minDistance = 2f;
                fs.maxDistance = 16f;
                fs.pitchSlow = 0.98f * pitch;
                fs.pitchFast = 1.08f * pitch;
                fs.strideSlow = 0.45f; fs.strideFast = 0.7f;
                go.SetActive(true);
            }
        }

        void SetupAmbience()
        {
            if (ambienceClip)
            {
                bed = MakeSource("Ambience_Bed", transform, 0f, true);
                bed.clip = ambienceClip;
                bed.volume = bedVolume;
                // 파일 앞 20초는 아주 조용해서 처음엔 안 들리는 것처럼 느껴짐 → 소리가 차오른 구간부터 시작
                bed.time = Mathf.Min(bedStartTime, ambienceClip.length * 0.5f);
                bed.Play();
            }

            var route = flow.route;
            var pts = new List<Vector3>();
            if (flow.hades) pts.Add(flow.hades.position);
            if (route && route.points != null) foreach (var p in route.points) if (p) pts.Add(p.position);
            if (route && route.deadEndBranch != null && route.deadEndBranch.Length > 0)
            {
                var last = route.deadEndBranch[route.deadEndBranch.Length - 1];
                if (last) pts.Add(last.position);
            }
            if (pts.Count == 0) return;

            var root = new GameObject("Ambience_Emitters").transform;
            root.SetParent(transform, false);
            int every = Mathf.Max(1, emitterEvery);
            for (int i = 0; i < pts.Count; i++)
            {
                // 통로 방향의 옆쪽 벽에 좌우 번갈아 배치
                Vector3 here = pts[i];
                Vector3 dir = i + 1 < pts.Count ? pts[i + 1] - here : i > 0 ? here - pts[i - 1] : Vector3.forward;
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, dir.normalized) * ((i % 2 == 0) ? 1f : -1f);

                if (ambienceClip && i % every == 0)
                {
                    var a = MakeSource("Ambience_" + i, root, 1f, true);
                    a.transform.position = here + side * emitterSideOffset + Vector3.up * emitterHeight;
                    a.clip = ambienceClip;
                    a.minDistance = emitterMinDistance;
                    a.maxDistance = emitterMaxDistance;
                    gains[a] = emitterGainDb;
                    a.pitch = Random.Range(emitterPitchRange.x, emitterPitchRange.y);
                    a.volume = emitterVolume;
                    a.time = Random.Range(0f, ambienceClip.length * 0.9f); // 지점마다 다른 구간
                    a.Play();
                    emitters.Add(a);
                    emitterBase.Add(emitterVolume);
                }

                if (reverbZones)
                {
                    float gap = 6f;
                    if (i + 1 < pts.Count) gap = Mathf.Max(gap, Vector3.Distance(here, pts[i + 1]));
                    var z = new GameObject("Reverb_" + i).AddComponent<AudioReverbZone>();
                    z.transform.SetParent(root, false);
                    z.transform.position = here;
                    z.reverbPreset = (i == 0 && flow.hades) ? hadesRoomPreset : reverbPreset;
                    z.minDistance = gap * 0.6f;
                    z.maxDistance = gap * 1.1f;
                }
            }
        }

        AudioSource MakeSource(string name, Transform parent, float spatial, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = loop;
            a.reverbZoneMix = 1f;
            if (spatial > 0.5f)
            {
                // 3D 소리: Meta XR Audio 공간 음향(HRTF) + 플러그인 게인
                OrpheusSpatialAudio.Setup(a, 2f, 25f);
                gains[a] = spatialGainDb;
            }
            else
            {
                a.spatialBlend = spatial;
                a.spatialize = false;
                a.rolloffMode = AudioRolloffMode.Logarithmic;
                a.dopplerLevel = 0f;
            }
            return a;
        }

        // ── 흐름에 맞춰 반응 ─────────────────────────────────────
        void Update()
        {
            if (!flow) return;

            // S2-1: 리라 안내 단음 → 연주
            if (!flow.lyrePlayed && flow.stage == OrpheusFlow.Stage.Passage) LyreHint();
            if (flow.lyrePlayed && !wasLyre) OnLyrePlayed();
            wasLyre = flow.lyrePlayed;

            // S2-3: 물이 차면 resonanceDelay 뒤부터 바위가 선율로 울림
            if (flow.flooding && !wasFlooding) floodTime = Time.time;
            wasFlooding = flow.flooding;
            if (floodTime >= 0f && !flow.drained && !stoneSource.isPlaying && lyreStoneMelody
                && Time.time - floodTime >= flow.resonanceDelay && flow.resonanceStone)
            {
                stoneSource.transform.position = flow.resonanceStone.position;
                stoneSource.clip = lyreStoneMelody;
                stoneSource.volume = stoneMelodyVolume;
                stoneSource.Play();
                OrpheusSpatialAudio.Apply(stoneSource, spatialGainDb);
            }
            if (flow.drained && !wasDrained) StartCoroutine(OnResonate());
            wasDrained = flow.drained;

            // 엔딩
            if (!endingPlayed && lyreEnding && (flow.stage == OrpheusFlow.Stage.Epilogue))
            {
                endingPlayed = true;
                lyreSource.transform.position = flow.player ? flow.player.HeadPosition : transform.position;
                lyreSource.spatialBlend = 0f; lyreSource.spatialize = false; gains.Remove(lyreSource);
                lyreSource.PlayOneShot(lyreEnding, endingVolume);
            }

            UpdateAmbienceGain();
            // 공간 음향 플러그인 게인: 재생으로 플러그인이 붙은 뒤에만 먹으므로 0.5초마다 다시 적용
            if (Time.unscaledTime >= nextGainApply)
            {
                nextGainApply = Time.unscaledTime + 0.5f;
                foreach (var kv in gains) OrpheusSpatialAudio.Apply(kv.Key, kv.Value);
            }
        }

        void LyreHint()
        {
            if (lyreHintInterval <= 0f || lyreNotes == null || lyreNotes.Length == 0 || !flow.lyre || !flow.player) return;
            if (Time.time < nextHint) return;
            if (Vector3.Distance(flow.player.HeadPosition, flow.lyre.position) > lyreHintRange) return;
            nextHint = Time.time + lyreHintInterval;
            var clip = lyreNotes[Random.Range(0, lyreNotes.Length)];
            if (!clip) return;
            hintSource.transform.position = flow.lyre.position;
            hintSource.PlayOneShot(clip, lyreHintVolume);
            OrpheusSpatialAudio.Apply(hintSource, spatialGainDb);
        }

        void OnLyrePlayed()
        {
            if (lyrePerformance)
            {
                // 내가 연주하는 소리: 오른손 위치에서
                Vector3 p = flow.player ? flow.player.RightHandPosition : flow.lyre ? flow.lyre.position : transform.position;
                lyreSource.transform.position = p;
                lyreSource.PlayOneShot(lyrePerformance, lyreVolume);
                OrpheusSpatialAudio.Apply(lyreSource, spatialGainDb);
                duckUntil = Time.time + Mathf.Max(3f, lyrePerformance.length);
            }
        }

        IEnumerator OnResonate()
        {
            // 바위 선율은 계속 울리다 서서히 사라짐
            if (stoneSource.isPlaying) StartCoroutine(FadeOut(stoneSource, 4f));
            // 돌이 하나씩 솟을 때마다 낮은 음부터 한 음씩
            var stones = flow.pathStones;
            if (stones != null && lyreNotes != null && lyreNotes.Length > 0)
            {
                for (int i = 0; i < stones.Length; i++)
                {
                    if (stones[i])
                    {
                        var a = MakeSource("StoneNote_" + i, transform, 1f, false);
                        a.transform.position = stones[i].position;
                        a.minDistance = 3f; a.maxDistance = 25f;
                        var clip = lyreNotes[Mathf.Min(i, lyreNotes.Length - 1)];
                        if (i >= lyreNotes.Length) a.pitch = 2f; // 음이 모자라면 한 옥타브 위 첫 음
                        if (i >= lyreNotes.Length) clip = lyreNotes[0];
                        gains.Remove(a); // 잠깐 쓰고 지우는 소스: 목록 대신 직접 적용
                        if (clip) { a.PlayOneShot(clip, lyreVolume * 0.8f); OrpheusSpatialAudio.Apply(a, spatialGainDb); Destroy(a.gameObject, clip.length / a.pitch + 0.5f); }
                    }
                    yield return new WaitForSeconds(stoneNoteStagger);
                }
            }
        }

        IEnumerator FadeOut(AudioSource a, float seconds)
        {
            float from = a.volume, t = 0f;
            while (t < seconds && a) { t += Time.deltaTime; a.volume = Mathf.Lerp(from, 0f, t / seconds); yield return null; }
            if (a) { a.Stop(); a.volume = from; }
        }

        void UpdateAmbienceGain()
        {
            float target = 1f;
            if (Time.time < duckUntil) target *= 1f - lyreDuck;
            if (OrpheusAudioCues.VoiceActive) target *= 1f - voiceDuck; // 대사가 묻히지 않게
            if (flow.flooding && !flow.drained) target *= floodAmbienceBoost;
            ambienceGain = Mathf.MoveTowards(ambienceGain, target, Time.deltaTime * 0.8f);
            if (bed) bed.volume = bedVolume * ambienceGain;
            for (int i = 0; i < emitters.Count; i++) emitters[i].volume = Mathf.Clamp01(emitterBase[i] * ambienceGain);
        }
    }
}
