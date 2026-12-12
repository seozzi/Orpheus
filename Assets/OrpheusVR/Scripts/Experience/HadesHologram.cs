using OrpheusVR.Hologram;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 하데스 얼굴 2D 홀로그램.
    /// S1(하데스의 방)에서는 방 정면 앵커('Hades apparition ...')에 떠 있고,
    /// 이후에는 하데스 대사가 자막에 나올 때만 플레이어 앞쪽에 나타났다가 말을 마치면 흩어짐.
    /// 자막의 화자가 하데스인 동안 말하기 연출(림·오라 맥동, 입 모양 프레임이 있으면 교체).
    /// OrpheusFlow는 고치지 않고 상태(stage)와 자막 화자만 읽음.
    /// </summary>
    public class HadesHologram : MonoBehaviour
    {
        public OrpheusFlow flow;
        public OrpheusSubtitle subtitle;
        public HologramPresence presence;
        [Tooltip("비우면 flow.hades")]
        public Transform chamberAnchor;
        [Tooltip("앵커에 있던 임시 구체 등을 숨김")]
        public bool hideAnchorRenderers = true;
        public string speakerName = "하데스";

        [Header("크기·위치")]
        [Tooltip("얼굴 쿼드 높이 (m). 쿼드 피벗이 아래쪽이라 앵커가 얼굴 중심이 되도록 내려 줌")]
        public float faceHeight = 1.6f;
        [Header("S1 이후: 말할 때만 앞에 나타남")]
        public float apparitionDistance = 4f;
        [Tooltip("눈높이 기준 얼굴 중심 높이 (m)")]
        public float apparitionHeight = 0.55f;
        public float lingerSeconds = 1.2f;
        public float fadeSeconds = 0.9f;

        float lastSpoke = -99f;
        bool shown, inChamber;

        void Start()
        {
            if (!chamberAnchor && flow) chamberAnchor = flow.hades;
            if (hideAnchorRenderers && chamberAnchor)
                foreach (var r in chamberAnchor.GetComponentsInChildren<Renderer>())
                    if (!r.transform.IsChildOf(transform)) r.enabled = false;
            if (presence) presence.FadeTo(false, 0f);
            if (subtitle) subtitle.SetSpeakerAnchor(speakerName, SpeakerTop);
        }

        /// <summary>하데스 대사 자막 자리: 얼굴 위. 아직 나타나기 전이면 곧 나타날 자리</summary>
        Vector3? SpeakerTop()
        {
            if (!flow) return null;
            bool chamber = flow.stage == OrpheusFlow.Stage.Intro;
            if (shown && chamber == inChamber) return transform.position + Vector3.up * faceHeight;
            Vector3? c = Center(chamber);
            return c.HasValue ? c.Value + Vector3.up * faceHeight * 0.5f : (Vector3?)null;
        }

        void Update()
        {
            if (!flow || !presence) return;
            // 하데스 음성이 실제로 재생 중이면 그 음량으로 입을 맞춤 (자막 시간은 글자 수 비율이라 문장 사이 쉼과 어긋날 수 있음)
            bool voiced = OrpheusAudioCues.Voice2DSpeaker == speakerName;
            bool talking = voiced || (subtitle && subtitle.CurrentSpeaker == speakerName);
            if (talking) lastSpoke = Time.time;
            presence.speaking = talking;
            presence.mouthLevel = voiced ? OrpheusAudioCues.Voice2DLevel : -1f;

            bool chamber = flow.stage == OrpheusFlow.Stage.Intro;
            bool want = chamber || Time.time - lastSpoke < lingerSeconds;

            if (want && (!shown || chamber != inChamber))
            {
                Place(chamber);
                presence.FadeTo(true, fadeSeconds);
            }
            else if (!want && shown) presence.FadeTo(false, fadeSeconds);
            shown = want;
            inChamber = chamber;
        }

        void Place(bool chamber)
        {
            Vector3? center = Center(chamber);
            if (center.HasValue) transform.position = center.Value - Vector3.up * faceHeight * 0.5f;
        }

        Vector3? Center(bool chamber)
        {
            if (chamber && chamberAnchor) return chamberAnchor.position;
            if (flow.player) return flow.player.HeadPosition + flow.player.HeadForwardFlat * apparitionDistance + Vector3.up * apparitionHeight;
            return null;
        }
    }
}
