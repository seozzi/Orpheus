#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace OrpheusVR.EditorTests
{
    /// <summary>
    /// 임시 테스트 (Claude): 에디터 Play 모드에서 끝부분(모래시계 → 선택 → 출구 → 엔딩 문구)을 자동으로 걸어 보고 순서를 기록.
    /// 창이 뒤에 있어도 돌도록 일시정지 + Step으로 프레임을 직접 넘김. 결과: Logs/ending_test_{branch}.txt
    /// </summary>
    public static class ClaudeEndingTest
    {
        static string branch; static int phase; static float phaseStart; static readonly List<string> log = new List<string>();
        static OrpheusFlow flow; static Vector3 standSpot; static bool pressE; static int frames; static float lastStage = -1;
        static bool running; static double wallStart;

        public static string Status() => running ? $"running {branch} phase={phase} frames={frames} t={Time.time:F1} stage={(flow ? flow.stage.ToString() : "-")}" : "idle";

        // ── 녹화 (HMD 없이 에디터 Play를 프레임 단위로 캡처) ──
        static bool recording; static string recDir; static int recFrame; static RenderTexture recRT; static Texture2D recTex;
        static readonly List<string> voiceLog = new List<string>();
        static readonly HashSet<AudioSource> voiceSeen = new HashSet<AudioSource>();
        static readonly Dictionary<AudioSource, AudioClip> voiceLast = new Dictionary<AudioSource, AudioClip>();
        static float creditsSeen = -1f, recStart = -1f;
        public const int RecFps = 24;

        /// <summary>which 분기를 돌리면서 매 프레임(게임 시간 1/24초) 카메라를 Captures/rec_{which}/ 에 JPG로 저장, 대사 재생 시각은 voices.txt</summary>
        public static void Record(string which)
        {
            recording = true; recFrame = 0; recStart = -1f; voiceLog.Clear(); voiceSeen.Clear(); voiceLast.Clear(); creditsSeen = -1f;
            recDir = "Captures/rec_" + which;
            if (Directory.Exists(recDir)) foreach (var f in Directory.GetFiles(recDir)) File.Delete(f);
            Directory.CreateDirectory(recDir);
            Run(which);
        }

        static void Capture()
        {
            // 일시정지+Step은 한 프레임에 고정 시간만 흐름 → 게임 시간 1/24초마다 한 장 (영상 속도 = 실제 속도)
            if (recStart < 0f) recStart = Time.time;
            float gameT = Time.time - recStart;
            var cam = Camera.main;
            if (!cam) return;
            LogVoices(gameT);
            if (gameT < recFrame / (float)RecFps) return;
            if (!recRT) { recRT = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); recTex = new Texture2D(1280, 720, TextureFormat.RGB24, false); }
            var prevT = cam.targetTexture; var prevA = RenderTexture.active;
            cam.targetTexture = recRT; cam.Render(); cam.targetTexture = prevT;
            RenderTexture.active = recRT; recTex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); recTex.Apply(false); RenderTexture.active = prevA;
            // 프레임이 1/24초보다 길게 흘렀으면 같은 그림을 채워 넣어 시간을 맞춤
            var jpg = recTex.EncodeToJPG(88);
            while (recFrame / (float)RecFps <= gameT) { File.WriteAllBytes($"{recDir}/f_{recFrame:D5}.jpg", jpg); recFrame++; }
        }

        static void LogVoices(float gameT)
        {
            // 대사·엔딩 음악이 새로 시작된 시각 (영상 프레임 기준) → 나중에 ffmpeg로 소리 합침
            foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (!a.isPlaying || !a.clip) { voiceLast.Remove(a); continue; }
                voiceLast.TryGetValue(a, out var last);
                if (last == a.clip && a.time > 0.2f) continue;
                if (last == a.clip) continue;
                voiceLast[a] = a.clip;
                string path = AssetDatabase.GetAssetPath(a.clip);
                if (string.IsNullOrEmpty(path)) continue;
                bool spatial = a.spatialBlend > 0.5f;
                voiceLog.Add($"{gameT:F3}\t{a.time:F3}\t{a.volume:F2}\t{(a.loop ? 1 : 0)}\t{path}");
            }
        }

        public static void Run(string which)
        {
            branch = which; phase = 0; frames = 0; log.Clear(); running = true; wallStart = EditorApplication.timeSinceStartup;
            Application.logMessageReceived -= OnLog; Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            if (!EditorApplication.isPlaying) EditorApplication.isPlaying = true;
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (!running) return;
            if (msg.StartsWith("[OrpheusFlow]") || msg.StartsWith("[OrpheusAudioCues]") || msg.StartsWith("[TEST]") || msg.StartsWith("[OrpheusEnding]") || type == LogType.Exception || type == LogType.Error)
                log.Add($"t={Time.time,6:F1} {(type == LogType.Exception || type == LogType.Error ? "ERROR " : "")}{msg}");
        }

        static void Finish(string why)
        {
            log.Add($"[TEST] 끝: {why} (frames {frames}, 실제 {EditorApplication.timeSinceStartup - wallStart:F0}s)");
            File.WriteAllLines("Logs/ending_test_" + branch + ".txt", log);
            if (recording) { File.WriteAllLines(recDir + "/voices.txt", voiceLog); recording = false; }
            running = false;
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            EditorApplication.isPaused = false;
            EditorApplication.isPlaying = false;
        }

        static void Tick()
        {
            if (!running) return;
            if (!EditorApplication.isPlaying) return;
            if (EditorApplication.timeSinceStartup - wallStart > (recording ? 3000 : 900)) { Finish("시간 초과"); return; }
            if (recording && phase > 0) { try { Capture(); } catch (System.Exception e) { log.Add("[TEST] 캡처 예외 " + e.Message); } }
            try { Drive(); } catch (System.Exception e) { log.Add("[TEST] 드라이버 예외 " + e); Finish("예외"); return; }
            if (!running) return;
            // 창이 뒤에 있어도 프레임이 가도록 직접 한 프레임씩
            EditorApplication.isPaused = true;
            EditorApplication.Step();
            frames++;
        }

        static void Say(string s) { Debug.Log("[TEST] " + s); }

        // 일시정지+Step에서는 VideoPlayer 시간이 흐르지 않음 → 재생 중인 영상을 게임 시간에 맞춰 한 프레임씩 넘김
        static readonly Dictionary<UnityEngine.Video.VideoPlayer, float> videoClock = new Dictionary<UnityEngine.Video.VideoPlayer, float>();
        static void DriveVideos()
        {
            foreach (var vp in Object.FindObjectsByType<UnityEngine.Video.VideoPlayer>(FindObjectsSortMode.None))
            {
                if (!vp.isPlaying || !vp.isPrepared || vp.frameRate <= 0f) { videoClock.Remove(vp); continue; }
                videoClock.TryGetValue(vp, out float acc);
                acc += Time.deltaTime * vp.playbackSpeed;
                float per = 1f / vp.frameRate;
                int guard = 0;
                while (acc >= per && guard++ < 4)
                {
                    acc -= per;
                    if (vp.clip && (ulong)(vp.frame + 1) >= vp.frameCount) { if (vp.isLooping) vp.frame = 0; else { vp.Pause(); break; } }
                    else vp.StepForward();
                }
                videoClock[vp] = acc;
            }
        }

        static float Ground(Vector3 p)
        {
            // 천장 위를 잡지 않도록 낮은 곳(1.2m 위)에서 쏨. 플레이어 자신의 콜라이더는 건너뜀
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, p.y + 1.2f, p.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                if (!(flow && hit.collider.transform.IsChildOf(flow.player.transform))) return hit.point.y;
            return p.y;
        }

        /// <summary>플레이어가 걸을 수 있을 때만 목표 쪽으로 한 프레임 걸음 (속도 m/s)</summary>
        static bool WalkTo(Vector3 target, float speed = 2.2f)
        {
            var p = flow.player;
            Vector3 feet = p.FeetPosition;
            Vector3 d = target - feet; d.y = 0f;
            if (d.magnitude < 0.15f) return true;
            if (!p.locomotionEnabled) return false;
            Vector3 step = d.normalized * Mathf.Min(d.magnitude, speed * Mathf.Max(Time.deltaTime, 0.011f));
            Vector3 next = feet + step; next.y = Ground(new Vector3(next.x, RouteY(next), next.z)) + 0.02f;
            p.TeleportTo(next, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            return false;
        }

        static void Next(string note) { phase++; phaseStart = Time.time; Say($"phase {phase}: {note}"); }

        /// <summary>가장 가까운 경유점 구간의 높이 (바닥 근처)</summary>
        static float RouteY(Vector3 p)
        {
            var pts = flow.route.points; float best = float.MaxValue, y = p.y;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i].position, b = pts[i + 1].position, ab = b - a; ab.y = 0f;
                Vector3 ap = p - a; ap.y = 0f;
                float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
                Vector3 q = Vector3.Lerp(a, b, t); float d = (new Vector3(q.x - p.x, 0f, q.z - p.z)).sqrMagnitude;
                if (d < best) { best = d; y = q.y; }
            }
            return y;
        }

        static float StationOf(int i)
        {
            var r = flow.route;
            return r.stations != null && r.stations.Length == r.points.Length ? r.stations[i] : r.points[i].position.z;
        }

        static Vector3 RoutePoint(float station)
        {
            var pts = flow.route.points;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                float a = StationOf(i), b = StationOf(i + 1);
                if (station <= b) { var v = Vector3.Lerp(pts[i].position, pts[i + 1].position, Mathf.InverseLerp(a, b, station)); return v; }
            }
            return pts[pts.Length - 1].position;
        }

        static void Drive()
        {
            if (pressE)
            {
                pressE = false;
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); // 떼기
            }
            if (flow && (float)flow.stage != lastStage) { lastStage = (float)flow.stage; }

            switch (phase)
            {
                case 0:
                    flow = Object.FindAnyObjectByType<OrpheusFlow>();
                    if (!flow || Time.frameCount < 5) return;
                    if (branch == "ghost")
                    {
                        // 첫 유령 영상만 확인: 통로 초입에 세우고 유령 하나를 지나가게 함
                        flow.StopAllCoroutines();
                        flow.player.Fade(0f, 0.01f);
                        Vector3 g0 = RoutePoint(15f); g0.y = Ground(g0) + 0.02f;
                        Vector3 g1 = RoutePoint(18f); Vector3 gd = g1 - g0; gd.y = 0f;
                        flow.player.TeleportTo(g0, Mathf.Atan2(gd.x, gd.z) * Mathf.Rad2Deg);
                        var chorus = Object.FindAnyObjectByType<SpiritChorus>();
                        var pf = Resources.Load<GameObject>(SpiritChorus.FlyoverResource);
                        var gh = pf ? Object.Instantiate(pf).GetComponentsInChildren<GhostFlyover>(true) : null;
                        if (gh != null && gh.Length > 0) { gh[0].gameObject.SetActive(true); Say("유령 재생 " + gh[0].clip + " 길이 " + gh[0].Play(flow.player.head, flow.player.HeadForwardFlat)); }
                        else Say("유령 프리팹 없음");
                        phase = 9; phaseStart = Time.time;
                        break;
                    }
                    if (branch == "debugwait" || branch == "debuglost")
                    {
                        // 엔딩만 빠르게 확인: 동굴을 건너뛰고 침실 엔딩
                        flow.player.Fade(0f, 0.01f);
                        OrpheusEnding.DebugRun(branch == "debugwait");
                        phase = 7; phaseStart = Time.time; Say("엔딩 바로 시작 (" + branch + ")");
                        break;
                    }
                    flow.StopAllCoroutines();
                    flow.player.Fade(0f, 0.01f);
                    flow.subtitle.LineStarted += (sp, tx) => Debug.Log("[TEST] 대사 줄: " + (string.IsNullOrEmpty(sp) ? "(지문)" : sp) + " | " + tx);
                    typeof(OrpheusFlow).GetMethod("BeginJourney", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(flow, null);
                    if (flow.eurydice) flow.eurydice.StartFollowing();
                    Vector3 s = RoutePoint(60f); s.y = Ground(s) + 0.02f;
                    Say("출발점 " + s + " (경유점 높이 " + RoutePoint(60f).y.ToString("F2") + ")");
                    flow.player.TeleportTo(s, 0f);
                    Next("침수 구간(60)에서 출발, 갈림길까지는 건너뜀");
                    break;

                case 1: // 통로 가운데로 걸어 모래시계까지 (질문이 시작되면 멈춤)
                    if (flow.stage == OrpheusFlow.Stage.Choice) { Next("모래시계 앞 도착 → 선택 단계. 하데스 질문 듣는 중 (걷기 막힘=" + !flow.player.locomotionEnabled + ")"); break; }
                    WalkTo(RoutePoint(Mathf.Min(flow.station + 2f, 100f)));
                    if (Time.time - phaseStart > 60f) Finish("모래시계에 도착 못 함");
                    break;

                case 2: // 질문 중에도 계속 앞으로 가려고 함 (막혀야 정상)
                    WalkTo(RoutePoint(95f));
                    if (flow.ChoiceAsked) { Next("질문 끝 (그동안 station " + flow.station.ToString("F1") + ")"); }
                    if (Time.time - phaseStart > 40f) Finish("질문이 안 끝남");
                    break;

                case 3:
                    if (branch == "wait")
                    {
                        // 모래시계 옆으로 다가가 서성이다(판정 없어야) 버튼
                        Vector3 side = flow.waitChoice.position + new Vector3(0.8f, 0f, 0.9f); side.y = Ground(side);
                        if (WalkTo(side, 1.2f)) { Say("모래시계 옆에 섬 (station " + flow.station.ToString("F1") + ", stage " + flow.stage + "). 2초 서성인 뒤 E"); Next("서성임"); }
                    }
                    else if (branch == "lookback")
                    {
                        Say("선택 단계에서 뒤로 돌아봄"); Next("뒤돌아보기");
                    }
                    else
                    {
                        // 모래시계 옆을 스쳐 계속 걸어 나감
                        Next("모래시계 옆을 스쳐 출구로 걸어감");
                    }
                    break;

                case 4:
                    if (branch == "wait")
                    {
                        if (Time.time - phaseStart > 2f && flow.stage == OrpheusFlow.Stage.Choice)
                        {
                            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.E)); pressE = true;
                            // 창이 뒤에 있으면 키 입력이 안 들어가므로, 버튼이 눌린 프레임 상태를 직접 넣음 (A 버튼/트리거와 같은 경로)
                            typeof(OrpheusPlayer).GetProperty("InteractDown").GetSetMethod(true).Invoke(flow.player, new object[] { true });
                        }
                        if (flow.stage == OrpheusFlow.Stage.Waiting) Next("기다리기 선택됨");
                        if (flow.stage == OrpheusFlow.Stage.ExitWalk) { Say("잘못: 기다리기 전에 홀로 나아가기"); Next("오판정"); }
                        if (Time.time - phaseStart > 20f) Finish("버튼이 안 먹음");
                    }
                    else if (branch == "lookback")
                    {
                        Vector3 back = -flow.route.Tangent(flow.player.FeetPosition);
                        flow.player.TeleportTo(flow.player.FeetPosition, Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg);
                        if (flow.lost) Next("그녀를 잃음 (stage " + flow.stage + ")");
                        if (Time.time - phaseStart > 10f) Finish("뒤돌아봄이 판정 안 됨");
                    }
                    else
                    {
                        Vector3 a = flow.waitChoice.position + new Vector3(0.9f, 0f, 0f), b = flow.waitChoice.position + new Vector3(1.0f, 0f, 2.0f);
                        if (WalkTo(a, 1.5f)) Next("모래시계 바로 옆 도착 (판정 없어야)");
                    }
                    break;

                case 5:
                    if (branch == "alone")
                    {
                        if (flow.stage == OrpheusFlow.Stage.ExitWalk && Time.time - phaseStart < 0.5f) Say("잘못: 모래시계 바로 옆에서 홀로 나아가기 판정");
                        if (flow.stage == OrpheusFlow.Stage.ExitWalk) { Next("홀로 나아가기 판정 (모래시계까지 " + Vector3.ProjectOnPlane(flow.player.FeetPosition - flow.waitChoice.position, Vector3.up).magnitude.ToString("F1") + "m)"); break; }
                        Vector3 t = RoutePoint(Mathf.Min(flow.station + 1.5f, 100f)); t.x = Mathf.Lerp(t.x, flow.waitChoice.position.x, 0.3f);
                        WalkTo(t, 1.4f);
                    }
                    else
                    {
                        if (flow.stage == OrpheusFlow.Stage.ExitWalk) Next("출구로 걸을 수 있음 (stage ExitWalk)");
                        if (Time.time - phaseStart > 60f) Finish("ExitWalk로 안 넘어감");
                    }
                    break;

                case 6: // 출구까지 걸음 → 흰빛 → 침실 → 문구
                    if (flow.stage == OrpheusFlow.Stage.Epilogue || flow.stage == OrpheusFlow.Stage.Finished) { Next("엔딩 시작 (stage " + flow.stage + ")"); break; }
                    WalkTo(RoutePoint(Mathf.Min(flow.station + 2f, 108f)));
                    if (Time.time - phaseStart > 90f) Finish("출구로 못 나감 (locomotion=" + flow.player.locomotionEnabled + ", station " + flow.station.ToString("F1") + ")");
                    break;

                case 7:
                    {
                        // 창 엔딩: "뒤를 돌아봐!" 뒤에 사람처럼 천천히 그녀 쪽으로 돌아봄
                        var she = GameObject.Find("Eurydice - returned (runtime)");
                        if (she && Time.time - phaseStart > 11.5f)
                        {
                            Vector3 to = she.transform.position - flow.player.HeadPosition; to.y = 0f;
                            float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                            Vector3 f = flow.player.HeadForwardFlat;
                            float cur = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
                            float step = Mathf.MoveTowardsAngle(cur, want, 120f * Mathf.Max(Time.deltaTime, 0.011f));
                            if (Mathf.Abs(Mathf.DeltaAngle(cur, want)) > 0.5f) flow.player.TeleportTo(flow.player.FeetPosition, step);
                        }
                    }
                    var line = GameObject.Find("Ending line");
                    if (line) { var tm = line.GetComponent<TextMesh>(); Next("엔딩 문구 표시: " + (tm ? tm.text : "?") + " (엔딩 시작 후 " + (Time.time - phaseStart).ToString("F1") + "s)"); if (!recording) Finish("완료"); break; }
                    if (Time.time - phaseStart > 90f) Finish("엔딩 문구가 안 뜸");
                    break;

                case 9: // 유령 확인: 4초 녹화
                    if (Time.time - phaseStart > 4f) Finish("유령 확인 끝");
                    break;

                case 8: // 녹화: 크레딧이 조금 올라갈 때까지
                    if (GameObject.Find("Credits") && creditsSeen < 0f) { creditsSeen = Time.time; Say("크레딧 시작"); }
                    if (creditsSeen > 0f && Time.time - creditsSeen > 14f) Finish("완료 (크레딧까지)");
                    if (Time.time - phaseStart > 60f) Finish("크레딧이 안 뜸");
                    break;
            }
        }
    }
}
#endif
