using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 퀘스트에서 앱 소리가 통째로 안 들리던 문제 대응.
    /// Unity가 VR 포커스를 받기 직전에 오디오 출력 스트림을 열면 Horizon OS가 그 스트림을 음소거(appOps)하고
    /// 포커스를 받은 뒤에도 풀지 않음 (adb dumpsys audio: mutedState:appOps, 24000Hz).
    /// → 포커스를 받을 때마다 잠깐 뒤 오디오 출력을 48kHz로 새로 열고, 재생 중이던 소리를 같은 위치에서 다시 재생.
    /// 퀘스트 빌드에서만 동작 (에디터·PC는 그대로). 씬 수정 없이 스스로 붙음.
    /// </summary>
    public class OrpheusAudioRefocus : MonoBehaviour
    {
        const int TargetSampleRate = 48000;
        const float Delay = 0.5f;

        Coroutine pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var go = new GameObject("OrpheusAudioRefocus");
            DontDestroyOnLoad(go);
            go.AddComponent<OrpheusAudioRefocus>();
#endif
        }

        void OnEnable() { OVRManager.InputFocusAcquired += OnFocus; }
        void OnDisable() { OVRManager.InputFocusAcquired -= OnFocus; }

        void OnApplicationFocus(bool focus) { if (focus) OnFocus(); }

        void OnFocus()
        {
            if (pending != null) StopCoroutine(pending);
            pending = StartCoroutine(ResetAfterDelay());
        }

        IEnumerator ResetAfterDelay()
        {
            yield return new WaitForSecondsRealtime(Delay);
            pending = null;
            ReopenAudio();
        }

        struct Snap { public AudioSource source; public float time; }

        static void ReopenAudio()
        {
            var playing = new List<Snap>();
            foreach (var a in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (a && a.isPlaying && a.clip) playing.Add(new Snap { source = a, time = a.time });

            var cfg = AudioSettings.GetConfiguration();
            int before = cfg.sampleRate;
            cfg.sampleRate = TargetSampleRate;
            bool ok = AudioSettings.Reset(cfg);

            int restored = 0;
            foreach (var s in playing)
            {
                if (!s.source) continue;
                s.source.Play();
                if (s.time > 0f && s.time < s.source.clip.length) s.source.time = s.time;
                restored++;
            }
            Debug.Log("[OrpheusAudioRefocus] 오디오 출력 다시 열기 " + (ok ? "성공" : "실패") + ": " + before + "Hz → "
                      + AudioSettings.GetConfiguration().sampleRate + "Hz, 다시 재생한 소리 " + restored + "개");
        }
    }
}
