using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OrpheusVR.Editor
{
    /// <summary>
    /// Tools > Orpheus VR > Add Fork Collapse (S2-2)
    /// 갈림길 왼쪽(막다른 길)에 낙석·뒷걸음 연출(ForkCollapse)을 붙임. 다시 실행하면 지우고 새로 만듦(멱등).
    /// Setup VR Experience 끝에서도 자동으로 호출됨.
    /// </summary>
    public static class OrpheusForkCollapseSetup
    {
        const string RootName = "S2-2 Fork collapse (left dead end)";
        const string RockMaterial = "Assets/OrpheusVR/Materials/KeyVisual/KV Wet basalt.mat";
        const string DustMaterial = "Assets/OrpheusVR/Materials/KeyVisual/KV Mist.mat";
        const string GlowMaterial = "Assets/OrpheusVR/Materials/KeyVisual/KV Glow additive.mat";
        const string EndVoidMaterial = "Assets/OrpheusVR/Materials/Left path void.mat";
        static readonly string[] RockMeshes =
        {
            "Assets/OrpheusVR/Meshes/KeyVisual/KV_Boulder_0.asset",
            "Assets/OrpheusVR/Meshes/KeyVisual/KV_Boulder_1.asset",
            "Assets/OrpheusVR/Meshes/KeyVisual/KV_Boulder_2.asset",
        };

        [MenuItem("Tools/Orpheus VR/Add Fork Collapse (S2-2)")]
        public static void Menu()
        {
            string result = Apply();
            Debug.Log("[OrpheusVR] " + result);
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }

        public static string Apply()
        {
            var flow = Object.FindFirstObjectByType<OrpheusFlow>(FindObjectsInactive.Include);
            if (!flow || !flow.route || flow.route.deadEndBranch == null || flow.route.deadEndBranch.Length < 2)
                return "갈림길 낙석: OrpheusFlow 또는 막다른 길 가지(OrpheusRoute.deadEndBranch)가 없음. Setup VR Experience 먼저";

            var old = flow.transform.Find(RootName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var branch = flow.route.deadEndBranch;
            Vector3 fork = branch[0].position, mid = branch[1].position;
            Vector3 dir = mid - fork; dir.y = 0f; dir.Normalize();

            var root = new GameObject(RootName).transform;
            root.SetParent(flow.transform, false);
            var fc = root.gameObject.AddComponent<ForkCollapse>();
            fc.player = flow.player; fc.route = flow.route; fc.subtitle = flow.subtitle; fc.flow = flow;
            fc.eurydice = flow.eurydice; fc.alternateGuide = flow.alternateGuide;
            fc.fork = branch[0];

            // 낙석 지점: 갈림길에서 가지 방향으로 약 6m (두세 걸음 들어가면 무너짐, 막다른 끝은 끝내 안 보임)
            var point = new GameObject("Collapse point").transform;
            point.SetParent(root, false);
            point.position = fork + dir * 6.5f + Vector3.up * Mathf.Lerp(0f, mid.y - fork.y, 6.5f / Vector3.Distance(fork, mid));
            fc.collapsePoint = point;

            // 왼쪽 입구 한가운데 선 기둥(석순 + 종유석)이 길을 막은 것처럼 보이게 하므로 숨김
            var formations = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.transform.parent && r.transform.parent.name == "02 - Rock Formations")
                .Where(r =>
                {
                    Vector3 c = r.bounds.center, rel = c - fork; rel.y = 0f;
                    float along = Vector3.Dot(rel, dir), side = Vector3.Cross(dir, rel).y;
                    return along > 1f && along < 4.5f && Mathf.Abs(side) < 1.6f;
                })
                .Select(r => r.gameObject).Distinct().ToArray();
            foreach (var go in formations) go.SetActive(true); // 에디터에선 보이게 두고 실행 시 숨김
            fc.hideAtStart = formations;

            // 유인: 가지 안쪽의 희미한 청백색 빛 + 반딧불 (열린 길처럼)
            var lure = new GameObject("Lure (open-looking left path)").transform;
            lure.SetParent(root, false);
            lure.position = mid + Vector3.up * 1.6f;
            var light = new GameObject("Lure light").AddComponent<Light>();
            light.transform.SetParent(lure, false);
            light.type = LightType.Point;
            light.color = new Color(.62f, .85f, 1f);
            light.range = 9f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;
            light.lightmapBakeType = LightmapBakeType.Realtime;
            fc.lure = lure.gameObject;
            fc.lureLight = light;
            var fireflies = new GameObject("Lure fireflies").AddComponent<ParticleSystem>();
            fireflies.transform.SetParent(lure, false);
            fireflies.transform.position = Vector3.Lerp(fork, mid, 0.6f) + Vector3.up * 1.5f;
            fireflies.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            var main = fireflies.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new Color(.65f, .9f, 1f, .9f);
            main.maxParticles = 40;
            main.gravityModifier = -0.01f;
            var em = fireflies.emission; em.rateOverTime = 6f;
            var shape = fireflies.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(3f, 1.5f, 6f);
            var noise = fireflies.noise; noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.4f;
            var fr = fireflies.GetComponent<ParticleSystemRenderer>();
            fr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterial);
            fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            fc.rockMeshes = RockMeshes.Select(AssetDatabase.LoadAssetAtPath<Mesh>).Where(m => m).ToArray();
            fc.rockMaterial = AssetDatabase.LoadAssetAtPath<Material>(RockMaterial);
            fc.dustMaterial = AssetDatabase.LoadAssetAtPath<Material>(DustMaterial);
            // 바닥 안내 빛: 본선 물길(갈림길 직전 구간)이 끝나는 점에서 왼쪽 길로 이어짐
            var streamEnd = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.transform.parent && r.transform.parent.name == "Blue stream" && r.gameObject.activeInHierarchy)
                .Select(r => (r, end: ForkCollapse.StreamEnd(r)))
                .Where(x => x.end.HasValue)
                .OrderBy(x => Vector3.Distance(x.end.Value, fork))
                .FirstOrDefault();
            if (streamEnd.r)
            {
                fc.streamMaterial = streamEnd.r.sharedMaterial;
                var ss = new GameObject("Left stream start").transform;
                ss.SetParent(root, false);
                ss.position = streamEnd.end.Value;
                fc.streamStart = ss;
            }
                        fc.endVoidMaterial = AssetDatabase.LoadAssetAtPath<Material>(EndVoidMaterial); // 왼쪽 길 끝을 어둠으로 가림

            return "갈림길 낙석 연결: 낙석 지점 " + point.position + ", 숨길 입구 기둥 " + formations.Length + "개, 바위 메시 " + fc.rockMeshes.Length + "개";
        }
    }
}
