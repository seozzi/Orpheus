using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OrpheusVR
{
    /// <summary>
    /// 체험 전체 흐름 (최종 기획서 1117 기준, 약 3분).
    /// S1 하데스의 방 → S2-1 리라 통로 → S2-2 갈림길 → S2-3 침수·공명 → S3 선택 → 엔딩(길 / 모래시계) → 궤적.
    /// 뒤돌아봄이 확정되면 에우리디케를 잃고 남은 경로는 홀로 진행.
    /// 대사는 자막(OrpheusSubtitle)으로 나오고, 녹음된 음성(VO)·효과음·배경음은 OrpheusAudioCues가 같은 자리에 연결.
    /// </summary>
    public class OrpheusFlow : MonoBehaviour
    {
        public enum Stage { Intro, Passage, Fork, Flood, Choice, Waiting, ExitWalk, Epilogue, Finished }

        [Header("시스템")]
        public OrpheusPlayer player;
        public LookBackJudge judge;
        public OrpheusRoute route;
        public OrpheusSubtitle subtitle;
        public TrajectoryRecorder recorder;

        [Header("S1 하데스의 방")]
        public Transform spawn;
        public Transform hades;
        public Transform eurydiceEnter;
        [Tooltip("에우리디케가 나타나는 방향: 플레이어→하데스 방향에서 왼쪽으로 몇 도 (시선과 무관하게 고정)")]
        public float eurydiceAngleFromHades = 30f;
        [Tooltip("에우리디케가 나타나는 거리 (m, 플레이어 발 기준)")]
        public float eurydiceEnterDistance = 4f;
        public Transform handhold;
        [Tooltip("에우리디케 2D 홀로그램 (EurydiceHologram 프리팹 + EurydiceCompanion)")]
        public EurydiceCompanion eurydice;
        public GameObject handholdGlow;
        [Tooltip("에우리디케가 다가와 멈추는 거리 (플레이어 발 기준, m). 손을 뻗어 닿을 거리")]
        public float eurydiceStopDistance = 0.8f;
        [Tooltip("S1이 끝나고 통로 앞에서 걷는 법 안내창을 띄움")]
        public bool showWalkTutorial = true;

        [Header("귀환 시작 재정렬 (고개를 돌린 채 시작해 억울하게 잃는 것 방지)")]
        [Tooltip("이만큼 걷기 시작하면(또는 걷는 법 안내창을 닫으면) 그때 바라보는 방향을 통로 정면으로 맞춤 (m)")]
        public float calibrateMoveDistance = 0.4f;
        [Tooltip("아무 입력이 없어도 이 시간이 지나면 재정렬하고 판정 시작 (초)")]
        public float calibrateTimeout = 20f;
        [Tooltip("시선과 통로 정면이 이 각도 이상 어긋나 있으면 시야를 통로 쪽으로 돌림")]
        public float realignAngle = 20f;
        [Tooltip("재정렬 후 뒤돌아봄 판정을 쉬는 시간 (초)")]
        public float lookBackGrace = 3f;

        [Header("S2")]
        public Transform lyre;
        public GameObject alternateGuide;
        public Transform deadEnd;
        public Transform eurydiceFall;
        public Transform water;
        public Transform resonanceStone;
        public Transform[] pathStones;
        public float floodRise = 1.8f;
        public float floodRiseSpeed = 0.22f;
        public float drainSpeed = 0.65f;
        [Tooltip("물이 차오르기 시작하고 바위가 울리기까지 (초)")]
        public float resonanceDelay = 5f;

        [Header("S3")]
        public Transform waitChoice;
        public Transform leaveChoice;
        public Transform reunion;
        public Transform endingGaze;
        public float waitSeconds = 4f;
        public float epilogueSeconds = 25f;

        [Header("상태 (읽기 전용)")]
        public Stage stage = Stage.Intro;
        public bool lost, lyrePlayed, guideShown, flooding, drained, choseWait, stayed;
        public float station;

        const string HADES = "하데스", EURY = "에우리디케", NARR = "";
        float waterBase, floodStartTime;
        float fogBase;
        bool fogTouched, choiceAsked, journeyStarted;
        bool eurydiceFell;
        Stage loggedStage = (Stage)(-1);
        bool exitOpen; // 출구(흰빛 전환)가 열렸는지: 선택이 끝나고(또는 이미 잃고) 하데스 대사가 끝난 뒤에만 true
        /// <summary>출구로 나가도 되는 상태인지. OrpheusEnding은 이게 true일 때만 흰빛 전환을 시작함</summary>
        public bool ExitOpen => exitOpen && stage == Stage.ExitWalk;
        public bool ChoiceAsked => choiceAsked;
        WalkTutorial walkTutorial;

        void OnEnable() { if (judge) judge.Confirmed += OnLookedBack; }
        void OnDisable() { if (judge) judge.Confirmed -= OnLookedBack; }

        void OnDestroy()
        {
            if (fogTouched) RenderSettings.fogDensity = fogBase;
        }

        IEnumerator Start()
        {
            if (water) waterBase = water.position.y;
            fogBase = RenderSettings.fogDensity;
            // 회전 경고 연출 (붉은 비네트 + 점점 빨라지는 경고음)
            if (!GetComponent<LookBackWarningFX>())
            {
                var fx = gameObject.AddComponent<LookBackWarningFX>();
                fx.judge = judge; fx.player = player;
            }
            if (eurydice) eurydice.Hide(0f);
            if (handholdGlow) handholdGlow.SetActive(false);
            if (alternateGuide) alternateGuide.SetActive(false);
            // 하데스의 방에서는 걷지 않음: 팔 흔들기·스틱 이동은 귀환 통로(BeginJourney)부터
            player.locomotionEnabled = false;
            yield return null;
            yield return null; // 헤드셋 추적이 잡힐 때까지 한두 프레임

            // ── S1 하데스의 방 ─────────────────────────────
            player.Fade(1f, 0f);
            player.TeleportTo(spawn, hades);
            yield return player.Fade(0f, 1.5f);
            stage = Stage.Intro;
            OrpheusAudioCues.Cue("hades_appear", hades ? hades.position : (Vector3?)null);

            subtitle.Say(HADES, "잘 왔다, 오르페우스. 불의의 사고로 저승으로 온 너의 아내, 에우리디케를 데리러 왔다고 했지?");
            subtitle.Say(HADES, "너의 아름다운 리라 연주에 탄복했기에 에우리디케를 다시 지상세계로 데려갈 기회를 주겠다. 하지만 이곳 지하 세계에서 마냥 쉽게 탈출할 수 있도록 할 수는 없지.");
            // '뒤돌아봐서는 안 된다'(VO-03 앞부분)가 시작되는 순간부터 회전 경고 연습을 켬 (대사가 끝날 때까지 기다리지 않음)
            bool lookAroundStarted = false;
            System.Action<string, string> onLine = (sp, tx) => { if (tx != null && tx.StartsWith("지상으로 길을 올라가는 동안")) lookAroundStarted = true; };
            subtitle.LineStarted += onLine;
            subtitle.Say(HADES, "지상으로 길을 올라가는 동안, 에우리디케는 네 뒤를 따라갈 것이다. 다만 너는 어떤 일이 있어도 그녀를 뒤돌아봐서는 안 된다.");
            subtitle.Say(HADES, "둘 중 하나라도 지상에 발을 디디지 못한 상태에서 둘이 얼굴을 마주한다면, 에우리디케는 영영 지하 세계에서 빠져나오지 못할 것이다.");
            subtitle.Say(HADES, "자, 아직 여정이 시작되기 전이니 동굴을 둘러보거라. 고개를 천천히 뒤로 돌려보아라.");
            while (!lookAroundStarted && subtitle.Busy) yield return null;
            subtitle.LineStarted -= onLine;

            // 회전 경고 연습: 하데스 쪽이 정면. 처음 70°를 넘으면 눈앞에 경고창 (연습 때 한 번만)
            Vector3 toHades = hades ? hades.position - player.HeadPosition : player.HeadForwardFlat;
            toHades.y = 0f;
            judge.practiceForward = toHades.sqrMagnitude > 1e-4f ? toHades.normalized : Vector3.forward;
            judge.practice = true;
            judge.Recalibrate(0f);
            judge.armed = true;
            var notice = GetComponent<LookBackPracticeNotice>();
            if (!notice) notice = gameObject.AddComponent<LookBackPracticeNotice>();
            notice.player = player;
            System.Action showNotice = () => { if (judge.practice) notice.ShowOnce(); };
            judge.WarningStarted += showNotice;
            int before = judge.WarningCount;
            while (subtitle.Busy) yield return null; // 대사는 끝까지 들려줌 (그동안도 경고·경고창 동작)
            float practiceEnd = Time.time + 15f;
            while (Time.time < practiceEnd && judge.WarningCount == before) yield return null;
            yield return new WaitForSeconds(2f);
            judge.WarningStarted -= showNotice;
            judge.armed = false;

            // 에우리디케 등장: 플레이어는 아직 걷는 법을 모르므로 그녀가 스르르 다가와 손 닿는 거리에서 멈춤
            if (eurydice)
            {
                // 하데스 기준 왼쪽 30°에 고정된 자리에서 나타나 짧게 다가옴 (그 순간 시선 방향과 무관)
                Vector3 dir = EurydiceEnterDirection();
                Vector3 from = player.FeetPosition + dir * eurydiceEnterDistance;
                Vector3 stop = player.FeetPosition + dir * eurydiceStopDistance;
                OrpheusAudioCues.Cue("eurydice_appear", from);
                yield return new WaitForSeconds(eurydice.Approach(from, stop));
                // 손잡는 자리를 그녀와 나 사이, 손 높이로 옮김
                if (handhold) handhold.position = HandholdPoint(stop);
            }
            // 손잡을 자리는 보이지 않는 판정 지점만 사용 (구 표시 없음: 그녀가 실제로 손을 내미는 영상이 안내)
            if (handholdGlow) handholdGlow.SetActive(false);
            if (eurydice) eurydice.Reach(); // 손을 내밀며
            subtitle.Say(EURY, "다시 만나면, 이렇게 내 손을 잡아 줘.");
            subtitle.Say(NARR, "(그녀가 내민 손을 잡으세요. 손을 뻗거나 A 버튼)", 6f);
            while (!player.Reached(handhold) && !DebugSkip()) yield return null;
            player.Haptic(0.5f, 0.35f);
            OrpheusAudioCues.Cue("hand_hold", handhold ? handhold.position : (Vector3?)null);
            if (handholdGlow) handholdGlow.SetActive(false);
            // 손을 빨리 잡아도 "다시 만나면, 이렇게 내 손을 잡아 줘." 대사는 끝까지 (Clear가 음성을 끊으므로 끝난 뒤에)
            float holdWait = Time.time;
            while (OrpheusAudioCues.VoiceActive && Time.time - holdWait < 8f) yield return null;
            subtitle.Clear();

            subtitle.Say(HADES, "이제 시작이다.");
            subtitle.Say(HADES, "절대 뒤돌아보지 말고 사랑하는 사람을 지키도록. 행운을 빈다.");
            yield return WaitSubtitles(0);

            // 손이 놓이고 귀환 경로 시작점으로 지점 이동
            OrpheusAudioCues.Cue("hand_release", handhold ? handhold.position : (Vector3?)null);
            yield return player.Fade(1f, 0.8f);
            if (eurydice) eurydice.Hide(0f);
            if (route && route.IsValid) player.TeleportTo(route.points[0], route.points[1]);
            yield return new WaitForSeconds(0.3f);
            if (eurydice) eurydice.StartFollowing(); // 이제부터 플레이어 뒤에서 따라옴 (뒤돌아보면 보임)
            yield return player.Fade(0f, 1f);
            BeginJourney();
            if (showWalkTutorial) walkTutorial = WalkTutorial.Show(player); // 통로를 앞에 두고 걷는 법 안내
        }

        /// <summary>플레이어→하데스 방향(수평)을 왼쪽으로 eurydiceAngleFromHades도 돌린 방향. 하데스가 없으면 스폰 방향 기준</summary>
        Vector3 EurydiceEnterDirection()
        {
            Vector3 toHades = hades ? hades.position - player.FeetPosition : (spawn ? spawn.forward : Vector3.forward);
            toHades.y = 0f;
            if (toHades.sqrMagnitude < 1e-4f) toHades = Vector3.forward;
            // Unity는 Y-up 왼손 좌표계: 위에서 볼 때 음수 각이 왼쪽(반시계) 회전
            return Quaternion.AngleAxis(-eurydiceAngleFromHades, Vector3.up) * toHades.normalized;
        }

        Vector3 HandholdPoint(Vector3 eurydiceFeet)
        {
            Vector3 feet = player.FeetPosition;
            Vector3 toMe = feet - eurydiceFeet; toMe.y = 0f;
            Vector3 p = eurydiceFeet + (toMe.sqrMagnitude > 1e-4f ? toMe.normalized : Vector3.zero) * Mathf.Min(0.35f, toMe.magnitude * 0.45f);
            p.y = player.HeadPosition.y - 0.6f; // 대략 허리~손 높이
            return p;
        }

        void BeginJourney()
        {
            journeyStarted = true;
            stage = Stage.Passage;
            player.armSwingEnabled = true;
            player.locomotionEnabled = true; // 동굴 귀환 통로에서만 걷기 허용
            judge.practice = false;
            judge.armed = false; // 실제로 걷기 시작할 때 방향을 다시 맞춘 뒤 켬
            StartCoroutine(CalibrateLookBack());
            recorder.Begin();
            recorder.MarkSection("구간 1");
            OrpheusAudioCues.Cue("journey_start");
        }

        /// <summary>
        /// 귀환 통로 걷기 시작 시 기준 재조정.
        /// 지점 이동(페이드) 순간 고개를 돌리고 있었으면 '정면'이 어긋나, 똑바로 보는 순간 뒤돌아봄으로 판정될 수 있음.
        /// 그래서 판정은 플레이어가 실제로 걷기 시작하거나 안내창을 닫을 때까지 끄고,
        /// 그 순간 바라보는 방향이 통로 정면이 되도록 시야를 돌린 뒤(짧은 페이드) 유예를 두고 켬.
        /// </summary>
        IEnumerator CalibrateLookBack()
        {
            yield return null; // 같은 프레임에 뜨는 안내창을 기다림
            Vector3 start = player.FeetPosition;
            float timeout = Time.time + calibrateTimeout;
            while (Time.time < timeout && !lost && !stayed)
            {
                Vector3 moved = player.FeetPosition - start; moved.y = 0f;
                bool tutorialDone = !showWalkTutorial || walkTutorial == null;
                if (moved.magnitude >= calibrateMoveDistance || tutorialDone) break;
                yield return null;
            }
            if (lost || stayed) yield break;

            Vector3 tan = route && route.IsValid ? route.Tangent(player.FeetPosition) : player.HeadForwardFlat;
            tan.y = 0f;
            if (tan.sqrMagnitude > 1e-4f && Vector3.Angle(player.HeadForwardFlat, tan) > realignAngle)
            {
                yield return player.Fade(1f, 0.2f);
                player.TeleportTo(player.FeetPosition, Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg);
                yield return player.Fade(0f, 0.35f);
            }
            if (lost || stayed) yield break;
            judge.Recalibrate(lookBackGrace);
            judge.armed = true;
        }

        void Update()
        {
            UpdateWarning();
            if (!journeyStarted || !route) return;
            station = route.Station(player.FeetPosition);
            LogStage();

            // 안전장치: 어떤 이유로든(침수 연출이 늦거나 끊겨도) 선택 질문 없이 모래시계를 지나칠 수 없음.
            // 모래시계 앞에 오면 그 전 단계가 어디였든 바로 선택 단계로 들어가 멈춰 세우고 하데스가 묻는다.
            // (이미 그녀를 잃었으면 EnterChoice가 질문 없이 '홀로 가거라'로 넘김)
            if (!stayed && stage < Stage.Choice && station >= ChoiceTriggerStation())
            {
                if (!flooding) { Debug.LogWarning("[OrpheusFlow] 침수가 시작되지 않은 채 모래시계 도착 (stage=" + stage + ") → 선택으로 바로 진행"); flooding = true; floodStartTime = Time.time; drained = true; }
                if (!lost && eurydice && !eurydiceFell) { eurydiceFell = true; eurydice.FallBehind(); }
                EnterChoice();
            }

            switch (stage)
            {
                case Stage.Passage:
                    if (!lyrePlayed && player.Reached(lyre, 2.5f))
                    {
                        lyrePlayed = true;
                        player.Haptic(0.3f, 0.4f, false);
                        subtitle.Say(NARR, "(리라 연주 소리가 들리자 정령들이 순식간에 조용해진다)");
                        if (!lost) subtitle.Say(EURY, "후후, 역시 너의 리라 연주는 아름다워.");
                    }
                    if (station >= route.forkStart) { stage = Stage.Fork; recorder.MarkSection("구간 2"); }
                    break;

                case Stage.Fork:
                    if (!guideShown && alternateGuide && deadEnd && Flat(player.FeetPosition - deadEnd.position) < 3.5f)
                    {
                        guideShown = true;
                        alternateGuide.SetActive(true);
                        subtitle.Say(NARR, "(막다른 길이다. 뒤돌아보지 말고 뒷걸음질로 갈림길까지 돌아가자)");
                    }
                    if (station >= route.floodStart) { stage = Stage.Flood; recorder.MarkSection("구간 3"); StartCoroutine(FloodSequence()); }
                    break;

                case Stage.Flood:
                    if (flooding && !drained && Time.time - floodStartTime >= resonanceDelay && player.Reached(resonanceStone, 2.5f))
                        StartCoroutine(Resonate());
                    // 침수가 실제로 시작된 뒤에만 선택 단계로 (진행값이 튀어도 단계를 건너뛰지 않음)
                    // 모래시계 바로 앞에 왔을 때 하데스가 선택지를 물음 (모래시계가 눈앞에 보이는 자리)
                    // (선택 단계 진입은 위 안전장치가 담당)
                    break;

                case Stage.Choice:
                    // 하데스가 선택지를 다 말하기 전에는 어떤 선택도 되지 않음
                    if (!lost && choiceAsked)
                    {
                        string why = ChoiceAt(player.FeetPosition, out bool wait);
                        if (why != null)
                        {
                            Debug.Log("[OrpheusFlow] 선택 판정: " + (wait ? "기다리기" : "홀로 나아가기") + " (" + why + ") station=" + station.ToString("F1") + " pos=" + player.FeetPosition + " 모래시계까지=" + Flat(player.FeetPosition - HourglassPoint()).ToString("F2") + "m");
                            if (wait) StartCoroutine(WaitSequence()); else ChooseLeave();
                        }
                    }
                    break;

                case Stage.ExitWalk:
                    if (exitOpen && station >= route.exitStart) EnterEpilogue();
                    break;
            }

            if (flooding && water)
            {
                float target = drained ? waterBase : waterBase + floodRise;
                Vector3 p = water.position;
                p.y = Mathf.MoveTowards(p.y, target, Time.deltaTime * (drained ? drainSpeed : floodRiseSpeed));
                water.position = p;
            }
        }

        // ── 회전 경고: 하데스 대사 (붉은 비네트·경고음·진동은 LookBackWarningFX) ─────────
        void UpdateWarning()
        {
            // 하데스 경고 문구는 자막으로 띄우지 않음: 음성(VO-18)·비네트·경고음으로만
            subtitle.SetStatus("");
            // 진동은 LookBackWarningFX가 비프와 같은 박자로 냄
        }

        void OnLookedBack()
        {
            if (lost || stayed) return;
            // 2026-12-07 사용자 결정: 세 번째 결말 '뒤돌아보고 함께 머물기'(VO-22)는 없앰.
            // 선택 지점이나 모래시계 앞에서 기다리다 돌아봐도 평소처럼 그녀를 잃고, 홀로 출구로 나감
            bool atChoice = stage == Stage.Choice || stage == Stage.Waiting;

            lost = true;
            player.Haptic(0.9f, 0.6f);
            subtitle.Clear();
            subtitle.Say(HADES, "너는 그녀를 뒤돌아보았다. 에우리디케는 이제 영원히 지하 세계에 머문다.");
            // 어디서 잃든 VO-19 뒤에 "남은 길을 홀로 가거라"(VO-20)까지 들려줌
            subtitle.Say(HADES, "그녀는 이미 지하 세계에 머물게 되었다. 남은 길을 홀로 가거라.");
            StartCoroutine(ShowLostEurydice());
            if (atChoice)
            {
                // 선택은 끝남: 홀로 걷는 길로. 판정은 끔(이미 잃었으므로)
                // 출구가 가까워 그대로 걸으면 흰빛 전환이 하데스 대사(VO-19, VO-20)를 끊으므로, 대사 동안 멈춰 세운 뒤 출구를 엶
                judge.armed = false;
                stage = Stage.ExitWalk;
                StartCoroutine(HoldThenOpenExit());
            }
        }

        IEnumerator HoldThenOpenExit()
        {
            player.locomotionEnabled = false;
            yield return null;
            yield return WaitSubtitles(0);
            if (stage == Stage.ExitWalk) { player.locomotionEnabled = true; exitOpen = true; }
        }

        IEnumerator ShowLostEurydice()
        {
            if (!eurydice) yield break;
            // 뒤에서 따라오던(또는 넘어져 있던) 그 자리에서 잠깐 마주친 뒤 빛으로 흩어짐
            if (!eurydice.Visible) eurydice.StandAt(player.FeetPosition + player.HeadForwardFlat * 1.5f, false, 0.3f);
            yield return new WaitForSeconds(1.2f);
            eurydice.Vanish();
        }

        IEnumerator StaySequence()
        {
            stayed = true;
            stage = Stage.Epilogue;
            judge.armed = false;
            player.locomotionEnabled = false;
            player.Haptic(0.5f, 0.6f);
            subtitle.Clear();
            if (eurydice) { eurydice.Reveal(); eurydice.Reach(); }
            subtitle.Say(HADES, "너는 뒤를 돌아보는 길을 선택했다. 두 사람은 영원히 이 지하 세계에 함께 머문다.");
            yield return WaitSubtitles(1f);
            recorder.Reveal(endingGaze);
            yield return new WaitForSeconds(epilogueSeconds);
            subtitle.Say(NARR, "(체험이 끝났습니다)", 6f);
            stage = Stage.Finished;
            yield return new WaitForSeconds(5f);
            yield return player.Fade(1f, 2f);
            OrpheusEnding.RollCreditsOnly(this); // 검은 화면 위 크레딧
        }

        IEnumerator FloodSequence()
        {
            if (!lost)
            {
                if (eurydice && !eurydiceFell) { eurydiceFell = true; eurydice.FallBehind(); } // 고정 앵커가 아니라 항상 등 뒤에서 (앵커가 앞에 있으면 눈앞에서 넘어졌음)
                subtitle.Say(EURY, "아아! 잠깐만, 기다려줘!", 3f);
                player.Haptic(0.6f, 0.3f);
            }
            yield return new WaitForSeconds(1f);
            if (stage >= Stage.Choice) yield break; // 그새 모래시계까지 왔으면 침수 연출은 건너뜀 (선택 질문이 우선)
            subtitle.Say(NARR, "(정령들이 다시 차오르고, 벽의 균열에서 물이 쏟아진다)");
            flooding = true;
            floodStartTime = Time.time;
            fogTouched = true;
            float t = 0f;
            while (t < resonanceDelay && !drained)
            {
                t += Time.deltaTime;
                RenderSettings.fogDensity = Mathf.Lerp(fogBase, fogBase * 2.5f, t / resonanceDelay);
                yield return null;
            }
            if (!drained) subtitle.Say(NARR, "(물에 잠기지 않은 바위가, 앞서 연주한 리라의 선율로 울린다. 바위에 손을 얹어 보자)", 7f);
        }

        IEnumerator Resonate()
        {
            drained = true;
            player.Haptic(0.4f, 1f);
            subtitle.Say(NARR, "(선율이 바위에서 울려 나오고, 돌들이 차례로 공명한다. 물이 빠져나간다)");
            float t = 0f, from = RenderSettings.fogDensity;
            if (pathStones != null)
            {
                foreach (var s in pathStones)
                {
                    if (!s) continue;
                    StartCoroutine(Rise(s, 0.35f, 1.2f));
                    yield return new WaitForSeconds(0.35f);
                }
            }
            while (t < 2f) { t += Time.deltaTime; RenderSettings.fogDensity = Mathf.Lerp(from, fogBase, t / 2f); yield return null; }
            subtitle.Say(NARR, "(길 위쪽에서 빛이 새어든다. 최종 출구다)");
            if (!lost)
            {
                subtitle.Say(EURY, "너의 선율이 들려. 나도 함께 따라 부를게.");
                subtitle.Say(NARR, "(뒤에서 에우리디케가 리라 선율을 작게 따라 부르다, 아픈 숨에 끊긴다)", 5f);
            }
        }

        static IEnumerator Rise(Transform s, float height, float seconds)
        {
            Vector3 a = s.position, b = a + Vector3.up * height;
            for (float t = 0f; t < seconds; t += Time.deltaTime) { s.position = Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, t / seconds)); yield return null; }
            s.position = b;
        }

        /// <summary>선택 질문을 시작하는 진행값: 모래시계 1.5m 앞 (모래시계가 없으면 route.choiceStart)</summary>
        float ChoiceTriggerStation()
        {
            if (!waitChoice) return route.choiceStart;
            return Mathf.Max(route.choiceStart, route.Station(waitChoice.position) - 1.5f);
        }

        /// <summary>단계가 바뀔 때마다 기기 로그(adb logcat -s Unity)에 남김: 단계가 꼬이면 어디서 꼬였는지 바로 확인</summary>
        void LogStage()
        {
            if (stage == loggedStage) return;
            Debug.Log("[OrpheusFlow] 단계 " + loggedStage + " → " + stage + " station=" + station.ToString("F1") + " pos=" + player.FeetPosition + " flooding=" + flooding + " drained=" + drained + " lost=" + lost + " choiceAsked=" + choiceAsked + " t=" + Time.time.ToString("F1"));
            loggedStage = stage;
        }

        [Tooltip("홀로 나아가기 판정: 모래시계보다 앞(출구 쪽)에 있으면서 모래시계에서 이만큼(수평, m) 넘게 떨어져야 함. 모래시계 옆에 서 있거나 손을 대러 다가가는 것은 절대 '홀로 나아가기'가 아님")]
        public float leaveDistanceFromHourglass = 3f;
        [Tooltip("홀로 나아가기 판정: 모래시계보다 출구 쪽으로 이만큼(진행값, m) 넘게 지나가야 함")]
        public float leavePastHourglass = 2f;
        [Tooltip("모래시계에 손을 댄 것으로 보는 거리 (손 ↔ 모래시계 중심, m). 모래시계는 받침대 위 높이 0.8m 정도")]
        public float hourglassTouchDistance = 0.55f;
        [Tooltip("이 거리(수평, m) 안에서 A 버튼/오른손 트리거를 누르면 모래시계를 고른 것으로 봄")]
        public float hourglassButtonDistance = 2f;

        Vector3 HourglassPoint() => waitChoice ? waitChoice.position : player.FeetPosition;

        /// <summary>
        /// 선택 판정 (질문이 끝난 뒤 매 프레임). 판정이 없으면 null, 있으면 이유 문자열과 wait(기다리기 여부).
        /// 2026-12-07 원인: 예전엔 '모래시계 진행값 + 2m'만 넘으면 홀로 나아가기였는데, 모래시계는 통로 옆(1.7m)에 있어
        /// 손을 대러 옆으로 다가가기만 해도 진행값이 넘어감 → 모래시계 옆에서 바로 VO-14. 이제 수평 거리로 판정.
        /// </summary>
        string ChoiceAt(Vector3 feet, out bool wait)
        {
            wait = false;
            Vector3 hg = HourglassPoint();
            float flat = Flat(feet - hg);
            // 기다리기: 손이 모래시계에 닿음, 또는 가까이서 버튼
            if (player.IsXR && (Vector3.Distance(player.RightHandPosition, hg) < hourglassTouchDistance || Vector3.Distance(player.LeftHandPosition, hg) < hourglassTouchDistance))
            { wait = true; return "손이 모래시계에 닿음"; }
            if (player.InteractDown && flat < hourglassButtonDistance) { wait = true; return "모래시계 가까이서 버튼"; }
            // 홀로 나아가기: 모래시계보다 출구 쪽 + 모래시계에서 충분히 멀어짐
            bool ahead = route.Station(feet) >= route.Station(hg) + leavePastHourglass; // 출구 쪽으로 2m 넘게 지나감
            if (ahead && flat >= leaveDistanceFromHourglass) return "모래시계를 지나 " + flat.ToString("F1") + "m 떨어짐";
            if (route.Station(feet) >= route.exitStart) return "출구 도달";
            return null;
        }

        void EnterChoice()
        {
            if (stage >= Stage.Choice) return;
            stage = Stage.Choice;
            recorder.MarkSection("선택");
            if (!drained && flooding) { drained = true; }
            if (lost)
            {
                // "남은 길을 홀로 가거라"(VO-20)는 잃는 순간 이미 들려줌 → 여기서 반복하지 않음
                stage = Stage.ExitWalk;
                exitOpen = true;
                return;
            }
            // 하데스가 선택지를 설명하는 동안에는 뒤돌아봄 판정을 쉼 (설명 도중 돌아봐 억울하게 잃는 것 방지)
            judge.armed = false;
            // 설명을 듣는 동안 걷지 못하게 멈춰 세움: 그대로 걸으면 선택지를 듣기 전에 출구에 닿음
            player.locomotionEnabled = false;
            StartCoroutine(AskChoice());
        }

        IEnumerator AskChoice()
        {
            subtitle.Clear();
            subtitle.Say(HADES, "에우리디케가 움직일 수 없는 상황에 처했다.");
            subtitle.Say(HADES, "이렇게 예측할 수 없는 변수가 가득한 것이 인간의 삶이겠지. 그러나 여전히 너의 선택에 달려있다.");
            subtitle.Say(HADES, "그녀가 일어날 수 있을 때까지 사랑의 힘으로 기다릴 것이라면 저 모래시계에 손을 얹어라.");
            subtitle.Say(HADES, "그녀와 작별하고 홀로 나아가겠다면 빛나는 길로 걸어가라.");
            yield return WaitSubtitles(0);
            subtitle.Say(NARR, "(에우리디케를 기다리려면 모래시계에 손을 대고, 홀로 나가려면 빛나는 길로 가세요)", 7f);
            choiceAsked = true;
            if (stage == Stage.Choice && !lost && !stayed)
            {
                player.locomotionEnabled = true;
                judge.Recalibrate(1f);
                judge.armed = true;
            }
        }

        void ChooseLeave()
        {
            if (stage != Stage.Choice || !choiceAsked) return;
            stage = Stage.ExitWalk;
            player.Haptic(0.3f, 0.2f);
            subtitle.Clear();
            subtitle.Say(HADES, "너는 기약 없는 기다림보다 홀로 나아가기를 택했다.");
            subtitle.Say(HADES, "가끔은 소중한 것을 잃기 위한 용기도 필요한 법이라고 인간들에게 들은 것 같은데, 그 마음은 대체 어떤 마음일지.");
            subtitle.Say(HADES, "좋다, 너의 길을 가거라. 나가서는 뒤를 돌아봐도 된다.");
            StartCoroutine(HoldDuringLeaveSpeech());
        }

        /// <summary>
        /// 홀로 나아가기 대사(VO-14, 약 17초) 동안 잠깐 멈춰 세움.
        /// 선택 지점에서 출구까지가 짧아, 그대로 걸으면 흰빛 전환이 대사를 중간에 끊음.
        /// </summary>
        IEnumerator HoldDuringLeaveSpeech()
        {
            player.locomotionEnabled = false;
            yield return WaitSubtitles(0);
            if (stage == Stage.ExitWalk) { player.locomotionEnabled = true; exitOpen = true; }
        }

        IEnumerator WaitSequence()
        {
            if (stage != Stage.Choice || !choiceAsked) yield break;
            stage = Stage.Waiting;
            choseWait = true;
            player.locomotionEnabled = false;
            player.Haptic(0.3f, 0.2f);
            subtitle.Clear();
            subtitle.Say(HADES, "너는 홀로 나아가기보다 기약이 없더라도 사랑하는 이를 기다리기를 택했다.");
            subtitle.Say(HADES, "인간들은 어떻게 이렇게 비이성적인 선택을 하는 건지. 대체 사랑이란 건 무엇이길래.");
            subtitle.Say(HADES, "좋다, 너의 사랑에 힘입어 회복할 에우리디케를 기다려보거라.");
            yield return WaitSubtitles(0);
            yield return new WaitForSeconds(waitSeconds);
            if (stayed || lost) yield break; // 기다리다 뒤돌아봄 → 함께 머물기 결말로 넘어감
            if (eurydice) eurydice.Recover(); // 일어나 다시 뒤에서 따라옴
            subtitle.Say(EURY, "오르페우스, 나를 기다려줘서 고마워.");
            subtitle.Say(EURY, "이제 일어날 수 있을 것 같아. 우리 함께 이곳에서 나가자.");
            yield return WaitSubtitles(0);
            if (stayed || lost) yield break;
            player.locomotionEnabled = true;
            stage = Stage.ExitWalk;
            exitOpen = true;
        }

        void EnterEpilogue()
        {
            stage = Stage.Epilogue;
            judge.armed = false;
            player.armSwingEnabled = false; // 동굴 밖에서는 팔 흔들기 걷기 끔
            if (OrpheusEnding.TakeOver(this)) return; // 새 엔딩: 흰빛 → 그리스 집 침실 → 문구 → 크레딧
            recorder.Reveal(endingGaze);
            StartCoroutine(Epilogue());
        }

        IEnumerator Epilogue()
        {
            if (choseWait && !lost)
            {
                subtitle.Say(EURY, "우리 드디어 온전히 밖으로 나왔어! 나를 뒤돌아봐도 돼, 오르페우스.");
                if (eurydice && reunion) { eurydice.StandAt(reunion.position, false); eurydice.Reach(); }
            }
            else
            {
                subtitle.Say(NARR, "(바깥세상에 발을 디뎠다. 이제 지나온 통로를 뒤돌아보자)");
                // 통로 속을 떠도는 에우리디케의 영혼: 출구에서 뒤돌아봤을 때 보이는 마지막 직선 구간에
                if (eurydice && route && route.IsValid)
                    eurydice.StandAt(route.points[route.points.Length - 2].position, true);
            }
            yield return new WaitForSeconds(epilogueSeconds);
            subtitle.Say(NARR, "(체험이 끝났습니다)", 6f);
            stage = Stage.Finished;
            yield return new WaitForSeconds(5f);
            yield return player.Fade(1f, 2f);
        }

        IEnumerator WaitSubtitles(float extraSeconds)
        {
            while (subtitle.Busy) yield return null;
            if (extraSeconds > 0f) yield return new WaitForSeconds(extraSeconds);
        }

        /// <summary>개발용: 데스크톱에서 Enter로 손잡기 건너뛰기</summary>
        static bool DebugSkip()
        {
            var kb = Keyboard.current;
            return kb != null && kb.enterKey.wasPressedThisFrame;
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    }
}
