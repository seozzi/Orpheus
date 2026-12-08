using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OrpheusVR.EditorTools
{
    /// <summary>
    /// 리라(PR-01)·모래시계(PR-04) 모델 교체 도구.
    /// - 텍스처를 Quest용으로 줄이고(최대 512), URP Lit 머티리얼을 만든다.
    /// - 열린 씬에서 기존 프리미티브 리라/모래시계를 지우고, 같은 자리·같은 크기(바닥 중심·높이 맞춤)로 모델을 놓는다.
    /// 상호작용은 REF_Lyre / REF_Wait 앵커 거리로 판정하므로 앵커는 건드리지 않는다.
    /// 다시 실행해도 안전(이미 모델이 있으면 다시 맞춤).
    /// </summary>
    public static class OrpheusPropModels
    {
        const string Root = "Assets/OrpheusVR/Models";
        public const string LyreFbx = Root + "/Lyre/Lyre.fbx";
        public const string HourglassFbx = Root + "/Hourglass/Hourglass.fbx";
        const string LyreModelName = "Lyre model (PR-01)";
        const string HourglassModelName = "Hourglass model (PR-04)";
        /// <summary>
        /// 동굴 리라의 정면(꽃이 달린 면, 모델 기본 +Z)이 통로에서 다가오는 플레이어를 보도록 돌리는 각도.
        /// 리라(13.5, 30) 기준 다가오는 방향은 Waypoint 02(6, 26) 쪽 = (-9, -4) → yaw -114°.
        /// </summary>
        const float LyreYaw = -114f;

        [MenuItem("Tools/Orpheus VR/Replace Lyre and Hourglass Models")]
        public static void ReplaceInOpenScenes()
        {
            PrepareAssets();
            int n = 0;
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var lyre = FindDeep(root.transform, "S2-1 - Lyre pickup");
                    if (lyre && FitModel(lyre, LyreFbx, LyreModelName, LyreYaw)) { n++; EditorSceneManager.MarkSceneDirty(scene); }
                    var hour = FindDeep(root.transform, "WAIT - hourglass interaction");
                    if (hour && FitModel(hour, HourglassFbx, HourglassModelName, 0f))
                    {
                        SitOnPedestal(hour.Find(HourglassModelName), FindDeep(root.transform, "Wait pedestal"));
                        n++; EditorSceneManager.MarkSceneDirty(scene);
                    }
                    var homeLyre = FindDeep(root.transform, "Lyre (Orpheus)");
                    if (homeLyre && ReplaceHomeLyre(homeLyre)) { n++; EditorSceneManager.MarkSceneDirty(scene); }
                }
            }
            Debug.Log($"[OrpheusPropModels] 교체한 소품: {n}");
        }

        // ── 에셋 준비 ─────────────────────────────────────
        public static void PrepareAssets()
        {
            Tex(Root + "/Lyre/SkillObj_Lyre_01_Tex_Diffuse.png", 512, false);
            Tex(Root + "/Lyre/SkillObj_Lyre_01_Tex_Diffuse_A.png", 256, false, linear: true);
            Tex(Root + "/Hourglass/Textures/hourglass_body_basecolor.jpg", 512, false);
            Tex(Root + "/Hourglass/Textures/hourglass_body_normal.jpg", 512, true);
            BuildMetallicGloss();

            // 모델 임포트: 재질은 우리가 만든 것으로 덮어씀, 애니메이션·카메라·라이트 없음
            foreach (var p in new[] { LyreFbx, HourglassFbx })
            {
                var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                if (!imp) continue;
                bool dirty = false;
                if (imp.importAnimation) { imp.importAnimation = false; dirty = true; }
                if (imp.importCameras || imp.importLights) { imp.importCameras = imp.importLights = false; dirty = true; }
                bool wantReadable = p == HourglassFbx; // 모래시계는 런타임에 모래 조각을 떼어냄 (HourglassSand)
                if (imp.isReadable != wantReadable) { imp.isReadable = wantReadable; dirty = true; }
                if (imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            // 리라: 손그림 디퓨즈 + 줄·보석만 은은하게 발광(어두운 통로에서 찾기 쉽게)
            var lyre = Mat(Root + "/Lyre/M_Lyre.mat", lit);
            lyre.SetTexture("_BaseMap", Load<Texture2D>(Root + "/Lyre/SkillObj_Lyre_01_Tex_Diffuse.png"));
            lyre.SetColor("_BaseColor", Color.white);
            lyre.SetFloat("_Metallic", 0f);
            lyre.SetFloat("_Smoothness", 0.25f);
            lyre.SetTexture("_EmissionMap", Load<Texture2D>(Root + "/Lyre/SkillObj_Lyre_01_Tex_Diffuse_A.png"));
            lyre.SetColor("_EmissionColor", new Color(1f, 0.72f, 0.35f) * 1.6f);
            lyre.EnableKeyword("_EMISSION");
            lyre.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(lyre);

            // 모래시계 몸체: PBR(색·노멀·금속/거칠기 합친 맵) + 약한 자체 발광("빛나는 모래시계")
            var body = Mat(Root + "/Hourglass/M_Hourglass_Body.mat", lit);
            var bc = Load<Texture2D>(Root + "/Hourglass/Textures/hourglass_body_basecolor.jpg");
            body.SetTexture("_BaseMap", bc);
            body.SetColor("_BaseColor", Color.white);
            body.SetTexture("_BumpMap", Load<Texture2D>(Root + "/Hourglass/Textures/hourglass_body_normal.jpg"));
            body.EnableKeyword("_NORMALMAP");
            body.SetTexture("_MetallicGlossMap", Load<Texture2D>(Root + "/Hourglass/Textures/hourglass_body_metallicgloss.png"));
            body.EnableKeyword("_METALLICSPECGLOSSMAP");
            body.SetFloat("_Smoothness", 1f);
            body.SetTexture("_EmissionMap", bc);
            body.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.45f) * 0.35f);
            body.EnableKeyword("_EMISSION");
            body.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(body);

            // 유리: 단순 반투명(굴절·반사 없음)
            var glass = Mat(Root + "/Hourglass/M_Hourglass_Glass.mat", lit);
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0f);
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.SetColor("_BaseColor", new Color(0.75f, 0.92f, 0.9f, 0.22f));
            glass.SetFloat("_Metallic", 0f);
            glass.SetFloat("_Smoothness", 0.85f);
            glass.SetColor("_EmissionColor", new Color(0.18f, 0.85f, 0.8f) * 0.15f);
            glass.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(glass);

            // 상호작용 외곽선: 스텐실 마스크 + 부풀린 흰 껍데기 (InteractOutline.shader 참고)
            var ol = Shader.Find("OrpheusVR/Interact Outline");
            if (ol)
            {
                var mask = Mat(Root + "/Shaders/M_InteractOutline_Mask.mat", ol);
                mask.SetFloat("_Mode", 0f);
                mask.SetFloat("_ColorMask", 0f);
                mask.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Always);
                mask.SetFloat("_StencilPass", (float)UnityEngine.Rendering.StencilOp.Replace);
                mask.renderQueue = 3009;
                EditorUtility.SetDirty(mask);
                var line = Mat(Root + "/Shaders/M_InteractOutline_White.mat", ol);
                line.SetFloat("_Mode", 1f);
                line.SetFloat("_ColorMask", 15f);
                line.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.NotEqual);
                line.SetFloat("_StencilPass", (float)UnityEngine.Rendering.StencilOp.Keep);
                line.SetColor("_Color", new Color(1.6f, 1.6f, 1.6f, 1f));
                line.SetFloat("_Width", 0.012f);
                line.renderQueue = 3010;
                EditorUtility.SetDirty(line);
            }

            AssetDatabase.SaveAssets();
            BuildFxAssets();
        }

        /// <summary>
        /// 런타임 반응(PropInteractionFX)용: 씬 모델은 정적 배칭이라 못 움직이므로
        /// 같은 모양의 동적 복제본 프리팹과 반짝이 재질을 Resources/PropFX에 만든다.
        /// </summary>
        public static void BuildFxAssets()
        {
            const string dir = "Assets/OrpheusVR/Resources/PropFX";
            if (!AssetDatabase.IsValidFolder("Assets/OrpheusVR/Resources")) AssetDatabase.CreateFolder("Assets/OrpheusVR", "Resources");
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/OrpheusVR/Resources", "PropFX");

            foreach (var (fbx, name) in new[] { (LyreFbx, "LyreFX"), (HourglassFbx, "HourglassFX") })
            {
                var model = Load<GameObject>(fbx);
                if (!model) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                ApplyMaterials(go, fbx);
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                PrefabUtility.SaveAsPrefabAsset(go, dir + "/" + name + ".prefab");
                Object.DestroyImmediate(go);
            }

            // 부드러운 점 텍스처(64px) + 가산 파티클 재질
            string texPath = dir + "/T_PropFX_SoftDot.png";
            if (!File.Exists(texPath))
            {
                const int S = 64;
                var t = new Texture2D(S, S, TextureFormat.RGBA32, false);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S / 2f, S / 2f)) / (S / 2f);
                        float a = Mathf.Clamp01(1f - d); a *= a;
                        t.SetPixel(x, y, new Color(1, 1, 1, a));
                    }
                t.Apply();
                File.WriteAllBytes(texPath, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(texPath);
                var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
                ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 64;
                ti.SaveAndReimport();
            }
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var spark = Mat(dir + "/M_PropFX_Spark.mat", sh);
            spark.SetTexture("_BaseMap", Load<Texture2D>(texPath));
            spark.SetColor("_BaseColor", new Color(1.4f, 1.25f, 1f, 1f));
            spark.SetFloat("_Surface", 1f);
            spark.SetFloat("_Blend", 2f); // Additive
            spark.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            spark.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            spark.SetFloat("_ZWrite", 0f);
            spark.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            spark.EnableKeyword("_BLENDMODE_ADD");
            spark.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            spark.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(spark);
            AssetDatabase.SaveAssets();
        }

        /// <summary>모델 바닥이 받침대 윗면 바로 위에 오도록 올린다(파묻힘 방지).</summary>
        static void SitOnPedestal(Transform model, Transform pedestal)
        {
            if (!model || !pedestal) return;
            var pr = pedestal.GetComponent<Renderer>();
            if (!pr) return;
            float top = pr.bounds.max.y;
            float bottom = RenderBounds(model.gameObject).min.y;
            model.position += Vector3.up * (top + 0.005f - bottom);
        }

        static void BuildMetallicGloss()
        {
            string outPath = Root + "/Hourglass/Textures/hourglass_body_metallicgloss.png";
            if (File.Exists(outPath)) { Tex(outPath, 512, false, linear: true); return; }
            string mPath = Root + "/Hourglass/Textures/hourglass_body_metallic-hourglass_body_roughness_metallic.jpg";
            string rPath = Root + "/Hourglass/Textures/hourglass_body_metallic-hourglass_body_roughness_roughness.jpg";
            if (!File.Exists(mPath) || !File.Exists(rPath)) return;
            var m = new Texture2D(2, 2); m.LoadImage(File.ReadAllBytes(mPath));
            var r = new Texture2D(2, 2); r.LoadImage(File.ReadAllBytes(rPath));
            const int S = 512;
            var o = new Texture2D(S, S, TextureFormat.RGBA32, false, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    float met = m.GetPixelBilinear(u, v).r;
                    float rough = r.GetPixelBilinear(u, v).r;
                    px[y * S + x] = new Color(met, met, met, 1f - rough); // URP: R=금속, A=부드러움
                }
            o.SetPixels(px); o.Apply();
            File.WriteAllBytes(outPath, o.EncodeToPNG());
            Object.DestroyImmediate(m); Object.DestroyImmediate(r); Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(outPath);
            Tex(outPath, 512, false, linear: true);
            // 원본 2048 금속/거칠기 맵은 합친 뒤 필요 없음
            AssetDatabase.DeleteAsset(mPath);
            AssetDatabase.DeleteAsset(rPath);
        }

        static void Tex(string path, int max, bool normal, bool linear = false)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) return;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (!normal) ti.sRGBTexture = !linear;
            ti.maxTextureSize = max;
            ti.mipmapEnabled = true;
            ti.isReadable = false;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = max;
            android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }

        static Material Mat(string path, Shader sh)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            return m;
        }

        static T Load<T>(string p) where T : Object => AssetDatabase.LoadAssetAtPath<T>(p);

        // ── 씬 교체 ───────────────────────────────────────
        /// <summary>group 아래 프리미티브의 바닥 중심·높이에 맞춰 모델을 놓고 프리미티브는 지운다.</summary>
        static bool FitModel(Transform group, string fbx, string modelName, float yaw)
        {
            var prefab = Load<GameObject>(fbx);
            if (!prefab) { Debug.LogWarning("[OrpheusPropModels] 모델 없음: " + fbx); return false; }

            var existing = group.Find(modelName);
            Bounds old; bool has = false; old = default;
            var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
            if (existing)
            {
                // 다시 실행: 이미 맞춰 둔 모델의 바닥·높이를 그대로 사용
                old = RenderBounds(existing.gameObject); has = true;
                flags = GameObjectUtility.GetStaticEditorFlags(existing.gameObject);
                Undo.DestroyObjectImmediate(existing.gameObject);
            }
            for (int i = group.childCount - 1; i >= 0; i--)
            {
                var c = group.GetChild(i);
                var r = c.GetComponent<Renderer>();
                if (!r) continue;
                if (!has) { old = r.bounds; has = true; } else old.Encapsulate(r.bounds);
                flags = GameObjectUtility.GetStaticEditorFlags(c.gameObject);
                Undo.DestroyObjectImmediate(c.gameObject);
            }
            if (!has) return false;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(go, "Place prop model");
            go.name = modelName;
            go.transform.SetParent(group, true);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
            go.transform.localScale = Vector3.one;
            ApplyMaterials(go, fbx);

            var b = RenderBounds(go);
            float s = old.size.y / Mathf.Max(0.0001f, b.size.y);
            go.transform.localScale = Vector3.one * s;
            b = RenderBounds(go);
            Vector3 targetBottom = new Vector3(old.center.x, old.min.y, old.center.z);
            Vector3 curBottom = new Vector3(b.center.x, b.min.y, b.center.z);
            go.transform.position += targetBottom - curBottom;

            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            return true;
        }

        /// <summary>엔딩 방 궤짝 위 리라: 로컬 +Z가 리라 길이 방향, Y가 두께 방향.</summary>
        static bool ReplaceHomeLyre(Transform t)
        {
            var prefab = Load<GameObject>(LyreFbx);
            if (!prefab) return false;
            for (int i = t.childCount - 1; i >= 0; i--) Undo.DestroyObjectImmediate(t.GetChild(i).gameObject);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, t.gameObject.scene);
            go.name = LyreModelName;
            go.transform.SetParent(t, false);
            PlaceHomeLyre(go.transform);
            ApplyMaterials(go, LyreFbx);
            foreach (var x in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(x.gameObject, GameObjectUtility.GetStaticEditorFlags(t.gameObject));
            return true;
        }

        /// <summary>모델(위=+Y, 앞뒤 얇음=Z)을 로컬 +Z 길이 방향으로 눕히고 길이 0.46m로 맞춘다.</summary>
        public static void PlaceHomeLyre(Transform model)
        {
            model.localRotation = Quaternion.Euler(90f, 0f, 0f) * model.localRotation;
            model.localScale = Vector3.one;
            model.localPosition = Vector3.zero;
            // 길이 방향(로컬 Z)의 월드 축 길이로 크기 산정
            var parent = model.parent;
            float len = LocalExtent(model, parent, 2);
            float s = 0.46f / Mathf.Max(0.0001f, len);
            model.localScale = Vector3.one * s;
            // 로컬 기준 울림통 바닥이 z=-0.11, 두께 중심이 y=0이 되도록
            Vector3 lo = LocalMin(model, parent), hi = LocalMax(model, parent);
            model.localPosition += new Vector3(-(lo.x + hi.x) * 0.5f, -(lo.y + hi.y) * 0.5f + 0.0f, -0.11f - lo.z);
        }

        static float LocalExtent(Transform model, Transform parent, int axis) => LocalMax(model, parent)[axis] - LocalMin(model, parent)[axis];

        static Vector3 LocalMin(Transform model, Transform parent)
        {
            var v = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            foreach (var p in MeshCorners(model, parent)) v = Vector3.Min(v, p);
            return v;
        }
        static Vector3 LocalMax(Transform model, Transform parent)
        {
            var v = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (var p in MeshCorners(model, parent)) v = Vector3.Max(v, p);
            return v;
        }
        static System.Collections.Generic.IEnumerable<Vector3> MeshCorners(Transform model, Transform parent)
        {
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    yield return parent.InverseTransformPoint(mf.transform.TransformPoint(c));
                }
            }
        }

        static void ApplyMaterials(GameObject go, string fbx)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material m;
                if (fbx == LyreFbx) m = Load<Material>(Root + "/Lyre/M_Lyre.mat");
                else m = r.name.ToLowerInvariant().EndsWith("_glass") ? Load<Material>(Root + "/Hourglass/M_Hourglass_Glass.mat") : Load<Material>(Root + "/Hourglass/M_Hourglass_Body.mat");
                var arr = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < arr.Length; i++) arr[i] = m;
                if (fbx == HourglassFbx)
                {
                    var mask = Load<Material>(Root + "/Shaders/M_InteractOutline_Mask.mat");
                    var line = Load<Material>(Root + "/Shaders/M_InteractOutline_White.mat");
                    if (mask && line) { System.Array.Resize(ref arr, arr.Length + 2); arr[arr.Length - 2] = mask; arr[arr.Length - 1] = line; }
                }
                r.sharedMaterials = arr;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is MeshRenderer mr) mr.receiveGI = ReceiveGI.LightProbes;
            }
        }

        static Bounds RenderBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var f = FindDeep(t.GetChild(i), name); if (f) return f; }
            return null;
        }
    }
}
