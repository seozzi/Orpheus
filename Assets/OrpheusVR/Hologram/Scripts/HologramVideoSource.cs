using UnityEngine;
using UnityEngine.Video;

namespace OrpheusVR.Hologram
{
    /// <summary>
    /// 그린 스크린 3D 애니메이션 영상(서기·걷기·손 내밀기)을 홀로그램 텍스처로 만드는 부품.
    /// VideoPlayer(동작별 1개) → 원본 RenderTexture → 크로마키 Blit(새 프레임일 때만) → 알파·밉 있는 Output.
    /// Output은 EurydiceHologramActor가 PNG 대신 쿼드에 씌움 → 기존 홀로그램 셰이더 효과(림·오라·두께 껍질·디졸브) 그대로.
    /// 동작 선택: 캐릭터 루트가 보는 사람 쪽으로 움직이면 걷기(속도에 맞춰 재생 속도), 멈추면 서기, PlayReach()는 손 내밀기 1회.
    /// 안 보일 때(디졸브 끝)·넘어짐 포즈일 때는 디코딩 정지. Quest 3: H.264 432x1024 24fps, Blit 1회/프레임.
    /// </summary>
    [DefaultExecutionOrder(-20)] // Awake에서 Output을 먼저 만들어 EurydiceHologramActor.Awake(SetPose)가 쓸 수 있게
    public class HologramVideoSource : MonoBehaviour
    {
        public enum Motion { Idle, Walk, Reach, Fall, Fallen, Disappear }

        [Header("영상 (그린 스크린, H.264)")]
        public VideoClip idle;
        public VideoClip walk;
        public VideoClip reach;
        [Tooltip("넘어지기 (1회). 끝나면 마지막 프레임에 멈추거나, fallen이 있으면 그 반복으로")]
        public VideoClip fall;
        [Tooltip("주저앉아 있기 (반복, 선택)")]
        public VideoClip fallen;
        [Tooltip("뒤돌아봐서 잃는 순간: 놀라 가슴에 손을 얹음 (1회). 사라짐은 액터 디졸브")]
        public VideoClip disappear;
        [Tooltip("Hidden/OrpheusVR/Hologram Chroma Key 머티리얼")]
        public Material keyMaterial;
        [Tooltip("영상 프레임 높이 중 캐릭터가 차지하는 비율 (영상 변환 시 95%)")]
        public float characterFill = 0.95f;

        [Header("동작 전환")]
        [Tooltip("이 속도(m/s) 이상이면 걷기")] public float walkThreshold = 0.25f;
        [Tooltip("걷기 영상 1배속에 해당하는 이동 속도 (m/s)")] public float walkNominalSpeed = 1.1f;
        [Tooltip("보는 사람 쪽으로 다가오는 정도 (cos). 이보다 옆·뒤로 움직이면 서서 미끄러지듯")]
        public float approachDot = 0.2f;
        public float crossfadeSeconds = 0.3f;
        [Tooltip("보는 사람 (비우면 시작 시 Camera.main)")] public Transform viewer;

        /// <summary>지금 동작의 키 결과. 넘어지기처럼 가로로 넓은 영상은 별도 크기 RT (캐릭터 높이 비율은 같음)</summary>
        public RenderTexture Output => outFor[(int)Current] ? outFor[(int)Current] : main;
        public float Aspect { get { var o = Output; return o ? (float)o.width / o.height : 432f / 1024f; } }
        public bool HasDisappear => disappear;
        public float DisappearSeconds => disappear ? (float)disappear.length : 0f;
        public Motion Current { get; private set; } = Motion.Idle;
        /// <summary>false면 액터가 디코딩을 멈추라고 한 상태 (안 보임·넘어짐)</summary>
        public bool Active { get; private set; }
        /// <summary>넘어지기 영상이 있으면 넘어짐 포즈도 PNG 대신 영상으로</summary>
        public bool HasFall => fall;
        bool Down => Current == Motion.Fall || Current == Motion.Fallen;

        static readonly int BlendTexId = Shader.PropertyToID("_BlendTex"), BlendId = Shader.PropertyToID("_Blend");

