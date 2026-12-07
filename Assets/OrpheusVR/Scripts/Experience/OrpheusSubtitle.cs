using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 대사 자막 (대사 음성 VO가 들어오기 전 임시 + 이후 자막용).
    /// 자리 두 가지 (헤드셋·데스크톱 공통):
    ///  - 화자 근처: SetSpeakerAnchor로 위치를 알려 준 화자(하데스·에우리디케)가 시야 안에 있으면
    ///    그 머리 위 월드 공간에 고정 (화자 쪽 방향 그대로, 너무 멀면 같은 방향으로 당겨 와 읽기 쉬운 거리·크기).
    ///  - 정면: 정령, 괄호 지문·안내, 경고 문구, 그리고 화자가 시야 밖(예: 등 뒤의 에우리디케)일 때.
    ///    시야 아래쪽 앞에서 머리를 천천히 따라옴.
    /// Say()로 줄을 쌓으면 순서대로 보여 줌. 모든 대사(하데스·에우리디케·정령·안내)가 여기로 나오고,
    /// 녹음된 대사가 있는 줄은 OrpheusAudioCues가 LineStarted에서 음성을 재생하고 voiceTiming으로 길이를 맞춤.
    /// 화자 이름은 색으로 구분하고, 지금 말하는 화자(CurrentSpeaker)는 홀로그램의 말하기 연출이 읽음.
    /// </summary>
    public class OrpheusSubtitle : MonoBehaviour
    {
        public OrpheusPlayer player;
        public float distance = 1.6f;
        public float dropBelowEye = 0.35f;
        public float followSpeed = 2.5f;
        public float characterSize = 0.012f;
        [Tooltip("한 줄 최대 글자 수 (자동 줄바꿈)")]
        public int wrap = 24;

        [Header("화자 색")]
        public Color hadesColor = new Color(1f, .62f, .38f);
        public Color eurydiceColor = new Color(.6f, .95f, .9f);
        public Color spiritColor = new Color(.74f, .7f, .9f);
        public Color narrationColor = new Color(.78f, .8f, .8f);

        [Header("화자 근처에 띄우기")]
        [Tooltip("화자 머리 위 여백 (m)")]
        public float anchorGap = 0.2f;
        [Tooltip("화자가 이보다 멀면 같은 방향으로 이 거리까지 당겨 옴 (m)")]
        public float maxAnchorDistance = 3f;
        public float minAnchorDistance = 1.2f;
        [Tooltip("화자가 머리 정면에서 수평으로 이 각도 안에 들어오면 화자 근처에 띄움")]
        public float anchorEnterAngle = 50f;
        [Tooltip("이 각도를 넘어서면 정면으로 돌아옴 (깜빡임 방지용 여유)")]
        public float anchorExitAngle = 70f;
        [Tooltip("올려다보는 최대 각도 (목 편하게)")]
        public float maxElevation = 22f;

        /// <summary>지금 화면에 나온 대사의 화자 (없으면 빈 문자열)</summary>
        public string CurrentSpeaker { get; private set; } = "";

        struct Line { public string speaker, text; public float seconds; }
        readonly Queue<Line> queue = new Queue<Line>();
        TextMesh mesh;
        Transform holder;
        string current = "", status = "";
        float until;
        readonly Dictionary<string, System.Func<Vector3?>> anchors = new Dictionary<string, System.Func<Vector3?>>();
        bool anchored, newLine;

        public bool Busy => queue.Count > 0 || Time.time < until;

        /// <summary>자막 한 줄이 화면에 뜰 때 (화자, 문장). 대사 음성(OrpheusAudioCues)이 여기서 재생</summary>
        public event System.Action<string, string> LineStarted;
        /// <summary>Clear()로 대사가 끊길 때</summary>
        public event System.Action Cleared;
        /// <summary>(화자, 문장, 기본 시간) → 실제 시간. 녹음된 음성이 있으면 그 길이에 맞춤</summary>
        public System.Func<string, string, float, float> voiceTiming;
        /// <summary>(화자, 문장) → true면 글자는 띄우지 않음 (녹음 음성만). 화자(CurrentSpeaker)·시간·LineStarted는 그대로</summary>
        public System.Func<string, string, bool> hideText;

        void Start()
        {
            mesh = OrpheusText.Create(transform, "Subtitle (world)", characterSize, TextAnchor.MiddleCenter);
            holder = mesh.transform;
            mesh.color = new Color(.92f, .96f, .94f);
        }

        /// <summary>대사 한 줄 추가. seconds 0이면 글자 수로 자동 계산</summary>
        public void Say(string speaker, string text, float seconds = 0f)
        {
            if (seconds <= 0f) seconds = Mathf.Clamp(1.2f + text.Length * 0.09f, 2.2f, 9f);
            if (voiceTiming != null) seconds = voiceTiming(speaker, text, seconds);
            queue.Enqueue(new Line { speaker = speaker, text = text, seconds = seconds });
        }

        /// <summary>
        /// 이 화자의 대사를 화자 근처에 띄움. speakerTop은 화자 머리 꼭대기 월드 위치 (안 보이면 null → 정면).
        /// null을 넘기면 등록 해제.
        /// </summary>
        public void SetSpeakerAnchor(string speaker, System.Func<Vector3?> speakerTop)
        {
            if (string.IsNullOrEmpty(speaker)) return;
            if (speakerTop == null) anchors.Remove(speaker); else anchors[speaker] = speakerTop;
        }

        public void Clear() { queue.Clear(); until = 0f; current = ""; CurrentSpeaker = ""; Cleared?.Invoke(); }

        /// <summary>대사와 별개로 짧게 띄우는 상태 문구 (경고 등). 빈 문자열이면 지움</summary>
        public void SetStatus(string s) { status = s ?? ""; }

        void LateUpdate()
        {
            if (Time.time >= until)
            {
                if (queue.Count > 0)
                {
                    var l = queue.Dequeue();
                    current = hideText != null && hideText(l.speaker, l.text) ? "" : Format(l.speaker, l.text);
                    CurrentSpeaker = l.speaker ?? "";
                    until = Time.time + l.seconds;
                    newLine = true;
                    LineStarted?.Invoke(CurrentSpeaker, l.text);
                }
                else { current = ""; CurrentSpeaker = ""; }
            }
            if (!mesh || !player) return;
            string shown = string.IsNullOrEmpty(status) ? current : (string.IsNullOrEmpty(current) ? status : current + "\n\n" + status);
            mesh.text = shown;

            Vector3 head = player.HeadPosition, fwd = player.HeadForwardFlat;
            Vector3 front = head + fwd * distance - Vector3.up * dropBelowEye;
            Vector3 target = front;
            float scale = 1f;
            bool wasAnchored = anchored;
            anchored = false;
            // 경고 문구가 떠 있거나 지문·정령이면 정면. 화자 위치를 아는 경우만 화자 근처
            if (string.IsNullOrEmpty(status) && !string.IsNullOrEmpty(current) && anchors.TryGetValue(CurrentSpeaker, out var top))
            {
                Vector3? p = top();
                if (p.HasValue)
                {
                    Vector3 to = p.Value + Vector3.up * anchorGap - head;
                    Vector3 flat = to; flat.y = 0f;
                    float yaw = flat.sqrMagnitude > 1e-4f ? Vector3.Angle(fwd, flat) : 0f;
                    if (yaw < (wasAnchored && !newLine ? anchorExitAngle : anchorEnterAngle))
                    {
                        float dist = to.magnitude;
                        Vector3 dir = to / Mathf.Max(dist, 1e-4f);
                        float hd = Mathf.Max(flat.magnitude, 1e-3f);
                        float elev = Mathf.Atan2(to.y, hd) * Mathf.Rad2Deg;
                        if (elev > maxElevation) dir = (flat / hd * Mathf.Cos(maxElevation * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(maxElevation * Mathf.Deg2Rad)).normalized;
                        float d = Mathf.Clamp(dist, minAnchorDistance, maxAnchorDistance);
                        target = head + dir * d;
                        scale = d / Mathf.Max(distance, 0.1f); // 정면 자막과 같은 겉보기 크기
                        anchored = true;
                    }
                }
            }

            // 새 대사는 제자리에 바로, 같은 대사 중 자리 바뀜(시야 안팎)은 부드럽게
            float speed = anchored != wasAnchored ? followSpeed * 2.5f : followSpeed;
            float k = 1f - Mathf.Exp(-speed * Time.deltaTime);
            bool snap = newLine || Vector3.Distance(holder.position, target) > 4f;
            holder.position = snap ? target : Vector3.Lerp(holder.position, target, k);
            holder.localScale = snap ? Vector3.one * scale : Vector3.Lerp(holder.localScale, Vector3.one * scale, k);
            newLine = false;
            Vector3 look = holder.position - head; look.y = 0f;
            if (look.sqrMagnitude > 1e-4f) holder.rotation = Quaternion.LookRotation(look);
        }

        string Format(string speaker, string text)
        {
            string body = Wrap(text);
            if (string.IsNullOrEmpty(speaker)) return Colored(narrationColor, body);
            Color c = speaker == "하데스" ? hadesColor : speaker == "에우리디케" ? eurydiceColor : speaker == "정령" ? spiritColor : Color.white;
            if (speaker == "정령") body = "<i>" + body + "</i>";
            return Colored(c, speaker) + "\n" + body;
        }

        static string Colored(Color c, string s) => "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + s + "</color>";

        string Wrap(string s)
        {
            if (wrap <= 0 || s.Length <= wrap) return s;
            var sb = new System.Text.StringBuilder();
            int count = 0;
            foreach (string word in s.Split(' '))
            {
                if (count > 0 && count + word.Length > wrap) { sb.Append('\n'); count = 0; }
                else if (count > 0) { sb.Append(' '); count++; }
                sb.Append(word); count += word.Length;
            }
            return sb.ToString();
        }
    }
}
