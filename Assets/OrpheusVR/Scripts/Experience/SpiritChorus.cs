using System.Collections.Generic;
using OrpheusVR.Hologram;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 정령(유령) 무리. S2-1 통로에서 머리 위 앞쪽을 떠돌며 속삭이고(자막),
    /// 리라를 연주하면 조용히 흩어짐. S2-3 침수가 시작되면 다시 나타나 더 빠르게 맴돌다 물이 빠지면 사라짐.
    /// OrpheusFlow는 고치지 않고 상태만 읽음. 속삭임은 다른 대사가 없을 때만 자막에 넣음.
    /// flyovers가 있으면 PNG 정령 대신 영상 유령이 번갈아 앞 위에서 나타나 머리 위를 지나가며 한 마디씩 속삭임 (2026-12-01).
    /// </summary>
    public class SpiritChorus : MonoBehaviour
    {
        public OrpheusFlow flow;
        public OrpheusSubtitle subtitle;
        [Tooltip("정령 프리팹 (HologramPresence 포함)")]
        public HologramPresence spiritPrefab;
        [Tooltip("정령마다 돌려 쓸 텍스처 (비우면 프리팹 그대로)")]
        public Texture2D[] variants;
        public int count = 4;
        [Tooltip("영상 유령 (있으면 PNG 정령 대신). 순서대로 번갈아 지나감. 비우면 시작 시 Resources/" + FlyoverResource + " 프리팹을 불러옴")]
        public GhostFlyover[] flyovers;
        public const string FlyoverResource = "Ghosts/GhostFlyovers";
        [Tooltip("침수 중에는 유령이 더 자주 지나감 (간격 배율)")]
        public float floodIntervalScale = 0.6f;

        [Header("속삭임 (자막)")]
        public string speakerName = "정령";
        public string[] passageWhispers = { "그녀가 과연 따라오고 있을까?", "죽은 자는 다시 살아날 수 없어." };
        public string[] floodWhispers = { "그녀가 과연 따라오고 있을까?", "죽은 자는 다시 살아날 수 없어." };
        [Tooltip("영상 유령이 지나가며 하는 말 (통로 / 침수)")]
        public string[] ghostPassageLines = { "그녀가 과연 따라오고 있을까?", "발소리가… 들리지 않는데.", "죽은 자는 다시 살아날 수 없어.", "정말 그녀일까? 확인해 보고 싶지 않아?" };
        public string[] ghostFloodLines = { "물이 차오른다… 그녀는 늦었어.", "돌아봐. 아직 거기 있는지.", "그녀가 과연 따라오고 있을까?", "죽은 자는 다시 살아날 수 없어." };
        public float firstWhisperDelay = 2.5f;
        public float whisperInterval = 8f;
        public float whisperSeconds = 3.6f;

        [Header("떠도는 자리")]
        public float ahead = 2.8f;
        public float height = 0.25f;
        public float radius = 1.5f;
        public float follow = 1.2f;

        readonly List<HologramPresence> spirits = new List<HologramPresence>();
        float[] phase, speed, rad;
        Vector3 center;
        bool active, centerSet;
        float nextWhisper;
        int whisperIndex, flyIndex;
        bool UseFlyovers => flyovers != null && flyovers.Length > 0;

        void Start()
        {
            if (!UseFlyovers)
            {
                var pf = Resources.Load<GameObject>(FlyoverResource);
                if (pf) flyovers = Instantiate(pf, transform).GetComponentsInChildren<GhostFlyover>(true); // 1회
            }
            if (UseFlyovers || !spiritPrefab) return;
            phase = new float[count]; speed = new float[count]; rad = new float[count];
            for (int i = 0; i < count; i++)
            {
                var s = Instantiate(spiritPrefab, transform);
                s.name = "Spirit " + i;
                if (variants != null && variants.Length > 0) s.overrideTexture = variants[i % variants.Length];
                s.FadeTo(false, 0f);
                spirits.Add(s);
                phase[i] = i * Mathf.PI * 2f / count + Random.Range(-0.4f, 0.4f);
                speed[i] = Random.Range(0.25f, 0.45f) * (i % 2 == 0 ? 1f : -1f);
                rad[i] = radius * Random.Range(0.6f, 1.1f);
            }
        }

        void Update()
        {
            if (!flow) return;
            bool flood = flow.stage == OrpheusFlow.Stage.Flood && flow.flooding && !flow.drained;
            bool want = !flow.stayed && ((flow.stage == OrpheusFlow.Stage.Passage && !flow.lyrePlayed) || flood);
            if (UseFlyovers) { UpdateFlyovers(want, flood); return; }
            if (spirits.Count == 0) return;

            if (want != active)
            {
                active = want;
                foreach (var s in spirits) s.FadeTo(want, want ? 1.4f : 0.7f); // 리라: 빠르게 잠잠해짐
                if (want) { nextWhisper = Time.time + firstWhisperDelay; whisperIndex = 0; }
            }
            if (!active && !AnyVisible()) { centerSet = false; return; }

            var p = flow.player;
            if (p)
            {
                Vector3 target = p.HeadPosition + p.HeadForwardFlat * ahead + Vector3.up * height;
                if (!centerSet) { center = target; centerSet = true; }
                center = Vector3.Lerp(center, target, 1f - Mathf.Exp(-follow * Time.deltaTime));
            }
            float agitation = flood ? 1.7f : 1f, t = Time.time;
            for (int i = 0; i < spirits.Count; i++)
            {
                float a = phase[i] + t * speed[i] * agitation;
                Vector3 off = new Vector3(Mathf.Cos(a) * rad[i], Mathf.Sin(t * 0.6f + i * 1.7f) * 0.3f, Mathf.Sin(a) * rad[i] * 0.55f);
                spirits[i].transform.position = center + off;
            }

            if (active && subtitle && !subtitle.Busy && Time.time >= nextWhisper)
            {
                var lines = flood ? floodWhispers : passageWhispers;
                if (lines != null && lines.Length > 0)
                {
                    subtitle.Say(speakerName, lines[whisperIndex % lines.Length], whisperSeconds);
                    whisperIndex++;
                }
                nextWhisper = Time.time + whisperSeconds + whisperInterval;
            }
        }

        /// <summary>영상 유령: 하나가 지나가는 동안 한 마디, 끝나면 간격 뒤 다른 유령</summary>
        void UpdateFlyovers(bool want, bool flood)
        {
            if (want != active)
            {
                active = want;
                if (want) { nextWhisper = Time.time + firstWhisperDelay; whisperIndex = 0; }
                else foreach (var g in flyovers) if (g) g.Stop(); // 리라·물 빠짐: 바로 조용해짐
            }
            if (!active || Time.time < nextWhisper) return;
            if (subtitle && subtitle.Busy) { nextWhisper = Time.time + 0.5f; return; } // 다른 대사가 끝나면
            var p = flow.player;
            var ghost = flyovers[flyIndex % flyovers.Length];
            flyIndex++;
            float seconds = 0f;
            if (p && ghost) seconds = ghost.Play(p.head ? p.head : p.transform, p.HeadForwardFlat);
            var lines = flood ? ghostFloodLines : ghostPassageLines;
            if (subtitle && lines != null && lines.Length > 0)
            {
                subtitle.Say(speakerName, lines[whisperIndex % lines.Length], Mathf.Max(whisperSeconds, seconds));
                whisperIndex++;
            }
            nextWhisper = Time.time + Mathf.Max(whisperSeconds, seconds) + whisperInterval * (flood ? floodIntervalScale : 1f);
        }

        bool AnyVisible()
        {
            foreach (var s in spirits) if (s.Visible) return true;
            return false;
        }
    }
}
