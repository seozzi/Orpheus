using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 전체 소리 최종 증폭 (AudioListener와 같은 오브젝트에 붙음). Unity 볼륨은 1이 최대라
    /// 퀘스트 스피커에서 너무 작게 들리는 것을 마지막 단계에서 키우고, 찢어지지 않게 부드럽게 눌러 줌(소프트 리미터).
    /// OrpheusSoundscape가 리스너에 자동으로 붙임.
    /// </summary>
    [RequireComponent(typeof(AudioListener))]
    public class OrpheusMasterGain : MonoBehaviour
    {
        [Tooltip("전체 증폭 (dB). 12dB = 약 4배")]
        [Range(0f, 24f)] public float gainDb = 12f;

        volatile float gain = 4f;

        void OnValidate() { gain = Mathf.Pow(10f, gainDb / 20f); }
        void Awake() { gain = Mathf.Pow(10f, gainDb / 20f); }

        // 오디오 스레드: 키운 뒤 tanh 소프트 클립 (±1을 넘지 않게)
        void OnAudioFilterRead(float[] data, int channels)
        {
            float g = gain;
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i] * g;
                // 빠른 tanh 근사: x(27+x²)/(27+9x²), |x|≤3에서 충분히 정확, 그 밖은 ±1
                if (x > 3f) x = 1f;
                else if (x < -3f) x = -1f;
                else { float x2 = x * x; x = x * (27f + x2) / (27f + 9f * x2); }
                data[i] = x;
            }
        }
    }
}
