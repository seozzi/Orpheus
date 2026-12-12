using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OrpheusVR
{
    /// <summary>
    /// 새 엔딩 (2026-12-01). 동굴 출구 너머는 흰빛뿐 → 다 나오면 흰빛으로 덮였다가 고대 그리스 집 침실에서 눈을 뜸.
    /// 데려왔으면 옆 침대에 에우리디케가 잠들어 있고, 못 데려왔으면 비어 있음.
    /// 벽의 부조판에 지나온 길·시간·(실패 시) 그녀를 놓친 곳이 새겨짐 → 허공에 엔딩 문구 → 검게 페이드 → 크레딧.
    ///
    /// 동굴 씬(Orpheus_VR_Main)을 고치지 않도록 실행 시 스스로 붙음(OrpheusFlow가 있는 씬에서만).
    /// OrpheusFlow는 출구에서 TakeOver, '함께 머물기' 결말 끝에서 RollCreditsOnly만 부름.
    /// </summary>
    public class OrpheusEnding : MonoBehaviour
    {
        public const string HomeScene = "Orpheus_Ending_Home";
        public const string HomeScenePath = "Assets/OrpheusVR/Scenes/Orpheus_Ending_Home.unity";

        public static OrpheusEnding Instance { get; private set; }

        [Header("출구의 흰빛")]
        [Tooltip("출구 몇 m 전부터 흰빛이 눈부시게 차오르는지 (station 기준)")]
        public float glareDistance = 7f;
        [Range(0f, 1f)] public float glareMax = 0.5f;
        public float whiteOutSeconds = 0.7f;
        [Tooltip("흰빛 장벽 위치: 출구 조명에서 통로 방향으로 몇 m (동굴 입구 안쪽에 걸리도록)")]
        public float barrierAhead = 0.5f;
        [Tooltip("장벽 몇 m 앞에서 흰빛 전환을 시작하는지")]
        public float triggerDistance = 2.5f;

        [Header("전환 음악")]
        [Tooltip("Resources/Ending/ending_transition_music (직접 합성한 패드 + 리라 아르페지오)")]
        public AudioClip transitionMusic;
        [Range(0f, 1f)] public float musicVolume = 0.75f;
        public float musicFadeIn = 3f;
        public float musicFadeOut = 6f;
        public float wakeSeconds = 4f;

        [Header("침실")]
        [Tooltip("침실에 들어오고 엔딩 문구까지 최소/최대 시간 (초). 부조판을 4초 바라보면 최소 시간 뒤에 문구가 뜸")]
        public float lineMinDelay = 9f;
        public float lineMaxDelay = 20f;
        public float tabletGazeSeconds = 2f;
        public float lineHoldSeconds = 7f;
        public float blackOutSeconds = 3f;

        [Header("문구")]
        public string broughtLine = "너는 에우리디케를 지상으로 데려왔다.";
        public string notBroughtLine = "너는 에우리디케를 지상으로 데려오지 못했다.";
        public string stayedLine = "너는 그녀와 함께 지하 세계에 남았다.";
        [Header("창 엔딩: 뒤에서 부르는 에우리디케")]
        [Tooltip("눈을 뜨고 몇 초 뒤에 '오르페우스, 뒤를 돌아봐!'")]
        public float returnCallDelay = 4f;
        [Tooltip("이 각도 안으로 그녀 쪽을 보면 돌아본 것으로 봄")]
        public float turnAroundAngle = 50f;
        [Tooltip("돌아보지 않아도 이 시간이 지나면 '나 돌아왔어!'")]
        public float turnAroundTimeout = 8f;
        [Tooltip("'나 돌아왔어!' 뒤 엔딩 문구까지 최소 시간 (초)")]
        public float lineAfterWelcome = 4f;
        [Tooltip("(예전 침대 엔딩) 잠든 그녀가 작게 부르는 말 (비우면 없음)")]
        public string sleepyMurmur = "……오르페우스?";

        [Header("크레딧")]
        [Tooltip("크레딧이 올라가는 속도 (m/s). 길이에 맞춰 시간이 정해지고, 끝 블록이 눈높이에 오면 잠시 멈춤")]
        public float creditsSpeed = 0.2f;
        public float creditsHoldSeconds = 5f;
        [TextArea(8, 40)]
        [Tooltip("수업 공통 표기: 맨 처음 Immersive Media Artists + 조원(영문 & 한글) / 중간 자유 / 맨 끝 학과·과목·교수·기술감독")]
        public string credits =
            // (맨처음)
            "<size=88>Immersive Media Artists</size>\n\n" +
            "<size=58>3D & Sound Assets</size>\n" +
            "Juhyeon Choi  최주현\n\n" +
            "<size=58>Team Lead · Development</size>\n" +
            "Jihee Seo  서지희\n\n" +
            "<size=58>Video · Scene Setup · Art Director</size>\n" +
            "Sangjoon Lee  이상준\n\n" +
            "<size=58>Story & Narrative Design</size>\n" +
            "Seohyun Lee  이서현\n\n\n\n" +
            // (중간) 자유롭게
            "<size=80>사랑으로 그린 망설임</size>\n" +
            "<size=58>A Path Drawn with Love</size>\n\n" +
            "가상현실입문 5조 공공인자\n\n\n" +
            "<size=58>Ending room textures · props · window view</size>\n" +
            "Poly Haven (CC0)\n\n" +
            "<size=58>Made with</size>\n" +
            "Unity · Meta XR SDK\n\n\n\n" +
            // (맨끝)
            "서울대학교 연합전공 정보문화학\n" +
            "2026-2 가상현실입문\n\n" +
            "<size=58>Program Director / Supervising Professor</size>\n" +
            "Sunju Park  박선주\n\n" +
            "<size=58>Technical Director (VR Template & Build)</size>\n" +
            "Seonghyeon Kim  김성현";

        OrpheusFlow flow;
        EndingVeil veil;
        bool running, lostCaptured, leftCaptured;
        Vector3 lostAt; float lostTime;
        OrpheusFlow.Stage prevStage;
        Material portalMat;
        float triggerStation = -1f;
        AudioSource music;
        Coroutine musicFade;
        readonly List<GameObject> hiddenRoots = new List<GameObject>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var f = FindAnyObjectByType<OrpheusFlow>();
            if (!f) return;
            var go = new GameObject("ORPHEUS - Ending (runtime)");
            var e = go.AddComponent<OrpheusEnding>();
            e.flow = f;
        }

        void Awake() { Instance = this; }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (portalMat) Destroy(portalMat);
        }

        void Start()
        {
            if (!flow) flow = FindAnyObjectByType<OrpheusFlow>();
            if (flow && flow.player && flow.player.head) veil = EndingVeil.Create(flow.player.head);
            WhitenExit();
        }

        void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && !running)
            {
                if (kb.f9Key.wasPressedThisFrame) { DebugRun(true); return; }
                if (kb.f10Key.wasPressedThisFrame) { DebugRun(false); return; }
            }
