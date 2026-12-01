using System.Collections.Generic;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 동굴을 나오는 순간 고정한 여정 기록. 엔딩 침실의 벽 부조 지도(JourneyTablet)가 이것만 보고 그림.
    /// 동굴 씬 오브젝트는 엔딩 동안 꺼지므로, 필요한 값은 여기에 복사해 둠.
    /// </summary>
    public class JourneyRecord
    {
        public enum Outcome { Brought, LostByLooking, LeftHerBehind, Stayed }

        public Outcome outcome;
        public bool Brought => outcome == Outcome.Brought;

        public readonly List<Vector3> points = new List<Vector3>();
        public readonly List<float> times = new List<float>(); // 출발 기준 초
        public readonly List<TrajectoryRecorder.Stop> stops = new List<TrajectoryRecorder.Stop>();
        public readonly List<TrajectoryRecorder.Section> sections = new List<TrajectoryRecorder.Section>(); // start/end는 출발 기준 초
        public float totalSeconds;

        /// <summary>귀환 경로(동굴 지도의 바탕 선)와 막다른 길 가지</summary>
        public Vector3[] route = new Vector3[0];
        public Vector3[] deadEnd = new Vector3[0];

        /// <summary>그녀를 놓친 곳 (실패일 때만)</summary>
        public bool hasLostMark;
        public Vector3 lostAt;
        public float lostSeconds;
        public int lostPointIndex = -1; // 이 지점부터 홀로 걸은 길

        public static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return s >= 60 ? (s / 60) + "분 " + (s % 60).ToString("00") + "초" : s + "초";
        }
    }
}