        const int Count = 6;
        VideoPlayer[] players = new VideoPlayer[Count];
        RenderTexture[] raw = new RenderTexture[Count];
        RenderTexture[] outFor = new RenderTexture[Count];
        RenderTexture main, alt;
        bool fallDone;
        int from = -1;          // 섞이는 중 이전 동작
        float blend = 1f;       // 0→1: from → Current
        long lastFrameA = -1, lastFrameB = -1;
        Vector3 lastPos;
        float speed, reachUntil;
        bool dirty;

        void Awake()
        {
            int w = idle ? (int)idle.width : 432, h = idle ? (int)idle.height : 1024;
            main = MakeOut(w, h, name + " video");
            VideoClip[] clips = { idle, walk, reach, fall, fallen, disappear };
            for (int i = 0; i < Count; i++)
            {
                if (!clips[i]) continue;
                raw[i] = new RenderTexture((int)clips[i].width, (int)clips[i].height, 0, RenderTextureFormat.ARGB32) { name = clips[i].name + " raw" };
                raw[i].Create();
                int cw = (int)clips[i].width, ch = (int)clips[i].height;
                if (cw == w && ch == h) outFor[i] = main;
                else { if (!alt || alt.width != cw || alt.height != ch) alt = MakeOut(cw, ch, name + " video wide"); outFor[i] = alt; }
                var go = new GameObject("Video " + (Motion)i);
                go.transform.SetParent(transform, false);
                var vp = go.AddComponent<VideoPlayer>();
                vp.playOnAwake = false;
                vp.source = VideoSource.VideoClip;
                vp.clip = clips[i];
                vp.renderMode = VideoRenderMode.RenderTexture;
                vp.targetTexture = raw[i];
                vp.audioOutputMode = VideoAudioOutputMode.None;
                vp.isLooping = i != (int)Motion.Reach && i != (int)Motion.Fall && i != (int)Motion.Disappear;
                vp.skipOnDrop = true;
                vp.waitForFirstFrame = true;
                vp.Prepare();
                players[i] = vp;
            }
            // 키 셰이더 임계값은 감마 기준: sRGB RT(Linear 색공간)면 셰이더가 감마로 바꿔 키잉
            if (keyMaterial) keyMaterial.SetFloat("_LinearIO", main.sRGB ? 1f : 0f);
            lastPos = transform.position;
            if (!viewer && Camera.main) viewer = Camera.main.transform;
        }

        void OnDestroy()
        {
            if (main) { main.Release(); Destroy(main); }
            if (alt) { alt.Release(); Destroy(alt); }
            foreach (var r in raw) if (r) { r.Release(); Destroy(r); }
        }

        static RenderTexture MakeOut(int w, int h, string n)
        {
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { useMipMap = true, autoGenerateMips = true, name = n, wrapMode = TextureWrapMode.Clamp };
            rt.Create();
            Clear(rt);
            return rt;
        }

        static void Clear(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, new Color(0, 0, 0, 0));
            RenderTexture.active = prev;
        }

        /// <summary>액터가 호출: 보일 때만 디코딩</summary>
        public void SetActive(bool on)
        {
            if (Active == on) return;
            Active = on;
            if (!on) { foreach (var vp in players) if (vp && vp.isPlaying) vp.Pause(); }
            else
            {
                if (Current == Motion.Disappear) Current = Motion.Idle; // 사라진 뒤 다시 나타나면 서기부터
                from = -1; blend = 1f;
                Play(Current, !(Current == Motion.Fall && fallDone) && Current != Motion.Fallen);
            }
        }

        void PauseAll() { foreach (var vp in players) if (vp && vp.isPlaying) vp.Pause(); }

        /// <summary>손 내밀기 1회 재생 후 서기로</summary>
        public void PlayReach()
        {
            if (!players[(int)Motion.Reach]) return;
            reachUntil = Time.time + (float)reach.length - 0.1f;
            SwitchTo(Motion.Reach, restart: true);
        }

        /// <summary>넘어지기 1회 → (있으면) 주저앉아 있기 반복. 다시 서기 전까지 유지</summary>
        public void PlayFall()
        {
            if (!players[(int)Motion.Fall]) return;
            fallDone = false;
            PauseAll();
            from = -1; blend = 1f; // 넘어지는 순간은 섞지 않고 바로
            Current = Motion.Fall;
            if (Active) Play(Motion.Fall, true);
        }

