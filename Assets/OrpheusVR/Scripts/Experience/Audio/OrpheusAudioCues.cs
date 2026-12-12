using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OrpheusVR
{
    /// <summary>
    /// 팀이 구한 대사(VO)·효과음(SFX)·배경음(BGM)을 체험 흐름에 연결.
    /// 클립은 Resources/Audio/ 아래에서 이름으로 읽음 (파일이 없으면 조용히 건너뜀 → 나중에 파일만 넣으면 됨).
    ///  - 대사: OrpheusSubtitle에 줄이 뜰 때 그 문장에 맞는 VO를 재생하고, 자막 길이를 음성 길이에 맞춤.
    ///    한 VO가 여러 자막 줄을 덮으면 첫 줄에서 재생하고 글자 수 비율로 시간을 나눔.
    ///  - 효과음·배경음: OrpheusFlow의 공개 상태(stage, lyrePlayed, flooding, drained …)를 보고 반응,
    ///    흐름 코드 안의 몇 곳은 Cue("이름")로 직접 알림.
    ///  - 음량: 파일 자체를 종류별 기준 음량으로 맞춰 둠 (대사 -17 LUFS, 속삭임 -20, 정령 -21,
    ///    효과음 -18~-23, 배경음 -20, 반복음 -24). 아래 볼륨 값은 그 위에서 종류끼리의 비율만 정함.
    /// 씬 파일을 고치지 않도록 OrpheusFlow가 있는 씬에 자동으로 붙음.
    /// </summary>
    public class OrpheusAudioCues : MonoBehaviour
    {
        const string Root = "Audio/";
        const string HADES = "하데스", EURY = "에우리디케", SPIRIT = "정령";

        public static OrpheusAudioCues Instance { get; private set; }

        [Header("연결 (비우면 자동)")]
        public OrpheusFlow flow;

        [Header("볼륨")]
        [Range(0f, 1f)] public float voiceVolume = 1f;
        [Range(0f, 1f)] public float spiritVoiceVolume = 0.8f;
        [Range(0f, 1f)] public float sfxVolume = 0.8f;
        [Range(0f, 1f)] public float bgmVolume = 0.55f;
        [Tooltip("대사가 나올 때 배경음을 줄이는 비율")]
        [Range(0f, 1f)] public float bgmDuckDuringVoice = 0.75f;
        [Tooltip("대사 사이 짧은 틈에는 배경음을 다시 올리지 않음 (초)")]
        public float bgmDuckHold = 1.2f;
        [Tooltip("대사가 시작될 때 배경음을 줄이는 속도 / 대사가 끝난 뒤 다시 올리는 속도 (볼륨/초)")]
        public float bgmDuckDownSpeed = 1.5f, bgmDuckUpSpeed = 0.25f;
        [Range(0f, 1f)] public float warningLoopVolume = 0.9f;
        [Range(0f, 1f)] public float spiritLoopVolume = 0.5f;
        [Tooltip("침실 엔딩에서 창밖 지상 소리(SFX-29) 볼륨")]
        [Range(0f, 1f)] public float surfaceAmbienceVolume = 0.6f;
        [Tooltip("회전 경고 음성(VO-18) 최소 간격 (초)")]
        public float warningVoiceCooldown = 6f;
        [Tooltip("3D 소리에 더하는 공간 음향 게인 (dB)")]
        public float spatialGainDb = 9f;

        // ── 대사 표: 클립 이름 ↔ 그 클립이 덮는 자막 문장 (OrpheusFlow·SpiritChorus의 문장과 글자까지 같아야 함) ──
        enum Timing { Clip, Text }
        class VoiceLine
        {
            public string clip, speaker;
            public string[] texts;
            public Timing timing;
            public AudioClip loaded;
            public int totalChars;
        }

        static readonly VoiceLine[] Lines =
        {
            V("VO/Hades/VO_01_Hades_Greeting", HADES, "잘 왔다, 오르페우스. 불의의 사고로 저승으로 온 너의 아내, 에우리디케를 데리러 왔다고 했지?"),
            V("VO/Hades/VO_02_Hades_Chance", HADES, "너의 아름다운 리라 연주에 탄복했기에 에우리디케를 다시 지상세계로 데려갈 기회를 주겠다. 하지만 이곳 지하 세계에서 마냥 쉽게 탈출할 수 있도록 할 수는 없지."),
            V("VO/Hades/VO_03_Hades_Condition", HADES,
              "지상으로 길을 올라가는 동안, 에우리디케는 네 뒤를 따라갈 것이다. 다만 너는 어떤 일이 있어도 그녀를 뒤돌아봐서는 안 된다.",
              "둘 중 하나라도 지상에 발을 디디지 못한 상태에서 둘이 얼굴을 마주한다면, 에우리디케는 영영 지하 세계에서 빠져나오지 못할 것이다."),
            V("VO/Hades/VO_04_Hades_LookAround", HADES, "자, 아직 여정이 시작되기 전이니 동굴을 둘러보거라. 고개를 천천히 뒤로 돌려보아라."),
            V("VO/Eurydice/VO_05_Eury_HoldHand", EURY, "다시 만나면, 이렇게 내 손을 잡아 줘."),
            V("VO/Hades/VO_06_Hades_Begin", HADES, "이제 시작이다.", "절대 뒤돌아보지 말고 사랑하는 사람을 지키도록. 행운을 빈다."),
            V("VO/Spirits/VO_07_Spirit1", SPIRIT, "그녀가 과연 따라오고 있을까?"),
            V("VO/Spirits/VO_08_Spirit2", SPIRIT, "죽은 자는 다시 살아날 수 없어."),
            V("VO/Spirits/VO_27_01_Spirit_Footsteps", SPIRIT, "발소리가… 들리지 않는데."),
            V("VO/Spirits/VO_27_02_Spirit_Check", SPIRIT, "정말 그녀일까? 확인해 보고 싶지 않아?"),
            V("VO/Spirits/VO_27_03_Spirit_Water", SPIRIT, "물이 차오른다… 그녀는 늦었어."),
            V("VO/Spirits/VO_27_04_Spirit_Tempt", SPIRIT, "돌아봐. 아직 거기 있는지."),
            // VO-25가 "후후"까지 말하므로 웃음만 있는 VO-10은 쓰지 않음
            V("VO/Eurydice/VO_25_Eury_LyrePraise", EURY, "후후, 역시 너의 리라 연주는 아름다워."),
            V("VO/Eurydice/VO_23_Eury_Collapse", EURY, "오르페우스, 길이 무너지고 있어! 뒤로 돌아와!"),
            V("VO/Eurydice/VO_11_Eury_Fall", EURY, "아아! 잠깐만, 기다려줘!"),
            V("VO/Eurydice/VO_26_Eury_HearMelody", EURY, "너의 선율이 들려. 나도 함께 따라 부를게."),
            // 허밍 클립: 허밍을 묘사하는 지문 줄에서 재생 (그녀 쪽에서)
            V("VO/Eurydice/VO_12_Eury_Hum", "", "(뒤에서 에우리디케가 리라 선율을 작게 따라 부르다, 아픈 숨에 끊긴다)"),
            V("VO/Hades/VO_13_Hades_Choice", HADES,
              "에우리디케가 움직일 수 없는 상황에 처했다.",
              "이렇게 예측할 수 없는 변수가 가득한 것이 인간의 삶이겠지. 그러나 여전히 너의 선택에 달려있다.",
              "그녀가 일어날 수 있을 때까지 사랑의 힘으로 기다릴 것이라면 저 모래시계에 손을 얹어라.",
              "그녀와 작별하고 홀로 나아가겠다면 빛나는 길로 걸어가라."),
            V("VO/Hades/VO_14_Hades_EndA", HADES,
              "너는 기약 없는 기다림보다 홀로 나아가기를 택했다.",
              "가끔은 소중한 것을 잃기 위한 용기도 필요한 법이라고 인간들에게 들은 것 같은데, 그 마음은 대체 어떤 마음일지.",
              "좋다, 너의 길을 가거라. 나가서는 뒤를 돌아봐도 된다."),
            V("VO/Hades/VO_15_Hades_EndB", HADES,
              "너는 홀로 나아가기보다 기약이 없더라도 사랑하는 이를 기다리기를 택했다.",
              "인간들은 어떻게 이렇게 비이성적인 선택을 하는 건지. 대체 사랑이란 건 무엇이길래.",
              "좋다, 너의 사랑에 힘입어 회복할 에우리디케를 기다려보거라."),
            V("VO/Hades/VO_22_Hades_EndC", HADES, "너는 뒤를 돌아보는 길을 선택했다. 두 사람은 영원히 이 지하 세계에 함께 머문다."),
            V("VO/Eurydice/VO_16_Eury_Thanks", EURY, "오르페우스, 나를 기다려줘서 고마워.", "이제 일어날 수 있을 것 같아. 우리 함께 이곳에서 나가자."),
            V("VO/Eurydice/VO_17_Eury_Outside", EURY, "우리 드디어 온전히 밖으로 나왔어! 나를 뒤돌아봐도 돼, 오르페우스."),
            V("VO/Hades/VO_19_Hades_Loss", HADES, "너는 그녀를 뒤돌아보았다. 에우리디케는 이제 영원히 지하 세계에 머문다."),
            V("VO/Hades/VO_20_Hades_LossEnd", HADES, "그녀는 이미 지하 세계에 머물게 되었다. 남은 길을 홀로 가거라."),
            // 침실 엔딩: 잠결의 작은 목소리
            V("VO/Eurydice/VO_24_Eury_Sleepy", EURY, "……오르페우스?"),
        };

        static VoiceLine V(string clip, string speaker, params string[] texts) => V(Timing.Clip, clip, speaker, texts);
        static VoiceLine V(Timing timing, string clip, string speaker, params string[] texts)
            => new VoiceLine { clip = clip, speaker = speaker, texts = texts, timing = timing };

        readonly Dictionary<string, (VoiceLine line, int index)> byText = new Dictionary<string, (VoiceLine, int)>();
        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> gained = new List<AudioSource>();

        OrpheusSubtitle subtitle;
        AudioSource voice2D, voice3D, sfx2D, warnBeat, warnDrone, spiritMurmur, spiritFly, surface;
        AudioSource bgmA, bgmB, bgmCurrent;
        float bgmTarget, nextWarningVoice, nextGainApply;
        Coroutine bgmFade;
        bool hooked, notesSwapped, beepChecked, wasLyre, wasGuide, wasFlooding, wasDrained, wasStayed, wasWait, wetSteps;
        OrpheusFootsteps playerSteps;
        AudioClip[] dryStepClips;
        OrpheusFlow.Stage lastStage;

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
            if (Instance) return;
            var f = FindFirstObjectByType<OrpheusFlow>();
            if (!f) return;
            var go = new GameObject("OrpheusAudioCues");
            go.AddComponent<OrpheusAudioCues>().flow = f;
        }

        void Awake() { Instance = this; }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Unhook();
        }

        // ── 흐름 코드에서 부르는 곳 ─────────────────────────────
        /// <summary>흐름의 한 순간을 알림. at이 있으면 그 자리에서 3D로</summary>
        public static void Cue(string name, Vector3? at = null)
        {
            if (Instance) Instance.OnCue(name, at);
        }

        void OnCue(string name, Vector3? at)
        {
            switch (name)
            {
                case "hades_appear":
                    PlaySfx("SFX/SFX_23_Hades", at);
                    PlayBgm("BGM/BGM_02_03_Hades_Tension", 3f);
                    break;
                case "eurydice_appear": PlaySfx("SFX/SFX_24_Eury", at); break;
                case "hand_hold": PlaySfx("SFX/SFX_21_HandHold_On", at); break;
                case "hand_release":
                    PlaySfx("SFX/SFX_21_HandHold_Off", at);
                    PlaySfx("SFX/SFX_22_Transition", null);
                    break;
                case "journey_start": PlaySfx("SFX/SFX_12_GuideLight", at); break;
            }
        }

        // ── 조립 ─────────────────────────────────────────────
        void Start()
        {
            if (!flow) flow = FindFirstObjectByType<OrpheusFlow>();
            if (!flow) { enabled = false; return; }

            foreach (var l in Lines)
            {
                l.loaded = Load(l.clip);
                l.totalChars = 0;
                foreach (var t in l.texts) l.totalChars += t.Length;
                for (int i = 0; i < l.texts.Length; i++) byText[l.texts[i]] = (l, i);
            }

            voice2D = MakeSource("Voice_2D", false, false);
            voice3D = MakeSource("Voice_3D", true, false);
            sfx2D = MakeSource("Sfx_2D", false, false);
            bgmA = MakeSource("BGM_A", false, true);
            bgmB = MakeSource("BGM_B", false, true);
            warnBeat = MakeLoop("Warning_Heartbeat", "SFX/SFX_01_Warning_Heartbeat");
            warnDrone = MakeLoop("Warning_Drone", "SFX/SFX_01_Warning_Drone");
            spiritMurmur = MakeLoop("Spirit_Murmur", "VO/Spirits/VO_09_SpiritMurmur_Loop");
            spiritFly = MakeLoop("Spirit_Fly", "SFX/SFX_10_SpiritFly_Loop");
            surface = MakeLoop("Surface_Ambience", "SFX/SFX_29_Surface_Loop");

            Hook();
            lastStage = flow.stage;
            StartCoroutine(Prewarm());
        }

        // 나중에 처음 쓰일 효과음·배경음을 미리 비동기로 읽어 둠.
        // 쓰는 순간 Resources.Load + 압축 풀기를 하면 그 프레임이 멈춤 (침수 시작 때 끊기던 원인)
        static readonly string[] PrewarmPaths =
        {
            "BGM/BGM_04_Flood", "SFX/Water/SFX_19_Drain", "SFX/SFX_18_Debris", "SFX/SFX_09_StoneTone",
            "SFX/SFX_13_PathReveal", "SFX/SFX_20_StoneRise", "SFX/SFX_02_LossSting", "SFX/SFX_14_Fall",
            "SFX/SFX_11_SpiritVanish", "SFX/SFX_12_GuideLight", "SFX/SFX_21_HandHold_On", "SFX/SFX_21_HandHold_Off",
            "SFX/SFX_22_Transition", "SFX/SFX_23_Hades", "SFX/SFX_24_Eury", "SFX/SFX_25_ChoiceAppear",
            "SFX/SFX_26_ChoiceSelect", "SFX/SFX_28_TrajectoryReveal", "SFX/Lyre/SFX_08_Rock_Motif",
            "SFX/Lyre/SFX_06_Lyre_Note_C1", "SFX/Lyre/SFX_06_Lyre_Note_C2", "SFX/Lyre/SFX_06_Lyre_Note_C3",
            "SFX/Lyre/SFX_06_Lyre_Note_C4", "SFX/Lyre/SFX_06_Lyre_Note_C5", "SFX/Lyre/SFX_06_Lyre_Note_C6",
            "SFX/Lyre/SFX_06_Lyre_Note_C7", "BGM/BGM_02_03_Hades_Tension", "BGM/BGM_05_EndA", "BGM/BGM_06_EndB",
        };

        IEnumerator Prewarm()
        {
            yield return new WaitForSeconds(1f);
            foreach (var path in PrewarmPaths)
            {
                if (cache.ContainsKey(path)) continue;
                var req = Resources.LoadAsync<AudioClip>(Root + path);
                yield return req;
                if (!cache.ContainsKey(path)) cache[path] = req.asset as AudioClip;
            }
            // 물 발걸음: 한 파일을 걸음 단위로 자르는 계산을 미리 (물에 들어가는 순간 하지 않게)
            var water = Load("SFX/Footsteps/SFX_05_Step_Water");
            if (water)
            {
                while (water.loadState == AudioDataLoadState.Loading) yield return null;
                yield return null;
                OrpheusFootsteps.PrewarmSlices(water);
            }
        }

        void Hook()
        {
            if (hooked) return;
            subtitle = flow.subtitle;
            if (subtitle)
            {
                subtitle.LineStarted += OnLineStarted;
                subtitle.Cleared += OnSubtitleCleared;
                subtitle.voiceTiming = VoiceTiming;
                subtitle.hideText = HideText;
            }
            if (flow.judge)
            {
                flow.judge.WarningStarted += OnWarningStarted;
                flow.judge.Confirmed += OnLookBackConfirmed;
            }
            hooked = true;
        }

        void Unhook()
        {
            if (!hooked) return;
            if (subtitle)
            {
                subtitle.LineStarted -= OnLineStarted;
                subtitle.Cleared -= OnSubtitleCleared;
                if (subtitle.voiceTiming == (System.Func<string, string, float, float>)VoiceTiming) subtitle.voiceTiming = null;
                if (subtitle.hideText == (System.Func<string, string, bool>)HideText) subtitle.hideText = null;
            }
            if (flow && flow.judge)
            {
                flow.judge.WarningStarted -= OnWarningStarted;
                flow.judge.Confirmed -= OnLookBackConfirmed;
            }
            hooked = false;
        }

        AudioClip Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (cache.TryGetValue(path, out var c)) return c;
            c = Resources.Load<AudioClip>(Root + path);
            cache[path] = c;
            return c;
        }

        AudioSource MakeSource(string name, bool spatial, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = loop;
            a.dopplerLevel = 0f;
            if (spatial)
            {
                OrpheusSpatialAudio.Setup(a, 1.5f, 20f);
                gained.Add(a);
            }
            else
            {
                a.spatialBlend = 0f;
                a.spatialize = false;
                a.priority = 32;
            }
            return a;
        }

        AudioSource MakeLoop(string name, string clipPath, bool spatial = false)
        {
            var clip = Load(clipPath);
            if (!clip) return null;
            var a = MakeSource(name, spatial, true);
            a.clip = clip;
            a.volume = 0f;
            return a;
        }

        // ── 대사 ─────────────────────────────────────────────
        /// <summary>자막 한 줄이 화면에 머무는 시간. 녹음이 있으면 녹음 길이에 맞춤</summary>
        float VoiceTiming(string speaker, string text, float seconds)
        {
            if (string.IsNullOrEmpty(text) || !byText.TryGetValue(text, out var hit)) return seconds;
            var l = hit.line;
            if (!l.loaded || l.timing == Timing.Text) return seconds;
            float share = l.loaded.length * text.Length / Mathf.Max(1, l.totalChars);
            if (hit.index == l.texts.Length - 1) share += 0.35f; // 마지막 줄 뒤 짧은 숨
            return Mathf.Max(share, 0.8f);
        }

        /// <summary>자막은 띄우지 않음: 인물 대사(하데스·에우리디케·정령)는 음성만, 괄호 지문·조작 안내도 숨김.
        /// 녹음이 없는 인물 대사만 예외로 자막에 남김 (소리 없이 지나가지 않게)</summary>
        bool HideText(string speaker, string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (string.IsNullOrEmpty(speaker)) return true; // 지문·안내
            if (!byText.TryGetValue(text, out var hit)) return false;
            return hit.line.loaded;
        }

        void OnLineStarted(string speaker, string text)
        {
            if (string.IsNullOrEmpty(text) || !byText.TryGetValue(text, out var hit)) return;
            if (hit.index != 0) return; // 여러 줄을 덮는 녹음은 첫 줄에서 한 번만
            var l = hit.line;
            if (!l.loaded) return;

            bool fromEurydice = l.speaker == EURY || l.clip.Contains("Eury_Hum");
            var eury = flow.eurydice;
            if (fromEurydice && eury && eury.actor && (eury.Visible || eury.Following))
            {
                voice3D.Stop();
                voice3D.transform.position = eury.actor.transform.position + Vector3.up * 1.5f;
                voice3D.clip = l.loaded;
                voice3D.volume = voiceVolume;
                voice3D.Play();
                OrpheusSpatialAudio.Apply(voice3D, spatialGainDb);
                StartCoroutine(FollowEurydice(voice3D, l.loaded.length));
            }
            else
            {
                voice2D.Stop();
                voice2D.clip = l.loaded;
                voice2DSpeaker = l.speaker;
                voice2D.volume = l.speaker == SPIRIT ? spiritVoiceVolume : voiceVolume;
                voice2D.Play();
                StartCoroutine(WatchVoice(voice2D, l.loaded));
            }
        }

        /// <summary>기기 진단 (adb logcat -s Unity): 대사가 끝나기 전에 멈추거나 가상화되면 로그</summary>
        IEnumerator WatchVoice(AudioSource a, AudioClip clip)
        {
            Debug.Log("[OrpheusAudioCues] 대사 시작 " + clip.name + " (" + clip.length.ToString("F1") + "s, " + clip.loadState + ")");
            bool warnedVirtual = false;
            while (a && a.clip == clip && a.isPlaying)
            {
                if (a.isVirtual && !warnedVirtual) { warnedVirtual = true; Debug.LogWarning("[OrpheusAudioCues] 대사 가상화(실제 출력 안 됨) " + clip.name + " t=" + a.time.ToString("F1")); }
                yield return null;
            }
            if (a && a.clip == clip && a.time > 0.05f && a.time < clip.length - 0.3f)
                Debug.LogWarning("[OrpheusAudioCues] 대사가 중간에 멈춤 " + clip.name + " t=" + a.time.ToString("F1") + "/" + clip.length.ToString("F1"));
        }

        IEnumerator FollowEurydice(AudioSource a, float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end && a && a.isPlaying)
            {
                var eury = flow.eurydice;
                if (eury && eury.actor) a.transform.position = eury.actor.transform.position + Vector3.up * 1.5f;
                yield return null;
            }
        }

        void OnSubtitleCleared()
        {
            if (voice2D && voice2D.isPlaying) Debug.Log("[OrpheusAudioCues] 자막 Clear로 대사 정지 " + voice2D.clip.name + " t=" + voice2D.time.ToString("F1"));
            if (voice2D) voice2D.Stop();
            if (voice3D) voice3D.Stop();
        }

        bool VoicePlaying => (voice2D && voice2D.isPlaying) || (voice3D && voice3D.isPlaying);

        /// <summary>지금 대사가 나오는 중인지 (사운드스케이프가 배경 앰비언스를 낮출 때 씀)</summary>
        public static bool VoiceActive => Instance && Instance.VoicePlaying;

        readonly float[] levelBuf = new float[256];
        int levelFrame = -1; float levelValue;

        /// <summary>
        /// 지금 2D 대사(하데스 등)를 말하는 인물 이름 (재생 중이 아니면 null). 하데스 입 모양을 실제 음성에 맞추는 데 씀
        /// </summary>
        public static string Voice2DSpeaker => Instance && Instance.voice2D && Instance.voice2D.isPlaying ? Instance.voice2DSpeaker : null;
        string voice2DSpeaker;

        /// <summary>2D 대사의 지금 음량 (0~1 정도, RMS 기반). 한 프레임에 한 번만 계산</summary>
        public static float Voice2DLevel
        {
            get
            {
                var i = Instance;
                if (!i || !i.voice2D || !i.voice2D.isPlaying) return 0f;
                if (i.levelFrame != Time.frameCount)
                {
                    i.levelFrame = Time.frameCount;
                    i.voice2D.GetOutputData(i.levelBuf, 0);
                    float sum = 0f;
                    for (int k = 0; k < i.levelBuf.Length; k++) sum += i.levelBuf[k] * i.levelBuf[k];
                    float rms = Mathf.Sqrt(sum / i.levelBuf.Length) / Mathf.Max(0.05f, i.voice2D.volume);
                    i.levelValue = Mathf.Clamp01(rms * 6f);
                }
                return i.levelValue;
            }
        }

        void OnWarningStarted()
        {
            if (Time.time < nextWarningVoice || VoicePlaying) return;
            var clip = Load("VO/Hades/VO_18_Hades_Warning");
            if (!clip) return;
            nextWarningVoice = Time.time + warningVoiceCooldown;
            sfx2D.PlayOneShot(clip, voiceVolume);
        }

        void OnLookBackConfirmed()
        {
            PlaySfx("SFX/SFX_02_LossSting", null);
            StopWarningLoops();
            if (!flow.stayed) StartCoroutine(EurydiceDissolveSound());
        }

        IEnumerator EurydiceDissolveSound()
        {
            yield return new WaitForSeconds(1.2f); // OrpheusFlow.ShowLostEurydice와 같은 박자
            var eury = flow.eurydice;
            PlaySfx("SFX/SFX_24_Eury", eury && eury.actor ? eury.actor.transform.position : (Vector3?)null);
        }

        // ── 효과음·배경음 ─────────────────────────────────────
        void PlaySfx(string path, Vector3? at, float volumeScale = 1f)
        {
            var clip = Load(path);
            if (!clip) return;
            if (at.HasValue)
            {
                var a = MakeSource("Sfx3D_" + clip.name, true, false);
                gained.Remove(a);
                a.transform.position = at.Value;
                a.minDistance = 2f; a.maxDistance = 30f;
                a.PlayOneShot(clip, sfxVolume * volumeScale);
                OrpheusSpatialAudio.Apply(a, spatialGainDb);
                Destroy(a.gameObject, clip.length + 0.5f);
            }
            else sfx2D.PlayOneShot(clip, sfxVolume * volumeScale);
        }

        void PlayBgm(string path, float fadeSeconds)
        {
            var clip = Load(path);
            if (!clip) return;
            if (bgmCurrent && bgmCurrent.clip == clip && bgmCurrent.isPlaying) return;
            var next = bgmCurrent == bgmA ? bgmB : bgmA;
            var prev = bgmCurrent;
            next.clip = clip;
            next.volume = 0f;
            next.Play();
            bgmCurrent = next;
            bgmTarget = bgmVolume;
            if (bgmFade != null) StopCoroutine(bgmFade);
            bgmFade = StartCoroutine(CrossFade(prev, fadeSeconds));
        }

        void StopBgm(float fadeSeconds)
        {
            if (!bgmCurrent) return;
            var prev = bgmCurrent;
            bgmCurrent = null;
            if (bgmFade != null) StopCoroutine(bgmFade);
            bgmFade = StartCoroutine(CrossFade(prev, fadeSeconds));
        }

        IEnumerator CrossFade(AudioSource prev, float seconds)
        {
            float prevFrom = prev ? prev.volume : 0f;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = t / Mathf.Max(seconds, 0.01f);
                if (prev) prev.volume = Mathf.Lerp(prevFrom, 0f, k);
                if (bgmCurrent) bgmCurrent.volume = Mathf.Lerp(0f, BgmLevel, k);
                yield return null;
            }
            if (prev) { prev.Stop(); prev.volume = 0f; }
            bgmFade = null;
        }

        float lastVoiceTime = -99f;
        float BgmLevel => bgmTarget * (Time.time - lastVoiceTime < bgmDuckHold ? 1f - bgmDuckDuringVoice : 1f);

        void StopWarningLoops()
        {
            if (warnBeat) { warnBeat.volume = 0f; warnBeat.Stop(); }
            if (warnDrone) { warnDrone.volume = 0f; warnDrone.Stop(); }
        }

        void Update()
        {
            if (!flow) return;
            if (!hooked) Hook();
            SwapLyreNotes();
            if (!beepChecked)
            {
                // LookBackWarningFX는 OrpheusFlow.Start에서 붙음. 삐삐 비프는 심장박동 루프와 함께 유지 (진동과 같은 박자)
                var warnFx = flow.GetComponent<LookBackWarningFX>();
                if (warnFx) beepChecked = true;
            }

            var judge = flow.judge;
            UpdateWarningLoops(judge);
            UpdateSpiritLoops();
            UpdateWaterSteps();

            // 배경음 덕킹 (페이드 중이 아닐 때)
            if (VoicePlaying) lastVoiceTime = Time.time;
            if (bgmFade == null && bgmCurrent)
            {
                float level = BgmLevel;
                float speed = level < bgmCurrent.volume ? bgmDuckDownSpeed : bgmDuckUpSpeed; // 대사엔 빨리 줄이고, 끝나면 천천히 올림
                bgmCurrent.volume = Mathf.MoveTowards(bgmCurrent.volume, level, Time.deltaTime * speed);
            }

            // 리라 연주 → 정령이 순식간에 조용해짐
            if (flow.lyrePlayed && !wasLyre) PlaySfx("SFX/SFX_11_SpiritVanish", null);
            wasLyre = flow.lyrePlayed;

            // 갈림길: 다른 길이 밝혀짐
            if (flow.guideShown && !wasGuide)
                PlaySfx("SFX/SFX_13_PathReveal", flow.alternateGuide ? flow.alternateGuide.transform.position : (Vector3?)null);
            wasGuide = flow.guideShown;

            // 구간3 시작: 그녀가 넘어짐 (뒤쪽에서)
            if (flow.stage == OrpheusFlow.Stage.Flood && lastStage != OrpheusFlow.Stage.Flood && !flow.lost)
                PlaySfx("SFX/SFX_14_Fall", flow.eurydice ? flow.eurydice.FallPointBehind() : flow.eurydiceFall ? flow.eurydiceFall.position : (Vector3?)null);

            // 침수 시작: 낙석, 홍수 배경음 (균열·물소리는 OrpheusFlood가 SFX-15/16/17로 냄)
            if (flow.flooding && !wasFlooding)
            {
                StartCoroutine(Delayed(1.2f, () => PlaySfx("SFX/SFX_18_Debris", flow.player ? flow.player.HeadPosition + flow.player.HeadForwardFlat * 3f + Vector3.up * 2f : (Vector3?)null, 0.8f)));
                PlayBgm("BGM/BGM_04_Flood", 2f);
            }
            wasFlooding = flow.flooding;

            // 공명 → 돌이 솟고 물이 빠짐
            if (flow.drained && !wasDrained && flow.flooding)
            {
                Vector3? stone = flow.resonanceStone ? flow.resonanceStone.position : (Vector3?)null;
                PlaySfx("SFX/SFX_20_StoneRise", stone);
                PlaySfx("SFX/SFX_09_StoneTone", stone, 0.8f);                        // 돌 공명 톤
                StartCoroutine(Delayed(0.8f, () => PlaySfx("SFX/Water/SFX_19_Drain", null))); // 물 빠짐 (사방에서)
                StopBgm(6f);
            }
            wasDrained = flow.drained;

            // S3: 선택지 등장 / 선택
            if (flow.stage == OrpheusFlow.Stage.Choice && lastStage != OrpheusFlow.Stage.Choice && !flow.lost)
            {
                PlaySfx("SFX/SFX_23_Hades", null, 0.6f);
                StartCoroutine(Delayed(1.5f, () => PlaySfx("SFX/SFX_25_ChoiceAppear", ChoiceCenter())));
            }
            if (lastStage == OrpheusFlow.Stage.Choice && !flow.lost && !flow.stayed
                && (flow.stage == OrpheusFlow.Stage.Waiting || flow.stage == OrpheusFlow.Stage.ExitWalk))
            {
                PlaySfx("SFX/SFX_26_ChoiceSelect", null);
                if (flow.stage == OrpheusFlow.Stage.ExitWalk) PlayBgm("BGM/BGM_05_EndA", 3f); // 파일이 들어오면 재생
            }
            if (flow.choseWait && !wasWait) PlayBgm("BGM/BGM_06_EndB", 3f);
            wasWait = flow.choseWait;

            // 뒤돌아보고 함께 남기: 하데스 대사 뒤 궤적이 그려짐
            if (flow.stayed && !wasStayed) StartCoroutine(StayTrajectorySound());
            wasStayed = flow.stayed;

            // 출구: 엔딩이 자체 음악을 씀
            if (flow.stage == OrpheusFlow.Stage.Epilogue && lastStage != OrpheusFlow.Stage.Epilogue && !flow.stayed) StopBgm(4f);
            // 침실: 동굴 잔향 대신 창밖 새·바람·잎 소리가 천천히 들어옴
            SetLoop(surface, flow.stage == OrpheusFlow.Stage.Epilogue && !flow.stayed, surfaceAmbienceVolume, 1f, 0.15f);

            lastStage = flow.stage;

            if (Time.unscaledTime >= nextGainApply)
            {
                nextGainApply = Time.unscaledTime + 0.5f;
                foreach (var a in gained) if (a && a.isPlaying) OrpheusSpatialAudio.Apply(a, spatialGainDb);
            }
        }

        Vector3? ChoiceCenter()
        {
            if (flow.waitChoice && flow.leaveChoice) return (flow.waitChoice.position + flow.leaveChoice.position) * 0.5f;
            return null;
        }

        IEnumerator StayTrajectorySound()
        {
            yield return null;
            while (subtitle && subtitle.Busy) yield return null;
            yield return new WaitForSeconds(1f); // OrpheusFlow.StaySequence: WaitSubtitles(1) 뒤 궤적
            PlaySfx("SFX/SFX_28_TrajectoryReveal", null);
            StopBgm(6f);
        }

        static IEnumerator Delayed(float seconds, System.Action a)
        {
            yield return new WaitForSeconds(seconds);
            a();
        }

        void UpdateWarningLoops(LookBackJudge judge)
        {
            if (!warnBeat && !warnDrone) return;
            bool on = judge && judge.armed && judge.IsWarning && !flow.lost && !flow.stayed;
            float w = on ? Mathf.Max(judge.Warning01, judge.Hold01) : 0f;
            SetLoop(warnBeat, on, warningLoopVolume * Mathf.Lerp(0.45f, 1f, w), Mathf.Lerp(1f, 1.5f, w), 6f);
            SetLoop(warnDrone, on, warningLoopVolume * 0.6f * Mathf.Lerp(0.3f, 1f, w), Mathf.Lerp(0.95f, 1.15f, w), 6f);
        }

        void UpdateSpiritLoops()
        {
            bool flood = flow.stage == OrpheusFlow.Stage.Flood && flow.flooding && !flow.drained;
            bool on = !flow.stayed && ((flow.stage == OrpheusFlow.Stage.Passage && !flow.lyrePlayed) || flood);
            float fade = flow.lyrePlayed && !flood ? 3f : 0.8f; // 리라: 빠르게 잠잠해짐
            SetLoop(spiritMurmur, on, spiritLoopVolume, 1f, fade);
            SetLoop(spiritFly, on, spiritLoopVolume * 0.8f, 1f, fade);
        }

        /// <summary>반복 소리를 켜고 끔 (볼륨을 부드럽게)</summary>
        static void SetLoop(AudioSource a, bool on, float volume, float pitch, float fadePerSecond)
        {
            if (!a) return;
            if (on && !a.isPlaying) { a.volume = 0f; a.time = Random.Range(0f, a.clip.length * 0.5f); a.Play(); }
            a.volume = Mathf.MoveTowards(a.volume, on ? volume : 0f, Time.deltaTime * fadePerSecond);
            a.pitch = Mathf.MoveTowards(a.pitch, pitch, Time.deltaTime * 2f);
            if (!on && a.isPlaying && a.volume <= 0.001f) a.Stop();
        }

        /// <summary>사운드스케이프의 합성 리라 단음을 녹음한 단음(SFX-06)으로, 바위 선율을 SFX-08로 교체</summary>
        void SwapLyreNotes()
        {
            // 사운드스케이프도 씬 로드 직후 자동으로 붙으므로 처음 몇 초만, 0.5초 간격으로 찾음
            if (notesSwapped || Time.time > 10f || Time.frameCount % 30 != 0) return;
            var scape = FindFirstObjectByType<OrpheusSoundscape>();
            if (!scape) return;
            notesSwapped = true;
            var notes = new List<AudioClip>();
            for (int i = 1; i <= 7; i++)
            {
                var c = Load("SFX/Lyre/SFX_06_Lyre_Note_C" + i);
                if (c) notes.Add(c);
            }
            if (notes.Count > 0) scape.lyreNotes = notes.ToArray();
            var motif = Load("SFX/Lyre/SFX_08_Rock_Motif"); // 물이 찰 때 바위가 울리는 선율 (SFX-08)
            if (motif) scape.lyreStoneMelody = motif;
        }

        /// <summary>물이 차 있는 동안 내 발소리를 물속 발소리(SFX-05)로</summary>
        void UpdateWaterSteps()
        {
            bool wet = flow.flooding && !flow.drained;
            if (wet == wetSteps) return;
            wetSteps = wet; // 바뀔 때만 한 번 처리
            var water = Load("SFX/Footsteps/SFX_05_Step_Water");
            if (!water) return;
            if (!playerSteps)
                foreach (var fs in FindObjectsByType<OrpheusFootsteps>(FindObjectsSortMode.None))
                    if (fs.player) { playerSteps = fs; break; }
            if (!playerSteps) return;
            if (wet) { dryStepClips = playerSteps.clips; playerSteps.clips = new[] { water }; }
            else if (dryStepClips != null) playerSteps.clips = dryStepClips;
            playerSteps.BuildSteps();
        }
    }
}
