using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 이동 속도에 맞춰 발걸음 소리를 냄. 오르페우스(OrpheusPlayer)나 에우리디케처럼 움직이는 대상 하나를 따라감.
    /// - 속도: 대상의 실제 수평 이동량(팔 흔들기·스틱·실제 걷기 모두 포함)으로 계산.
    /// - 빠를수록 걸음 간격이 짧아지고(보폭/속도), 피치·볼륨이 조금 올라감.
    /// - 멈추면 다음 걸음이 나오지 않고, 울리던 소리도 짧게 페이드아웃.
    /// 발걸음 파일 하나에 여러 걸음이 녹음돼 있으면 소리 시작점(onset)을 자동으로 찾아 한 걸음씩 잘라 씀.
    /// </summary>
    public class OrpheusFootsteps : MonoBehaviour
    {
        [Header("대상 (둘 중 하나)")]
        public OrpheusPlayer player;
        [Tooltip("player가 비어 있을 때 따라갈 대상 (예: 에우리디케 홀로그램)")]
        public Transform target;
        [Tooltip("에우리디케용: 따라오는 중이거나 보일 때만 소리")]
        public EurydiceCompanion companion;

        [Header("소리")]
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("0 = 2D(내 발), 1 = 완전 3D")]
        [Range(0f, 1f)] public float spatialBlend = 1f;
        [Tooltip("spatialBlend가 0.5보다 크면 Meta XR Audio 공간 음향 사용. 그때 더하는 게인 (dB)")]
        public float spatialGainDb = 9f;
        public float minDistance = 1.2f;
        public float maxDistance = 14f;
        [Tooltip("소리 내는 위치를 대상 발에서 이만큼 올림 (m)")]
        public float heightOffset = 0.05f;

        [Header("속도 → 걸음")]
        [Tooltip("이보다 느리면 멈춘 것으로 봄 (m/s)")]
        public float stopSpeed = 0.2f;
        [Tooltip("이 속도에서 피치·볼륨이 최대 (m/s)")]
        public float fastSpeed = 2.0f;
        [Tooltip("느릴 때 / 빠를 때 보폭 (m)")]
        public float strideSlow = 0.55f, strideFast = 0.85f;
        public float minInterval = 0.28f, maxInterval = 0.95f;
        public float pitchSlow = 0.9f, pitchFast = 1.12f;
        [Range(0f, 0.2f)] public float pitchJitter = 0.04f;
        [Range(0f, 1f)] public float volumeSlow = 0.7f;
        [Tooltip("멈췄을 때 울리던 소리를 끄는 시간 (초)")]
        public float stopFade = 0.12f;
        [Tooltip("속도 변화를 부드럽게 (클수록 즉각)")]
        public float speedSmoothing = 8f;

        [Header("한 파일 안의 여러 걸음 자르기")]
        public bool autoSlice = true;
        [Tooltip("이보다 긴 클립만 자름 (초)")]
        public float sliceMinClipLength = 0.8f;
        [Tooltip("자른 한 걸음의 최대 길이 (초)")]
        public float sliceMaxStepLength = 0.6f;

        [Header("상태 (읽기 전용)")]
        public float speed;
        public bool moving;

        AudioSource[] voices;
        int nextVoice, lastStep = -1;
        Vector3 lastPos;
        bool primed;
        float distSinceStep, fadeT;
        readonly List<Step> steps = new List<Step>();

        struct Step { public AudioClip clip; public float start, length; }

        void Awake()
        {
            voices = new AudioSource[3];
            for (int i = 0; i < voices.Length; i++)
            {
                var a = gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.loop = false;
                a.spatialBlend = spatialBlend;
                a.spatialize = spatialBlend > 0.5f; // 3D면 Meta XR Audio 공간 음향 (게인은 PlayStep에서)
                a.rolloffMode = AudioRolloffMode.Logarithmic;
                a.minDistance = minDistance;
                a.maxDistance = maxDistance;
                a.dopplerLevel = 0f;
                a.reverbZoneMix = 1f;
                voices[i] = a;
            }
            BuildSteps();
        }

        Vector3 TrackedFeet => player ? player.FeetPosition : target ? target.position : transform.position;

        bool Audible => !companion || companion.Following || companion.Visible;

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 1e-5f) return;
            Vector3 p = TrackedFeet;
            transform.position = p + Vector3.up * heightOffset;
            if (!primed) { lastPos = p; primed = true; return; }

            Vector3 d = p - lastPos; d.y = 0f;
            lastPos = p;
            float dist = d.magnitude;
            if (dist > 1.5f) dist = 0f; // 순간이동은 걸음 아님
            float raw = dist / dt;
            speed = Mathf.Lerp(speed, raw, 1f - Mathf.Exp(-speedSmoothing * dt));

            bool nowMoving = speed > stopSpeed && Audible;
            if (!nowMoving)
            {
                if (moving) fadeT = stopFade; // 막 멈춤
                moving = false;
                distSinceStep = 0f;
                FadeOutVoices(dt);
                return;
            }
            if (!moving)
            {
                moving = true;
                // 출발 직후 곧바로 첫 걸음
                distSinceStep = Stride() * 0.75f;
            }
            distSinceStep += dist;

            float interval = Mathf.Clamp(Stride() / Mathf.Max(speed, 0.01f), minInterval, maxInterval);
            float strideByTime = interval * speed; // 간격 제한을 반영한 실제 보폭
            if (distSinceStep >= strideByTime)
            {
                distSinceStep = 0f;
                PlayStep();
            }
        }

        float Speed01 => Mathf.InverseLerp(stopSpeed, fastSpeed, speed);
        float Stride() => Mathf.Lerp(strideSlow, strideFast, Speed01);

        void PlayStep()
        {
            if (steps.Count == 0) return;
            int i = steps.Count == 1 ? 0 : Random.Range(0, steps.Count);
            if (steps.Count > 1 && i == lastStep) i = (i + 1) % steps.Count;
            lastStep = i;
            var s = steps[i];

            var a = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            a.Stop();
            a.clip = s.clip;
            a.pitch = Mathf.Lerp(pitchSlow, pitchFast, Speed01) * (1f + Random.Range(-pitchJitter, pitchJitter));
            a.volume = volume * Mathf.Lerp(volumeSlow, 1f, Speed01);
            a.time = Mathf.Clamp(s.start, 0f, s.clip.length - 0.01f);
            double now = AudioSettings.dspTime;
            a.PlayScheduled(now);
            if (s.length > 0f) a.SetScheduledEndTime(now + s.length / Mathf.Max(a.pitch, 0.1f));
            OrpheusSpatialAudio.Apply(a, spatialGainDb);
        }

        void FadeOutVoices(float dt)
        {
            if (fadeT <= 0f) return;
            fadeT -= dt;
            float k = Mathf.Clamp01(fadeT / Mathf.Max(stopFade, 0.01f));
            foreach (var a in voices)
            {
                if (!a.isPlaying) continue;
                if (fadeT <= 0f) a.Stop();
                else a.volume *= k;
            }
        }

        /// <summary>클립 목록 → 한 걸음 단위 목록. 긴 클립은 소리 시작점으로 자름</summary>
        public void BuildSteps()
        {
            steps.Clear();
            if (clips == null) return;
            foreach (var c in clips)
            {
                if (!c) continue;
                if (autoSlice && c.length >= sliceMinClipLength && TrySlice(c)) continue;
                steps.Add(new Step { clip = c, start = 0f, length = 0f });
            }
        }

        // 자른 결과(걸음 시작·끝 초)는 클립마다 한 번만 계산해 둠.
        // 물에 들어갈 때마다 52초짜리 파일 전체를 다시 읽어 프레임이 끊기던 것 방지.
        static readonly Dictionary<AudioClip, Vector2[]> sliceCache = new Dictionary<AudioClip, Vector2[]>();

        /// <summary>미리 잘라 둠 (게임 시작 직후 등 한가한 때 호출)</summary>
        public static void PrewarmSlices(AudioClip c) { if (c) Slices(c); }

        bool TrySlice(AudioClip c)
        {
            var cuts = Slices(c);
            if (cuts == null) return false;
            foreach (var v in cuts)
                steps.Add(new Step { clip = c, start = v.x, length = Mathf.Min(v.y, sliceMaxStepLength) });
            return true;
        }

        static Vector2[] Slices(AudioClip c)
        {
            if (sliceCache.TryGetValue(c, out var hit)) return hit;
            // 클립 Load Type이 Decompress On Load여야 GetData가 됨 (임포트 설정에서 맞춤)
            if (c.loadType != AudioClipLoadType.DecompressOnLoad) return null;
            if (c.loadState != AudioDataLoadState.Loaded && !c.LoadAudioData()) return null;
            if (c.loadState != AudioDataLoadState.Loaded) return null; // 아직 읽는 중이면 다음에 (캐시 안 함)
            var cuts = ComputeSlices(c);
            sliceCache[c] = cuts;
            return cuts;
        }

        static Vector2[] ComputeSlices(AudioClip c)
        {
            int ch = Mathf.Max(1, c.channels), n = c.samples;
            // 10ms 창 RMS 엔벨로프. 1초씩 나눠 읽어 큰 배열을 만들지 않음 (GC 끊김 방지)
            int win = Mathf.Max(1, c.frequency / 100);
            int frames = n / win;
            if (frames < 8) return null;
            var env = new float[frames];
            float peak = 0f;
            const int framesPerChunk = 100;
            var buf = new float[win * ch * framesPerChunk];
            for (int f0 = 0; f0 < frames; f0 += framesPerChunk)
            {
                int count = Mathf.Min(framesPerChunk, frames - f0);
                if (count < framesPerChunk) buf = new float[win * ch * count];
                if (!c.GetData(buf, f0 * win)) return null;
                for (int i = 0; i < count; i++)
                {
                    double sum = 0;
                    int s0 = i * win * ch, s1 = s0 + win * ch;
                    for (int k = s0; k < s1; k++) sum += buf[k] * buf[k];
                    float e = Mathf.Sqrt((float)(sum / (win * ch)));
                    env[f0 + i] = e;
                    if (e > peak) peak = e;
                }
            }
            if (peak <= 1e-4f) return null;

            // 문턱을 넘어 올라가는 지점 = 걸음 시작. 걸음 사이 최소 0.18초
            float on = peak * 0.25f, off = peak * 0.08f;
            var onsets = new List<int>();
            bool inside = false; int lastOn = -1000;
            for (int f = 0; f < frames; f++)
            {
                if (!inside && env[f] >= on && f - lastOn >= 18) { onsets.Add(Mathf.Max(0, f - 2)); lastOn = f; inside = true; }
                else if (inside && env[f] < off) inside = false;
            }
            if (onsets.Count < 2) return null;

            float frameSec = (float)win / c.frequency;
            var cuts = new Vector2[onsets.Count];
            for (int i = 0; i < onsets.Count; i++)
            {
                float start = onsets[i] * frameSec;
                float end = i + 1 < onsets.Count ? onsets[i + 1] * frameSec : c.length;
                cuts[i] = new Vector2(start, end - start);
            }
            return cuts;
        }

        void OnDisable()
        {
            if (voices == null) return;
            foreach (var a in voices) if (a) a.Stop();
        }
    }
}
