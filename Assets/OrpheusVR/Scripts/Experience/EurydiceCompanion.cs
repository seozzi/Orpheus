using System.Collections;
using System.Collections.Generic;
using OrpheusVR.Hologram;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 에우리디케 2D 홀로그램(EurydiceHologramActor, 상준 v2)을 VR 흐름(OrpheusFlow)에 연결.
    /// 등장·동행(플레이어가 지나온 길을 일정 거리 뒤에서 따라옴)·넘어짐·회복·소멸을 담당.
    /// 뒤돌아보기 판정은 하지 않음 (LookBackJudge가 단독 담당).
    /// </summary>
    public class EurydiceCompanion : MonoBehaviour
    {
        public EurydiceHologramActor actor;
        public OrpheusPlayer player;
        public OrpheusRoute route;

        [Header("동행")]
        [Tooltip("플레이어 뒤 거리 (m, 지나온 길 기준)")]
        public float followDistance = 2.5f;
        public float followSpeed = 1.7f;
        [Tooltip("궤적 점 간격 (m)")]
        public float trailStep = 0.2f;
        public float ghostOpacity = 0.45f;

        public bool Following { get; private set; }
        /// <summary>값이 있으면 지나온 길 대신 플레이어 발에서 이 방향(수평)으로 followDistance 떨어진 곳에 섬. 뒷걸음질 동안 등 뒤에 있게 (ForkCollapse)</summary>
        [System.NonSerialized] public Vector3? behindOverride;
        public bool Visible => actor && actor.IsVisible;
        /// <summary>값이 있으면 따라오지 않고 이 자리로 가서 기다림 (갈림길에서 플레이어가 앞뒤로 오갈 때 옆을 지나가지 않게, ForkCollapse)</summary>
        [System.NonSerialized] public Vector3? waitAt;

        /// <summary>대기를 끝내고, 대기 자리에서부터 플레이어가 지나온 쪽으로 다시 따라오기 시작</summary>
        public void ReleaseWait(Vector3? via = null)
        {
            if (!waitAt.HasValue) return;
            waitAt = null;
            trail.Clear();
            if (actor) trail.Add(actor.transform.position);
            if (via.HasValue) trail.Add(via.Value);
            if (player) trail.Add(player.FeetPosition);
        }

        readonly List<Vector3> trail = new List<Vector3>();
        Coroutine routine;

        [Tooltip("에우리디케 대사 자막 (비우면 찾음). 그녀가 시야 안에 있을 때만 머리 위에 뜨고, 등 뒤면 정면")]
        public OrpheusSubtitle subtitle;
        public string speakerName = "에우리디케";

        void Start()
        {
            Hide(0f);
            if (!subtitle) subtitle = FindFirstObjectByType<OrpheusSubtitle>();
            if (subtitle) subtitle.SetSpeakerAnchor(speakerName, SpeakerTop);
        }

        Vector3? SpeakerTop()
        {
            if (!actor || !actor.IsVisible) return null;
            float h = actor.CurrentPose == EurydiceHologramActor.Pose.Fallen ? actor.fallenHeight : actor.standingHeight;
            return actor.transform.position + Vector3.up * h;
        }

        void Update()
        {
            if (!Following || !actor || !player) return;
            Vector3 feet = player.FeetPosition;
            if (trail.Count == 0 || (trail[trail.Count - 1] - feet).sqrMagnitude > trailStep * trailStep) trail.Add(feet);
            if (trail.Count > 500) trail.RemoveRange(0, 100);

            if (waitAt.HasValue)
            {
                trail.Clear(); // 대기 중에는 지나온 길을 쌓지 않음 (풀리면 대기 자리에서 새로 시작)
                actor.SetFeet(Vector3.MoveTowards(actor.transform.position, waitAt.Value, followSpeed * 1.5f * Time.deltaTime));
                return;
            }
            if (behindOverride.HasValue)
            {
                // 뒷걸음질 동안에는 길을 되짚지 않고 등 뒤에 붙어 같이 물러남. 끝나면 지나온 길을 새로 시작
                Vector3 behind = feet + behindOverride.Value * followDistance;
                trail.Clear(); trail.Add(behind); trail.Add(feet);
                actor.SetFeet(Vector3.MoveTowards(actor.transform.position, behind, followSpeed * 1.5f * Time.deltaTime));
                return;
            }
            Vector3 target = trail[0];
            float length = 0f;
            for (int i = trail.Count - 1; i > 0; i--)
            {
                float d = Vector3.Distance(trail[i], trail[i - 1]);
                if (length + d >= followDistance) { target = Vector3.Lerp(trail[i], trail[i - 1], (followDistance - length) / Mathf.Max(d, 0.001f)); break; }
                length += d;
            }
            actor.SetFeet(Vector3.MoveTowards(actor.transform.position, target, followSpeed * Time.deltaTime));
        }

        void Run(IEnumerator r)
        {
            if (routine != null) StopCoroutine(routine);
            routine = r != null ? StartCoroutine(r) : null;
        }

        /// <summary>즉시(또는 디졸브로) 숨김. 동행 중지</summary>
        public void Hide(float seconds = 0.5f)
        {
            if (!actor) return;
            Following = false;
            Run(null);
            if (seconds <= 0f) { actor.CancelFade(); actor.SetDissolve(1f); }
            else actor.Fade(false, seconds);
        }

        /// <summary>from에서 디졸브로 나타나 to까지 걸어옴 (S1 등장)</summary>
        public void Appear(Vector3 from, Vector3 to, float walkSeconds = 1.5f)
        {
            if (!actor) return;
            Following = false;
            actor.SetOpacity(1f);
            actor.SetPose(EurydiceHologramActor.Pose.Standing);
            actor.SetFeet(from);
            actor.Fade(true);
            Run(Walk(from, to, walkSeconds));
        }

        /// <summary>
        /// from에서 나타나 to까지 스르르 미끄러지듯 다가옴 (S1: 플레이어가 아직 걷는 법을 모르므로 그녀가 다가옴).
        /// 다 다가올 때까지 걸리는 시간(초)을 돌려줌
        /// </summary>
        public float Approach(Vector3 from, Vector3 to, float speed = 0.85f, float minSeconds = 2.2f, float maxSeconds = 6f)
        {
            if (!actor) return 0f;
            Following = false;
            actor.SetOpacity(1f);
            actor.SetPose(EurydiceHologramActor.Pose.Standing);
            actor.SetFeet(from);
            actor.Fade(true);
            Vector3 d = to - from; d.y = 0f;
            float seconds = Mathf.Clamp(d.magnitude / Mathf.Max(speed, 0.05f), minSeconds, maxSeconds);
            Run(Glide(from, to, seconds, 0.35f));
            return seconds + 0.35f;
        }

        IEnumerator Glide(Vector3 a, Vector3 b, float seconds, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay); // 디졸브로 모습이 잡힌 뒤 움직임
            for (float t = 0f; t < seconds; t += Time.deltaTime) { actor.SetFeet(Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, t / seconds))); yield return null; }
            actor.SetFeet(b);
            routine = null;
        }

        IEnumerator Walk(Vector3 a, Vector3 b, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) { actor.SetFeet(Vector3.Lerp(a, b, t / seconds)); yield return null; }
            actor.SetFeet(b);
            routine = null;
        }

        /// <summary>플레이어 바로 뒤(통로 반대 방향)에 서서 따라오기 시작</summary>
        public void StartFollowing(float fadeSeconds = 0.6f)
        {
            if (!actor || !player) return;
            Run(null);
            actor.SetOpacity(1f);
            actor.SetPose(EurydiceHologramActor.Pose.Standing);
            Vector3 back = route ? route.Tangent(player.FeetPosition) : player.HeadForwardFlat;
            actor.SetFeet(player.FeetPosition - back * followDistance);
            trail.Clear();
            trail.Add(actor.transform.position);
            trail.Add(player.FeetPosition);
            Following = true;
            actor.Fade(true, fadeSeconds);
        }

        /// <summary>
        /// 넘어질 자리: 항상 플레이어 등 뒤(진행 방향 반대). 따라오던 자리가 이미 등 뒤면 그 자리, 아니면 등 뒤 followDistance 지점.
        /// 시선이 아니라 길의 진행 방향 기준이라, 플레이어가 어디를 보든 눈앞에 나타나지 않음
        /// </summary>
        public Vector3 FallPointBehind()
        {
            if (!player) return actor ? actor.transform.position : Vector3.zero;
            Vector3 feet = player.FeetPosition;
            Vector3 ahead = route && route.IsValid ? route.Tangent(feet) : player.HeadForwardFlat;
            ahead.y = 0f;
            ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : Vector3.forward;
            if (actor && actor.IsVisible)
            {
                Vector3 cur = actor.transform.position - feet; cur.y = 0f;
                if (Vector3.Dot(cur, ahead) < -0.5f && cur.magnitude < followDistance * 1.6f) return actor.transform.position;
            }
            Vector3 p = feet - ahead * followDistance;
            if (actor) p.y = actor.transform.position.y;
            return p;
        }

        /// <summary>플레이어 등 뒤에서 넘어짐 (S2-3: 목소리만 들리고 앞에는 보이지 않음)</summary>
        public void FallBehind()
        {
            if (!actor) return;
            Following = false;
            Run(FallRoutine(FallPointBehind()));
        }

        /// <summary>넘어짐 (S2-3). at이 없으면 현재 위치에서</summary>
        public void Fall(Transform at)
        {
            if (!actor) return;
            Following = false;
            Run(FallRoutine(at ? at.position : actor.transform.position));
        }

        IEnumerator FallRoutine(Vector3 p)
        {
            if (actor.video && actor.video.HasFall)
            {
                // 영상: 넘어질 자리에 선 채로 나타나(멀면 짧게 디졸브) 그 자리에서 넘어지는 동작 재생
                Vector3 d = p - actor.transform.position; d.y = 0f;
                if (d.sqrMagnitude > 0.04f)
                {
                    actor.Fade(false, 0.2f);
                    yield return new WaitForSeconds(0.22f);
                    actor.SetFeet(p);
                    actor.SetPose(EurydiceHologramActor.Pose.Standing);
                    actor.Fade(true, 0.25f);
                    yield return new WaitForSeconds(0.25f);
                }
                actor.PlayFall();
                routine = null;
                yield break;
            }
            actor.Fade(false, 0.22f);
            yield return new WaitForSeconds(0.25f);
            actor.SetFeet(p);
            actor.SetPose(EurydiceHologramActor.Pose.Fallen);
            actor.Fade(true, 0.35f);
            routine = null;
        }

        /// <summary>기다림 끝에 일어나 다시 플레이어 뒤로</summary>
        public void Recover()
        {
            if (!actor) return;
            Run(RecoverRoutine());
        }

        IEnumerator RecoverRoutine()
        {
            actor.Fade(false, 0.35f);
            yield return new WaitForSeconds(0.4f);
            routine = null;
            StartFollowing(0.75f);
        }

        /// <summary>뒤돌아본 순간 빛으로 흩어짐 (지금 서 있는 자리에서)</summary>
        public void Vanish(float seconds = 0.85f)
        {
            if (!actor) return;
            Following = false;
            float clip = actor.PlayDisappear(); // 영상: 놀라 가슴에 손을 얹은 뒤 디졸브
            if (clip > 0f) Run(VanishAfter(clip));
            else { Run(null); actor.Fade(false, seconds); }
        }

        IEnumerator VanishAfter(float clipSeconds)
        {
            yield return new WaitForSeconds(clipSeconds); // 놀라 가슴에 손을 얹는 동작까지 (영상은 옅어지기 직전에서 끝, 마지막 프레임 유지)
            actor.Fade(false, 0.9f);                      // 흩어지듯 사라짐은 셰이더 디졸브로
            routine = null;
        }

        /// <summary>특정 위치에 바로 세우기 (엔딩 연출). ghost면 흐린 영혼</summary>
        public void StandAt(Vector3 p, bool ghost, float fadeSeconds = 1f)
        {
            if (!actor) return;
            Following = false;
            Run(null);
            actor.SetPose(EurydiceHologramActor.Pose.Standing);
            actor.SetOpacity(ghost ? ghostOpacity : 1f);
            actor.SetFeet(p);
            actor.Fade(true, fadeSeconds);
        }

        /// <summary>손을 내미는 동작 (영상 홀로그램일 때. 1회 후 서기로)</summary>
        public void Reach()
        {
            if (actor) actor.PlayReach();
        }

        /// <summary>그 자리에서 일어나 또렷해짐 ('함께 남기')</summary>
        public void Reveal()
        {
            if (!actor) return;
            Following = false;
            Run(null);
            actor.SetPose(EurydiceHologramActor.Pose.Standing);
            actor.SetOpacity(1f);
            actor.Fade(true, 1f);
        }
    }
}
