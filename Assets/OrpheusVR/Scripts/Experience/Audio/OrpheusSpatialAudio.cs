using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// Meta XR Audio 공간 음향(HRTF) 설정 도우미. 프로젝트 Spatializer가 Meta XR Audio일 때 3D 소리에 사용.
    /// - 플러그인 게인(+dB): Unity 볼륨 1 위로 더 키울 수 있음 (0~20dB)
    /// - 음향 시뮬레이션(반사·가림) 끔: 동굴 벽에 가려 직접음이 사라지지 않게
    /// 파라미터는 소리가 재생돼 플러그인이 붙은 뒤에만 먹으므로, 재생 직후와 주기적으로 Apply를 다시 부름.
    /// </summary>
    public static class OrpheusSpatialAudio
    {
        // MetaXRAudioSource.NativeParameterIndex
        const int P_GAIN = 0, P_DISABLE_RFL = 5, P_OCCLUSION_INTENSITY = 17;

        /// <summary>3D 소리를 Meta XR Audio로 공간화하도록 설정 (재생 전 한 번)</summary>
        public static void Setup(AudioSource a, float minDistance, float maxDistance)
        {
            a.spatialBlend = 1f;
            a.spatialize = true;
            a.spatializePostEffects = false;
            a.rolloffMode = AudioRolloffMode.Logarithmic;
            a.minDistance = minDistance;
            a.maxDistance = maxDistance;
            a.dopplerLevel = 0f;
        }

        /// <summary>플러그인 파라미터 적용 (재생 직후, 그리고 가끔 다시)</summary>
        public static void Apply(AudioSource a, float gainDb)
        {
            if (!a || !a.spatialize) return;
            a.SetSpatializerFloat(P_GAIN, Mathf.Clamp(gainDb, 0f, 20f));
            a.SetSpatializerFloat(P_DISABLE_RFL, 1f);
            a.SetSpatializerFloat(P_OCCLUSION_INTENSITY, 0f);
        }
    }
}
