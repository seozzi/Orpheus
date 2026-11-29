using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace OrpheusVR.EditorTools
{
    /// <summary>
    /// 메뉴 Tools > Orpheus VR > Setup Audio.
    /// Assets/OrpheusVR/Audio 아래 사운드 파일의 임포트 설정을 Quest 3에 맞추고,
    /// Resources/OrpheusSoundscape 프리팹을 만들어 클립을 연결. 씬 파일은 건드리지 않음
    /// (OrpheusSoundscape가 Play 시작 때 OrpheusFlow가 있는 씬에 스스로 붙음).
    /// </summary>
    public static class OrpheusAudioSetup
    {
        const string AudioDir = "Assets/OrpheusVR/Audio";
        const string PrefabPath = "Assets/OrpheusVR/Resources/OrpheusSoundscape.prefab";

        [MenuItem("Tools/Orpheus VR/Setup Audio")]
        public static void Run()
        {
            string report = Setup();
            Debug.Log(report);
        }

        public static string Setup()
        {
            if (!AssetDatabase.IsValidFolder(AudioDir)) return "[OrpheusAudioSetup] " + AudioDir + " 폴더가 없음";
            var paths = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioDir })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToArray();

            // macOS 파일명은 한글이 자모 분리(NFD)로 저장될 수 있어 NFC로 맞춰 비교
            string Name(string p) => Path.GetFileNameWithoutExtension(p).Normalize(NormalizationForm.FormC).ToLowerInvariant();
            string Find(params string[] keys) => paths.FirstOrDefault(p => keys.Any(k => Name(p).Contains(k.Normalize(NormalizationForm.FormC).ToLowerInvariant())));

            string step = Find("발걸음", "footstep", "step");
            string amb = Find("embience", "ambience", "배경음", "ambient");
            string perf = Find("리라 연주1");
            string stone = Find("리라 연주2");
            string ending = paths.FirstOrDefault(p => Name(p) == "리라 연주".Normalize(NormalizationForm.FormC));
            string[] notes = new[] { "e4", "fsharp4", "gsharp4", "b4", "csharp5" }
                .Select(n => paths.FirstOrDefault(p => Name(p).StartsWith("lyre_" + n + "_")))
                .Where(p => p != null).ToArray();

            // 임포트 설정
            if (step != null) Import(step, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.ADPCM, true, 1f); // 걸음 자르기에 GetData 필요
            if (amb != null) Import(amb, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, false, 0.45f); // 3D 지점 여러 개가 같이 재생 → 스트리밍 대신 메모리
            foreach (var p in new[] { perf, stone, ending }) if (p != null) Import(p, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, false, 0.7f);
            foreach (var p in notes) Import(p, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.ADPCM, true, 1f);

            // 프리팹
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            var go = new GameObject("OrpheusSoundscape");
            var s = go.AddComponent<OrpheusSoundscape>();
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing && existing.GetComponent<OrpheusSoundscape>()) EditorUtility.CopySerialized(existing.GetComponent<OrpheusSoundscape>(), s); // 조정한 값 유지
            s.flow = null;
            if (step != null) s.footstepClips = new[] { Load(step) };
            if (amb != null) s.ambienceClip = Load(amb);
            if (perf != null) s.lyrePerformance = Load(perf);
            if (stone != null) s.lyreStoneMelody = Load(stone);
            if (ending != null) s.lyreEnding = Load(ending);
            if (notes.Length > 0) s.lyreNotes = notes.Select(Load).ToArray();
            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);

            return "[OrpheusAudioSetup] 완료\n발걸음: " + step + "\n앰비언스: " + amb + "\n리라 연주: " + perf +
                   "\n바위 선율: " + stone + "\n엔딩: " + ending + "\n단음: " + notes.Length + "개\n프리팹: " + PrefabPath;
        }

        static AudioClip Load(string p) => AssetDatabase.LoadAssetAtPath<AudioClip>(p);

        static void Import(string path, AudioClipLoadType load, AudioCompressionFormat fmt, bool mono, float quality)
        {
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (!imp) return;
            imp.forceToMono = mono;
            imp.loadInBackground = load == AudioClipLoadType.Streaming;
            var st = imp.defaultSampleSettings;
            st.loadType = load;
            st.compressionFormat = fmt;
            st.quality = quality;
            st.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
            st.preloadAudioData = load != AudioClipLoadType.Streaming;
            imp.defaultSampleSettings = st;
            imp.SaveAndReimport();
        }
    }
}