#endif
            if (!flow || running) return;

            // 뒤돌아봐서 그녀를 잃은 순간의 자리와 시각
            if (!lostCaptured && flow.lost && !flow.stayed)
            {
                lostCaptured = true;
                lostAt = flow.player.FeetPosition;
                lostTime = Time.time;
            }
            // 선택 지점에서 '홀로 나가기'를 고른 순간 (쓰러진 그녀를 두고 떠남)
            if (!leftCaptured && !flow.lost && !flow.choseWait && prevStage == OrpheusFlow.Stage.Choice && flow.stage == OrpheusFlow.Stage.ExitWalk)
            {
                leftCaptured = true;
                lostAt = flow.eurydiceFall ? flow.eurydiceFall.position : flow.player.FeetPosition;
                lostTime = Time.time;
            }
            prevStage = flow.stage;

            // 출구가 가까워질수록 흰빛이 눈부시게 차오르고 음악이 시작됨. 장벽 바로 앞에서 흰빛 전환
            bool walking = flow.stage != OrpheusFlow.Stage.Epilogue && flow.stage != OrpheusFlow.Stage.Finished && flow.stage != OrpheusFlow.Stage.Waiting && flow.stage != OrpheusFlow.Stage.Intro;
            if (flow.route && walking)
            {
                float trigger = triggerStation > 0f ? triggerStation : flow.route.exitStart;
                float k = Mathf.InverseLerp(trigger - glareDistance, trigger, flow.station);
                if (veil)
                {
                    float a = glareMax * k * k;
                    if (Mathf.Abs(a - veil.Alpha) > 0.003f) veil.Set(Color.white, a);
                }
                if (k > 0f) StartMusic();
                // 선택을 마치고 하데스 대사가 끝난 뒤에만 (ExitOpen). 그 전에는 출구 앞에 서 있어도 엔딩으로 넘어가지 않음
                if (flow.ExitOpen && flow.station >= trigger && flow.judge && !flow.stayed)
                {
                    flow.stage = OrpheusFlow.Stage.Epilogue; // 동굴 에필로그 대신 새 엔딩
                    flow.judge.armed = false;
                    TakeOver(flow);
                }
            }
        }

        // ── OrpheusFlow가 부르는 곳 ─────────────────────────
        /// <summary>출구에 닿았을 때. 새 엔딩을 맡으면 true (기존 동굴 에필로그는 건너뜀)</summary>
        public static bool TakeOver(OrpheusFlow f)
        {
            if (!Instance) return false;
            if (Instance.running) return true; // 이미 흰빛 전환 중 (장벽 앞에서 먼저 시작됨)
            Instance.flow = f;
            Instance.running = true;
            Instance.StartCoroutine(Instance.HomeRoutine());
            return true;
        }

        /// <summary>
        /// 개발용 (에디터 Play / 데스크톱 미리보기): 동굴을 걷지 않고 바로 엔딩 침실 확인.
        /// 귀환 경로를 따라 걸은 가짜 기록을 만들어 씀. 키보드 F9 = 데려온 엔딩, F10 = 놓친 엔딩
        /// </summary>
        public static void DebugRun(bool brought)
        {
            if (!Instance || Instance.running || !Instance.flow) return;
            var f = Instance.flow;
            f.StopAllCoroutines(); // 하데스의 방 진행 중이어도 멈춤
            if (f.judge) f.judge.armed = false;
            var r = new JourneyRecord { outcome = brought ? JourneyRecord.Outcome.Brought : JourneyRecord.Outcome.LostByLooking };
            if (f.route && f.route.IsValid)
            {
                var pts = f.route.points;
                r.route = new Vector3[pts.Length];
                for (int i = 0; i < pts.Length; i++) r.route[i] = pts[i].position;
                var br = f.route.deadEndBranch; // 갈림길(막다른 왼쪽 길)도 실제 기록처럼 넣음
                if (br != null && br.Length > 0)
                {
                    var list = new List<Vector3>();
                    foreach (var b in br) if (b) list.Add(b.position);
                    r.deadEnd = list.ToArray();
                }
                float t = 0f;
                for (int i = 1; i < pts.Length; i++)
                {
                    Vector3 a = pts[i - 1].position, b = pts[i].position;
                    int n = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(a, b) / 0.5f));
                    for (int k = 0; k < n; k++)
                    {
                        Vector3 p = Vector3.Lerp(a, b, k / (float)n) + Vector3.right * Mathf.Sin(t * 0.7f) * 0.4f;
                        r.points.Add(p); r.times.Add(t); t += 0.45f;
                    }
                }
                r.totalSeconds = t;
                string[] labels = { "구간 1", "구간 2", "구간 3", "선택" };
                for (int i = 0; i < labels.Length; i++)
                {
                    int idx = r.points.Count * (i + 1) / 5;
                    int end = r.points.Count * (i + 2) / 5 - 1;
                    r.sections.Add(new TrajectoryRecorder.Section { label = labels[i], start = r.times[idx], end = r.times[end], at = r.points[idx] });
                }
                r.stops.Add(new TrajectoryRecorder.Stop { position = r.points[r.points.Count / 3], seconds = 4.2f, lookedBack = true });
                r.stops.Add(new TrajectoryRecorder.Stop { position = r.points[r.points.Count * 2 / 3], seconds = 6.5f, lookedBack = false });
                if (!brought)
                {
                    int li = r.points.Count * 11 / 20;
                    r.hasLostMark = true; r.lostAt = r.points[li]; r.lostSeconds = r.times[li]; r.lostPointIndex = li;
                }
            }
            Instance.running = true;
            Instance.StartCoroutine(Instance.HomeRoutine(r));
        }

        /// <summary>'뒤돌아보고 함께 머물기' 결말: 동굴에서 끝나고 화면이 검어진 뒤 크레딧만</summary>
        public static void RollCreditsOnly(OrpheusFlow f)
        {
            if (!Instance || Instance.running) return;
            Instance.flow = f;
            Instance.running = true;
            Instance.StartCoroutine(Instance.StayCreditsRoutine());
        }

        // ── 흐름 ───────────────────────────────────────────
        IEnumerator HomeRoutine(JourneyRecord preset = null)
        {
            var player = flow.player;
            var record = preset ?? Capture();
            player.locomotionEnabled = false;
            if (flow.subtitle) flow.subtitle.Clear();
            StartMusic();
            if (veil) yield return veil.FadeTo(Color.white, 1f, whiteOutSeconds);
            if (flow.eurydice) flow.eurydice.Hide(0f);

            // 흰빛 속에서 침실 씬을 겹쳐 불러옴
            AsyncOperation op = LoadHome();
            if (op != null) while (!op.isDone) yield return null;
            yield return null;
            var home = EndingHome.Current;
            if (!home)
            {
                Debug.LogWarning("[OrpheusEnding] 엔딩 침실 씬을 불러오지 못했습니다. 빌드 목록에 " + HomeScenePath + " 를 추가했는지 확인하세요. 흰빛에서 문구와 크레딧만 보여 줍니다.");
                yield return new WaitForSeconds(2f);
                yield return LineAndCredits(record.Brought ? broughtLine : notBroughtLine, null);
                yield break;
            }

            var homeScene = home.gameObject.scene;
            SceneManager.SetActiveScene(homeScene); // 조명·안개·주변광을 침실 것으로
            HideCave(homeScene);
            home.Prepare(record);
            foreach (var w in FindObjectsByType<WalkTutorial>(FindObjectsSortMode.None)) w.gameObject.SetActive(false); // 걷기 안내창이 남아 있으면 닫음
            player.TeleportTo(home.WakeSpawn, home.WakeLookAt);
            // 성공 + 창 엔딩: 뒤에 에우리디케가 서 있음 (흰빛이 걷히기 전에 미리 세워 둠)
            EndingEurydiceReturn returned = null;
            if (record.Brought && home.wakeAtWindow)
                returned = EndingEurydiceReturn.Create(home.transform, home.ReturnSpot, home.WakeSpawn.position, home.EurydiceMaterial);
            if (returned && returned.HasVideo) StartCoroutine(returned.Appear(0.3f));
            flow.stage = OrpheusFlow.Stage.Epilogue;
            yield return new WaitForSeconds(0.6f);

            // 눈을 뜸: 흰빛이 천천히 걷힘
            // 침실에서는 팔 흔들기 걷기 끔 (동굴 귀환 구간 전용). 실제로 걷거나 스틱으로만 이동
            player.armSwingEnabled = false;
            player.locomotionEnabled = true;
            if (veil) yield return veil.FadeTo(Color.white, 0f, wakeSeconds);
            if (home.tablet) home.tablet.Draw(record);
            float arrived = Time.time;

            if (returned)
            {
                // 창밖 풍경과 새소리를 잠시 듣게 둔 뒤 뒤에서 부름
                yield return new WaitForSeconds(returnCallDelay);
                if (music && music.isPlaying) FadeMusic(musicVolume * 0.4f, 0.8f);
                yield return returned.CallFromBehind(flow.subtitle);
                // 돌아볼 때까지 (헤드셋 없이도 진행되도록 시간 제한)
                float waitTurn = Time.time;
                while (Time.time - waitTurn < turnAroundTimeout)
                {
                    if (player.head)
                    {
                        Vector3 to = returned.transform.position - player.HeadPosition; to.y = 0f;
                        if (Vector3.Angle(player.HeadForwardFlat, to) < turnAroundAngle) break;
                    }
                    yield return null;
                }
                yield return returned.Welcome(flow.subtitle);
                if (music && music.isPlaying && musicFade == null) FadeMusic(musicVolume, 2f);
                arrived = Time.time - (lineMaxDelay - lineAfterWelcome - 4f); // 반갑게 맞은 뒤: 부조판을 보면 바로, 아니면 lineAfterWelcome+4초 뒤 문구
            }
            else if (record.Brought && !home.wakeAtWindow && !string.IsNullOrEmpty(sleepyMurmur) && flow.subtitle)
            {
                yield return new WaitForSeconds(5f);
                // 잠결의 작은 목소리(VO-24)가 음악에 묻히지 않게 잠깐 음악을 낮췄다가 되돌림
                if (music && music.isPlaying) { FadeMusic(musicVolume * 0.45f, 0.8f); StartCoroutine(RestoreMusicLater(4.5f)); }
                flow.subtitle.Say("에우리디케", sleepyMurmur, 4f);
            }

            // 부조판을 충분히 바라봤거나 시간이 다 되면 문구
            float gazed = 0f;
            while (true)
            {
                float since = Time.time - arrived;
                if (home.tablet && player.head && home.tablet.Revealed)
                {
                    Vector3 to = home.tablet.transform.position - player.HeadPosition;
                    if (Vector3.Angle(player.head.forward, to) < 28f) gazed += Time.deltaTime;
                }
                if (since >= lineMaxDelay || (since >= lineMinDelay && gazed >= tabletGazeSeconds)) break;
                yield return null;
            }
            yield return LineAndCredits(record.Brought ? broughtLine : notBroughtLine, home);
        }

        IEnumerator StayCreditsRoutine()
        {
            if (veil) veil.Set(Color.black, 1f);
            flow.player.Fade(0f, 0.01f); // OVRScreenFade를 걷고 그 위를 우리 검은 막이 덮음
            yield return new WaitForSeconds(1f);
            yield return LineAndCredits(stayedLine, null, alreadyBlack: true);
        }

        IEnumerator LineAndCredits(string line, EndingHome home, bool alreadyBlack = false)
        {
            var player = flow.player;
            if (flow.subtitle) flow.subtitle.Clear();

            // 1) 허공에 뜨는 한 문장 (머리 앞 2m, 세계에 고정)
            Vector3 fwd = player.HeadForwardFlat;
            Vector3 at = home && home.lineAnchor && !home.wakeAtWindow ? home.lineAnchor.position : player.HeadPosition + fwd * 2f + Vector3.down * 0.05f;
            FadeOutMusic();
            var text = OverlayText("Ending line", line, at, fwd, 0.026f, 4010);
            yield return FadeText(text, 0f, 1f, 2.2f);
            yield return new WaitForSeconds(lineHoldSeconds);

            // 2) 검은색으로 (문구도 함께 사라짐)
            player.locomotionEnabled = false;
            if (!alreadyBlack && veil) veil.FadeTo(Color.black, 1f, blackOutSeconds);
            yield return FadeText(text, 1f, 0f, blackOutSeconds);
            Destroy(text.gameObject);
            yield return new WaitForSeconds(1.2f);

            // 3) 크레딧: 아래에서 위로 천천히
            fwd = player.HeadForwardFlat;
            Vector3 center = player.HeadPosition + fwd * 2.6f;
            var roll = OverlayText("Credits", credits, center + Vector3.down * 1.9f, fwd, 0.017f, 4011);
            roll.anchor = TextAnchor.UpperCenter;
            // 글 전체 높이를 재서, 마지막 줄(학과·교수 블록)이 눈높이에 올 때까지 올림
            float height = roll.GetComponent<MeshRenderer>().bounds.size.y;
            float rise = 1.6f + height;
            float seconds = rise / Mathf.Max(creditsSpeed, 0.05f);
            var rollMat = roll.GetComponent<MeshRenderer>().sharedMaterial;
            Color rc = rollMat.GetColor("_Color");
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                roll.transform.position = center + Vector3.down * 1.9f + Vector3.up * rise * (t / seconds);
                rc.a = Mathf.Clamp01(t / 1.5f);
                rollMat.SetColor("_Color", rc);
                RefreshFont(roll);
                yield return null;
            }
            yield return new WaitForSeconds(creditsHoldSeconds);
            yield return FadeText(roll, 1f, 0f, 2f);
            flow.stage = OrpheusFlow.Stage.Finished;
        }

        // ── 기록 고정 ──────────────────────────────────────
        JourneyRecord Capture()
        {
            var r = new JourneyRecord();
            var rec = flow.recorder;
            if (rec) rec.End();
            float t0 = rec ? rec.StartTime : 0f;

            if (flow.lost) r.outcome = JourneyRecord.Outcome.LostByLooking;
            else if (flow.choseWait) r.outcome = JourneyRecord.Outcome.Brought;
            else r.outcome = JourneyRecord.Outcome.LeftHerBehind;

            if (rec)
            {
                for (int i = 0; i < rec.Points.Count; i++) { r.points.Add(rec.Points[i]); r.times.Add(rec.Times[i] - t0); }
                r.stops.AddRange(rec.Stops);
                foreach (var s in rec.Sections)
                {
                    var c = s; c.start -= t0; c.end = (s.end > 0f ? s.end : Time.time) - t0;
                    r.sections.Add(c);
                }
            }
            r.totalSeconds = Time.time - t0;

            if (flow.route && flow.route.IsValid)
            {
                r.route = new Vector3[flow.route.points.Length];
                for (int i = 0; i < r.route.Length; i++) r.route[i] = flow.route.points[i].position;
                var br = flow.route.deadEndBranch;
                if (br != null && br.Length > 0)
                {
                    var list = new List<Vector3>();
                    foreach (var b in br) if (b) list.Add(b.position);
                    r.deadEnd = list.ToArray();
                }
            }

            if (!r.Brought)
            {
                if (!lostCaptured && !leftCaptured)
                {
                    // 기록이 없으면 '선택' 구간 시작점 (쓰러진 곳 근처)
                    lostAt = flow.eurydiceFall ? flow.eurydiceFall.position : (r.points.Count > 0 ? r.points[r.points.Count / 2] : Vector3.zero);
                    lostTime = Time.time;
                    foreach (var s in r.sections) if (s.label == "선택") { lostTime = s.start + t0; break; }
                }
                r.hasLostMark = true;
                r.lostAt = lostAt;
                r.lostSeconds = lostTime - t0;
                r.lostPointIndex = r.points.Count;
                for (int i = 0; i < r.times.Count; i++) if (r.times[i] >= r.lostSeconds) { r.lostPointIndex = Mathf.Max(1, i); break; }
            }
            return r;
        }

        // ── 장면 다루기 ────────────────────────────────────
        AsyncOperation LoadHome()
        {
            if (SceneManager.GetSceneByName(HomeScene).isLoaded) return null;
#if UNITY_EDITOR
            // 에디터에서는 빌드 목록에 없어도 경로로 불러옴
            return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(HomeScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
            if (!Application.CanStreamedLevelBeLoaded(HomeScene)) return null;
            return SceneManager.LoadSceneAsync(HomeScene, LoadSceneMode.Additive);
#endif
        }

        /// <summary>침실에 있는 동안 동굴(조명·파티클·지형)은 꺼서 Quest 부하와 빛 새는 것을 막음. 플레이어·흐름·자막은 유지</summary>
        void HideCave(Scene home)
        {
            var cave = flow.gameObject.scene;
            if (cave == home) return;
            foreach (var root in cave.GetRootGameObjects())
            {
                if (!root.activeSelf || root == gameObject) continue;
                if (root.GetComponentInChildren<OrpheusPlayer>(true) || root.GetComponentInChildren<OrpheusFlow>(true) || root.GetComponentInChildren<OrpheusSubtitle>(true)) continue;
                if (root.GetComponentInChildren<Camera>(true)) continue;
                if (root.GetComponentInChildren<OrpheusAudioCues>(true)) continue; // 침실의 창밖 소리·잠결 목소리(VO-24)도 여기서 나옴: 끄면 소리가 안 남
                root.SetActive(false);
                hiddenRoots.Add(root);
            }
            // 흐름 쪽에 남은 동굴 조명도 끔
            foreach (var l in flow.GetComponentsInChildren<Light>(true)) l.enabled = false;
            if (flow.eurydice) flow.eurydice.gameObject.SetActive(false);
        }

        /// <summary>출구 너머가 흰빛으로만 보이도록: 출구 조명을 흰색으로, 출구 밖을 흰 빛의 막으로 가림</summary>
        void WhitenExit()
        {
            Light exitLight = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (l.name == "Daylight entering exit") { exitLight = l; l.color = Color.white; l.intensity *= 1.3f; }
                else if (l.name == "Exit key spot") { l.color = new Color(0.96f, 0.98f, 1f); }
            }
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.transform.parent || r.transform.parent.name != "Exit glow") continue;
                var m = r.material; // 런타임 복사본 (원본 재질은 그대로)
                if (m.HasProperty("_BaseColor")) { var c = m.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(1f, 1f, 1f, c.a)); }
                if (m.HasProperty("_Color")) { var c = m.GetColor("_Color"); m.SetColor("_Color", new Color(1f, 1f, 1f, c.a)); }
            }

            if (!flow || !flow.route || !flow.route.IsValid) return;
            var pts = flow.route.points;
            Vector3 a = pts[pts.Length - 2].position, b = pts[pts.Length - 1].position;
            Vector3 dir = b - a; dir.y = 0f; dir.Normalize();
            // 출구 조명보다 조금 바깥 (station ≈ exitStart + 3m)
            Vector3 mouth = exitLight ? exitLight.transform.position : Vector3.Lerp(a, b, 0.4f);
            Vector3 p = new Vector3(mouth.x, Mathf.Lerp(a.y, b.y, 0.6f), mouth.z) + dir * barrierAhead;
            triggerStation = flow.route.Station(p) - triggerDistance;
            // 동굴 밖 초원·나무(옛 에필로그)는 숨김: 출구 너머는 흰빛뿐
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (t.name == "Epilogue - Return to Daylight") t.gameObject.SetActive(false);
            var portal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            portal.name = "Exit - white light beyond";
            Destroy(portal.GetComponent<Collider>());
            portal.transform.position = p + Vector3.up * 3f;
            portal.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            portal.transform.localScale = new Vector3(40f, 24f, 1f);
            var mr = portal.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh)
            {
                portalMat = new Material(sh);
                portalMat.SetColor("_BaseColor", Color.white);
                mr.sharedMaterial = portalMat;
            }
        }

        // ── 음악 ───────────────────────────────────────────
        void StartMusic()
        {
            if (music && music.isPlaying) return;
            if (!transitionMusic) transitionMusic = Resources.Load<AudioClip>("Ending/ending_transition_music");
            if (!transitionMusic) return;
            if (!music)
            {
                music = gameObject.AddComponent<AudioSource>(); // 사운드스케이프와 별도인 2D 음원
                music.playOnAwake = false;
                music.spatialBlend = 0f;
                music.loop = false;
                music.priority = 32;
            }
            music.clip = transitionMusic;
            music.volume = 0f;
            music.Play();
            FadeMusic(musicVolume, musicFadeIn);
        }

        void FadeOutMusic() { if (music && music.isPlaying) FadeMusic(0f, musicFadeOut); }

        IEnumerator RestoreMusicLater(float delay)
        {
            yield return new WaitForSeconds(delay);
            if (music && music.isPlaying && musicFade == null) FadeMusic(musicVolume, 2f); // 그새 페이드아웃이 시작됐으면 그대로 둠
        }

        void FadeMusic(float to, float seconds)
        {
            if (musicFade != null) StopCoroutine(musicFade);
            musicFade = StartCoroutine(MusicFadeRoutine(to, seconds));
        }

        IEnumerator MusicFadeRoutine(float to, float seconds)
        {
            float from = music.volume;
            for (float t = 0f; t < seconds; t += Time.deltaTime) { music.volume = Mathf.Lerp(from, to, t / seconds); yield return null; }
            music.volume = to;
            if (to <= 0f) music.Stop();
            musicFade = null;
        }

        // ── 글자 ───────────────────────────────────────────
        TextMesh OverlayText(string name, string s, Vector3 position, Vector3 forward, float size, int queue)
        {
            var tm = OrpheusText.Create(null, name, size, TextAnchor.MiddleCenter);
            tm.transform.position = position;
            tm.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            tm.text = s;
            tm.lineSpacing = 1.15f;
            var mat = EndingVeil.OverlayMaterial(queue);
            mat.SetFloat("_AlphaOnly", 1f);
            mat.SetColor("_Color", new Color(1f, 0.95f, 0.86f, 0f));
            tm.GetComponent<MeshRenderer>().sharedMaterial = mat;
            RefreshFont(tm);
            return tm;
        }

        static void RefreshFont(TextMesh tm)
        {
            var f = tm.font;
            var mr = tm.GetComponent<MeshRenderer>();
            if (f && f.material && mr.sharedMaterial && mr.sharedMaterial.mainTexture != f.material.mainTexture)
                mr.sharedMaterial.mainTexture = f.material.mainTexture;
        }

        static IEnumerator FadeText(TextMesh tm, float from, float to, float seconds)
        {
            var mat = tm.GetComponent<MeshRenderer>().sharedMaterial;
            Color c = mat.GetColor("_Color");
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                c.a = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                mat.SetColor("_Color", c);
                RefreshFont(tm);
                yield return null;
            }
            c.a = to; mat.SetColor("_Color", c);
        }
    }
}
