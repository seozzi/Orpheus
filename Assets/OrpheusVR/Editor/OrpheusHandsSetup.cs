using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OrpheusVR.Editor
{
    /// <summary>
    /// 플레이어 리그에 Meta XR SDK 기본 손(OpenXRCustomHandPrefab_L/R)을 붙이고,
    /// OVRManager의 '컨트롤러 기반 손 자세'를 Natural로 켜서 컨트롤러를 쥔 채로도 손이 보이게 한다.
    /// Setup VR Experience가 호출하며, 이미 조립된 씬에는 메뉴로 따로 실행 가능(멱등).
    /// </summary>
    public static class OrpheusHandsSetup
    {
        const string LeftPrefab = "Packages/com.meta.xr.sdk.core/Prefabs/OpenXRCustomHandPrefab_L.prefab";
        const string RightPrefab = "Packages/com.meta.xr.sdk.core/Prefabs/OpenXRCustomHandPrefab_R.prefab";
        const string HandMaterialPath = "Assets/OrpheusVR/Materials/OrpheusHand.mat";
        public const string LeftName = "Orpheus Hand L";
        public const string RightName = "Orpheus Hand R";

        [MenuItem("Tools/Orpheus VR/Add Player Hands")]
        static void MenuAdd()
        {
            var rig = Object.FindFirstObjectByType<OVRCameraRig>(FindObjectsInactive.Include);
            if (!rig) { Debug.LogError("[OrpheusVR] 씬에 OVRCameraRig가 없음. 먼저 Setup VR Experience 실행"); return; }
            var report = new List<string>();
            Attach(rig, report);
            EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);
            Debug.Log("[OrpheusVR] 손 추가\n" + string.Join("\n", report));
        }

        public static void Attach(OVRCameraRig rig, List<string> report)
        {
            var manager = rig.GetComponent<OVRManager>();
            if (!manager) manager = Object.FindFirstObjectByType<OVRManager>(FindObjectsInactive.Include);
            if (manager)
            {
                var so = new SerializedObject(manager);
                var p = so.FindProperty("controllerDrivenHandPosesType");
                if (p != null) { p.enumValueIndex = (int)OVRManager.ControllerDrivenHandPosesType.Natural; so.ApplyModifiedPropertiesWithoutUndo(); }
            }

            Material mat = EnsureMaterial();
            Transform tracking = rig.transform.Find("TrackingSpace");
            AttachOne(tracking ? tracking.Find("LeftHandAnchor") : null, LeftPrefab, LeftName, true, mat, report);
            AttachOne(tracking ? tracking.Find("RightHandAnchor") : null, RightPrefab, RightName, false, mat, report);
            report.Add("손: OVRManager 컨트롤러 기반 손 자세 = Natural (컨트롤러 쥔 채 손가락 표시)");
        }

        static void AttachOne(Transform anchor, string prefabPath, string name, bool left, Material mat, List<string> report)
        {
            if (!anchor) { Debug.LogError("[OrpheusVR] 손 앵커 없음: " + name); return; }
            var old = anchor.Find(name);
            if (old) Object.DestroyImmediate(old.gameObject);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!prefab) { Debug.LogError("[OrpheusVR] 손 프리팹 없음: " + prefabPath); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, anchor);
            go.name = name;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            if (mat)
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }

            var ovrHand = go.GetComponent<OVRHand>();
            if (ovrHand)
            {
                // 기본값 ControllerNotInHand면 컨트롤러를 쥘 때 손이 사라짐 → 항상 표시
                ovrHand.m_showState = OVRInput.InputDeviceShowState.Always;
                EditorUtility.SetDirty(ovrHand);
                PrefabUtility.RecordPrefabInstancePropertyModifications(ovrHand);
            }

            var vis = go.GetComponent<OrpheusHandVisual>();
            if (!vis) vis = go.AddComponent<OrpheusHandVisual>();
            vis.hand = go.GetComponent<OVRHand>();
            vis.isLeft = left;
            report.Add("손: " + anchor.name + "/" + name + " (" + System.IO.Path.GetFileNameWithoutExtension(prefabPath) + ")");
        }

        /// <summary>살아 있는 오르페우스의 손: 따뜻한 살빛 + 약한 자체 발광(어두운 동굴에서도 보이게). 청백색 망자들과 대비.</summary>
        static Material EnsureMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
            if (mat) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (!shader) return null;
            mat = new Material(shader) { name = "OrpheusHand" };
            var baseColor = new Color(0.86f, 0.72f, 0.62f, 1f);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_EmissionColor", new Color(0.16f, 0.11f, 0.08f, 1f));
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            if (!AssetDatabase.IsValidFolder("Assets/OrpheusVR/Materials")) AssetDatabase.CreateFolder("Assets/OrpheusVR", "Materials");
            AssetDatabase.CreateAsset(mat, HandMaterialPath);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