        /// <summary>잃는 순간 1회 (놀라 가슴에 손). 끝나면 호출 쪽이 디졸브로 마무리</summary>
        public void PlayDisappear()
        {
            if (!players[(int)Motion.Disappear]) return;
            PauseAll();
            from = -1; blend = 1f;
            Current = Motion.Disappear;
            if (Active) Play(Motion.Disappear, true);
        }

        /// <summary>넘어짐에서 서기로 (일어나기 영상이 생기면 여기서 재생)</summary>
        public void StandUp()
        {
            if (!Down) return;
            PauseAll();
            from = -1; blend = 1f; fallDone = false;
            Current = Motion.Idle;
            if (Active) Play(Motion.Idle, true);
        }

        void SwitchTo(Motion m, bool restart = false)
        {
            if (m == Current && !restart) return;
            if (!players[(int)m]) m = Motion.Idle;
            if (Active && m != Current) { from = (int)Current; blend = 0f; }
            Current = m;
            if (Active) Play(m, restart);
        }

        void Play(Motion m, bool restart)
        {
            var vp = players[(int)m];
            if (!vp) return;
            if (restart) vp.frame = 0;
            if (!vp.isPlaying) vp.Play();
            dirty = true;
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            // 루트 이동 속도 (동행·다가오기 코드가 SetFeet으로 옮김)
            Vector3 p = transform.position, v = (p - lastPos) / dt;
            if ((p - lastPos).sqrMagnitude > 0.25f) v = Vector3.zero; // 순간이동(StandAt 등)은 걷기로 치지 않음
            lastPos = p;
            v.y = 0f;
            speed = Mathf.Lerp(speed, v.magnitude, 1f - Mathf.Exp(-8f * dt));
            if (!Active) return;

            // 동작 선택
            if (Down)
            {
                var fv = players[(int)Motion.Fall];
                if (Current == Motion.Fall && !fallDone && fv && fv.frame >= 0 && !fv.isPlaying && fv.frame >= (long)fv.frameCount - 2)
                {
                    fallDone = true; // 마지막 프레임 유지
                    if (players[(int)Motion.Fallen]) SwitchTo(Motion.Fallen);
                }
            }
            else if (Current == Motion.Disappear) { } // 끝까지 재생 후 마지막(투명) 프레임 유지
            else if (Current == Motion.Reach)
            {
                if (Time.time >= reachUntil) SwitchTo(Motion.Idle);
            }
            else
            {
                bool approaching = false;
                if (viewer && v.sqrMagnitude > 1e-4f)
                {
                    Vector3 toViewer = viewer.position - p; toViewer.y = 0f;
                    approaching = Vector3.Dot(v.normalized, toViewer.normalized) > approachDot;
                }
                float th = Current == Motion.Walk ? walkThreshold * 0.6f : walkThreshold; // 히스테리시스
                SwitchTo(speed > th && approaching ? Motion.Walk : Motion.Idle);
            }
            var walkVp = players[(int)Motion.Walk];
            if (walkVp && Current == Motion.Walk) walkVp.playbackSpeed = Mathf.Clamp(speed / walkNominalSpeed, 0.6f, 1.5f);

            // 섞기 진행, 끝나면 이전 영상 정지
            if (from >= 0)
            {
                blend = Mathf.MoveTowards(blend, 1f, dt / Mathf.Max(crossfadeSeconds, 0.01f));
                dirty = true;
                if (blend >= 1f) { if (players[from] && players[from].isPlaying) players[from].Pause(); from = -1; }
            }

            // 새 프레임이 있을 때만 키 Blit
            var a = players[(int)Current];
            if (a && a.frame != lastFrameA) { lastFrameA = a.frame; dirty = true; }
            var b = from >= 0 ? players[from] : null;
            if (b && b.frame != lastFrameB) { lastFrameB = b.frame; dirty = true; }
            if (!dirty || !keyMaterial || !a || a.frame < 0) return;
            dirty = false;
            Texture cur = raw[(int)Current];
            if (b && b.frame >= 0 && outFor[from] == Output)
            {
                keyMaterial.SetTexture(BlendTexId, cur);
                keyMaterial.SetFloat(BlendId, blend);
                Graphics.Blit(raw[from], Output, keyMaterial);
            }
            else
            {
                keyMaterial.SetFloat(BlendId, 0f);
                Graphics.Blit(cur, Output, keyMaterial);
            }
        }
    }
}
