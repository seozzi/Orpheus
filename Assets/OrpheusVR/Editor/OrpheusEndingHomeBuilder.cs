using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OrpheusVR.Editor
{
    /// <summary>
    /// Tools > Orpheus VR > Build Ending Home
    /// 엔딩 씬 Orpheus_Ending_Home(고대 그리스 집 침실)을 새로 만듦. 동굴 씬(Orpheus_VR_Main)은 건드리지 않음.
    /// - 방: 테라코타 타일 바닥 + 조약돌 모자이크, 회벽 + 붉은 황토 징두리 + 메안더(그리스 뇌문) 띠, 나무 들보, 도리아식 기둥 2개
    /// - 서쪽 창: 대리석 창틀, 열린 덧문, 창밖 바다 언덕 파노라마(Poly Haven cape_hill)
    /// - 침대(돌린 다리, 메안더 상감 머리판), 리넨 시트·양모 담요(늘어지는 천 메시), 베개 2개
    ///   잠든 에우리디케(성공) / 개어 둔 그녀의 옷(실패)
    /// - 벽 부조판(JourneyTablet): 실행 중 동굴 경로·시간·놓친 곳이 새겨짐
    /// - 소품: 협탁·기름등잔·석류 그릇, 궤짝 위 리라, 암포라 2, 대리석 흉상, 바구니·항아리, 의자, 문 휘장
    /// 텍스처·소품은 Poly Haven CC0 (ThirdParty/PolyHaven). 조명은 굽기(Baked) 전제 → Bake Ending Home Lighting.
    /// 다시 실행하면 씬과 생성 메시를 통째로 새로 만듦(멱등).
    /// </summary>
    public static class OrpheusEndingHomeBuilder
    {
        const string ScenePath = OrpheusEnding.HomeScenePath;
        const string SleepingTexPath = "Assets/OrpheusVR/Hologram/Textures/eurydice_sleeping.png";
        // 잠든 에우리디케 자리 (Bed 그룹 기준): 쿼드를 눕혀(x 90°) 머리가 베개 쪽 +z로 오게 y 90°, 베개 쪽이 살짝 높게
        static readonly Vector3 SleepingPos = new Vector3(-0.38f, 0.743f, -0.06f); // 베개 꼭대기(0.765) 위로 머리, 발은 담요 위
        static readonly Quaternion SleepingRot = Quaternion.Euler(-2.8f, 0f, 0f) * Quaternion.Euler(90f, 90f, 0f);
        static readonly Vector3 SleepingScale = new Vector3(1.75f, 1.75f * 604f / 1788f, 1f); // 이미지 1788x604
        const string Dir = "Assets/OrpheusVR/Ending";
        const string MatDir = Dir + "/Materials";
        const string TexDir = Dir + "/Textures";
        const string MeshPath = Dir + "/Meshes/EndingHomeMeshes.asset";
        const string PH = "Assets/OrpheusVR/ThirdParty/PolyHaven";
        const string OverlayMatPath = "Assets/OrpheusVR/Resources/Ending/EndingOverlay.mat";
        static readonly Vector3 RoomOrigin = new Vector3(200f, 0f, 0f); // 동굴(x -10~60, z 0~160)과 겹치지 않는 곳

        // 방 치수 (로컬, m)
        const float HalfX = 3f, HalfZ = 2.5f, Height = 3.4f, WallT = 0.2f;

        static Transform root;
        static readonly List<Mesh> meshes = new List<Mesh>();
        static Material plaster, ochre, frieze, tiles, pebbles, marble, marbleDark, wood, linen, wool, satinIndigo, terracotta, blackGlaze, brass, pomegranate, windowView, eurydiceSleep;
        static Material inkGroove, inkGold, inkSolo, inkDot, eurydiceIconMat;

        [MenuItem("Tools/Orpheus VR/Build Ending Home (Greek bedroom)")]
        public static void Build()
        {
            // 열린 씬(다른 작업 중일 수 있음)은 건드리지 않고 엔딩 씬만 추가로 열어 만들므로 저장 여부와 무관
            Directory.CreateDirectory(MatDir); Directory.CreateDirectory(TexDir); Directory.CreateDirectory(Dir + "/Meshes");
            Directory.CreateDirectory(Path.GetDirectoryName(OverlayMatPath));
            try
            {
                EditorUtility.DisplayProgressBar("Ending Home", "텍스처 설정", 0.1f);
                ConfigureTextures();
                EditorUtility.DisplayProgressBar("Ending Home", "재질", 0.25f);
                MakeMaterials();

                // 현재 열린 씬(다른 작업)을 건드리지 않도록 엔딩 씬은 추가로 열어서 만들고 저장 후 닫음
                if (File.Exists(ScenePath)) AssetDatabase.DeleteAsset(ScenePath);
                if (File.Exists(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
                Scene active = SceneManager.GetActiveScene();
                bool hadScene = active.IsValid() && !string.IsNullOrEmpty(active.path);
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, hadScene ? NewSceneMode.Additive : NewSceneMode.Single);
                SceneManager.SetActiveScene(scene);
                meshes.Clear();

                root = new GameObject("ENDING - Greek Home").transform;
                root.position = RoomOrigin;
                EditorUtility.DisplayProgressBar("Ending Home", "방", 0.4f);
                BuildRoom();
                BuildWindow();
                EditorUtility.DisplayProgressBar("Ending Home", "침대", 0.55f);
                var home = BuildBed();
                EditorUtility.DisplayProgressBar("Ending Home", "부조판", 0.65f);
                home.tablet = BuildTablet();
                EditorUtility.DisplayProgressBar("Ending Home", "소품", 0.75f);
                BuildFurniture();
                BuildLighting(scene);

                var spawn = Anchor("Player spawn (wake up)", new Vector3(0.95f, 0f, 0.7f));
                var look = Anchor("Look at (bed and tablet)", new Vector3(-0.65f, 1.25f, 1.7f));
                home.spawn = spawn; home.lookAt = look;

                SaveMeshes();
                EditorSceneManager.SaveScene(scene, ScenePath);
                if (hadScene)
                {
                    SceneManager.SetActiveScene(active);
                    EditorSceneManager.CloseScene(scene, true);
                }
                Debug.Log("[Ending Home] 생성 완료: " + ScenePath + " (메시 " + meshes.Count + "개). 다음: Tools > Orpheus VR > Bake Ending Home Lighting");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        /// <summary>엔딩 씬만 열어 라이트맵을 구움 (구운 뒤 원래 씬 구성으로 되돌림)</summary>
        [MenuItem("Tools/Orpheus VR/Bake Ending Home Lighting")]
        public static void Bake()
        {
            if (AnyDirtyScene()) { Debug.LogError("[Ending Home] 저장하지 않은 씬이 있어 중단합니다."); return; }
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SceneManager.SetActiveScene(scene);
            void Done()
            {
                Lightmapping.bakeCompleted -= Done;
                EditorSceneManager.SaveScene(scene);
                if (setup != null && setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup);
                Debug.Log("[Ending Home] 라이트맵 굽기 완료");
            }
            Lightmapping.bakeCompleted += Done;
            if (!Lightmapping.BakeAsync()) { Lightmapping.bakeCompleted -= Done; Debug.LogError("[Ending Home] 굽기를 시작하지 못했습니다."); }
        }

        static bool AnyDirtyScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++) if (SceneManager.GetSceneAt(i).isDirty) return true;
            return false;
        }

        // ── 텍스처 ─────────────────────────────────────────
        static void ConfigureTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { PH }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (!ti) continue;
                bool changed = false;
                bool normal = p.Contains("_nor_gl_");
                bool sky = p.Contains("/Sky/");
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
                int max = sky ? 4096 : 1024;
                if (ti.maxTextureSize != max) { ti.maxTextureSize = max; changed = true; }
                if (sky)
                {
                    if (ti.mipmapEnabled) { ti.mipmapEnabled = false; changed = true; }
                    if (ti.wrapModeU != TextureWrapMode.Repeat || ti.wrapModeV != TextureWrapMode.Clamp) { ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; changed = true; }
                }
                if (changed) ti.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { PH }))
            {
                var mi = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                if (!mi) continue;
                if (!mi.generateSecondaryUV || mi.materialImportMode != ModelImporterMaterialImportMode.None)
                {
                    mi.generateSecondaryUV = true;
                    mi.materialImportMode = ModelImporterMaterialImportMode.None; // 재질은 아래에서 직접 만듦
                    mi.SaveAndReimport();
                }
            }
            MeanderTexture();
            RingTexture();
        }

        /// <summary>그리스 뇌문(메안더) 띠: 붉은 황토 바탕에 검은 문양, 위아래 테두리선</summary>
        static void MeanderTexture()
        {
            string path = TexDir + "/meander_frieze.png";
            if (File.Exists(path)) return;
            const int unit = 8, period = 8, rows = 12, periods = 8; // 8×8 문양 + 위아래 여백·테두리
            int w = unit * period * periods, h = unit * rows;
            var bg = new Color(0.62f, 0.27f, 0.15f); var ink = new Color(0.09f, 0.07f, 0.06f);
            string[] key =
            {
                "XXXXXXX.",
                "X.....X.",
                "X.XXX.X.",
                "X.X.X.X.",
                "X.X...X.",
                "X.XXXXX.",
                "X.......",
                "XXXXXXXX",
            };
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            for (int y = 0; y < h; y++)
            {
                int gy = y / unit; // 0(아래)~11(위)
                for (int x = 0; x < w; x++)
                {
                    int gx = (x / unit) % period;
                    bool on;
                    if (gy == 0 || gy == rows - 1) on = true;        // 테두리선
                    else if (gy == 1 || gy == rows - 2) on = false;  // 여백
                    else { int ky = rows - 3 - gy; on = key[ky][gx] == 'X'; } // 2..9 → 문양 0..7 (위에서부터)
                    tex.SetPixel(x, y, on ? ink : bg);
                }
            }
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.wrapMode = TextureWrapMode.Repeat; ti.filterMode = FilterMode.Bilinear; ti.maxTextureSize = 1024; ti.SaveAndReimport();
        }

        /// <summary>암포라 몸통의 흑회식 띠 (가로로 반복되는 원·잎 무늬)</summary>
        static void RingTexture()
        {
            string path = TexDir + "/amphora_band.png";
            if (File.Exists(path)) return;
            int w = 512, h = 64;
            var bg = new Color(0.72f, 0.38f, 0.2f); var ink = new Color(0.08f, 0.06f, 0.05f);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x % 64) / 64f - 0.5f, v = y / (float)h - 0.5f;
                    bool leaf = Mathf.Abs(u) * 2.2f + Mathf.Abs(v) * 1.4f < 0.62f && v > -0.32f; // 잎 모양 (팔메트 단순화)
                    bool line = y < 4 || y >= h - 4 || (y > 7 && y < 10);
                    tex.SetPixel(x, y, leaf || line ? ink : bg);
                }
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.wrapMode = TextureWrapMode.Repeat; ti.maxTextureSize = 512; ti.SaveAndReimport();
        }

        // ── 재질 ───────────────────────────────────────────
        static void MakeMaterials()
        {
            plaster = Lit("Home plaster", "plastered_wall", new Color(0.96f, 0.92f, 0.84f), 0.15f, 0.8f);
            ochre = Lit("Home ochre dado", "plastered_wall", new Color(0.66f, 0.27f, 0.17f), 0.2f, 0.8f);
            frieze = Lit("Home meander frieze", null, Color.white, 0.25f, 0f, TexDir + "/meander_frieze.png");
            tiles = Lit("Home terracotta floor", "patterned_terracotta_tiling", new Color(1f, 0.93f, 0.86f), 0.25f, 1f);
            pebbles = Lit("Home pebble mosaic", "multicolored_pebble_floor", new Color(0.95f, 0.92f, 0.86f), 0.3f, 1f);
            marble = Lit("Home marble", "marble_01", Color.white, 0.6f, 0.6f);
            marbleDark = Lit("Home marble (frame)", "marble_01", new Color(0.78f, 0.74f, 0.68f), 0.55f, 0.6f);
            wood = Lit("Home dark wood", "dark_wood", new Color(0.85f, 0.72f, 0.6f), 0.35f, 1f);
            linen = Lit("Home linen", "crepe_satin", new Color(0.97f, 0.94f, 0.88f), 0.3f, 0.6f);
            wool = Lit("Home saffron wool", "knitted_fleece", new Color(0.86f, 0.52f, 0.22f), 0.1f, 1f);
            satinIndigo = Lit("Home indigo cloth", "crepe_satin", new Color(0.24f, 0.28f, 0.5f), 0.35f, 0.6f);
            terracotta = Lit("Home terracotta", "ceramic_pot", new Color(1f, 0.62f, 0.42f), 0.35f, 0.5f);
            blackGlaze = Lit("Home black glaze", null, new Color(0.07f, 0.06f, 0.05f), 0.7f, 0f);
            brass = Lit("Home bronze", "brass_pot_01", new Color(1f, 0.85f, 0.6f), 0.65f, 1f);
            brass.SetFloat("_Metallic", 0.85f);
            pomegranate = Lit("Home pomegranate", null, new Color(0.55f, 0.08f, 0.07f), 0.55f, 0f);
            foreach (var m in new[] { linen, wool, satinIndigo }) DoubleSided(m);
            // marble_01은 바닥용 대리석 타일 → 이음매가 안 보이도록 한 장을 크게 (약 3m)
            foreach (var m in new[] { marble, marbleDark }) { m.SetTextureScale("_BaseMap", Vector2.one * 0.33f); m.SetTextureScale("_BumpMap", Vector2.one * 0.33f); }

            windowView = LoadOrCreate(MatDir + "/Home window view.mat", "OrpheusVR/Ending Window View");
            windowView.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(PH + "/Sky/cape_hill.jpg"));
            windowView.SetFloat("_Exposure", 1.35f);
            windowView.SetFloat("_Rotation", 120f);

            // 잠든 에우리디케: 홀로그램 셰이더 그대로 (불투명도만 높임). 위에서 내려다본 반듯이 누워 잠든 모습
            // (eurydice_lying_peaceful_green.mp4 한 프레임을 크로마키로 뺀 PNG, 머리가 왼쪽)
            var standing = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/OrpheusVR/Hologram/Textures/eurydice_standing_softglow.png");
            var sleeping = AssetDatabase.LoadAssetAtPath<Texture2D>(SleepingTexPath);
            eurydiceSleep = LoadOrCreate(MatDir + "/Home Eurydice sleeping.mat", "OrpheusVR/Eurydice Unlit Dissolve");
            eurydiceSleep.SetTexture("_MainTex", sleeping);
            eurydiceSleep.SetFloat("_Opacity", 0.93f);
            eurydiceSleep.SetFloat("_Dissolve", 0f);
            eurydiceSleep.SetFloat("_GlowOpacity", 0.06f);
            eurydiceIconMat = LoadOrCreate(MatDir + "/Tablet Eurydice icon.mat", "OrpheusVR/Eurydice Unlit Dissolve");
            eurydiceIconMat.SetTexture("_MainTex", standing);
            eurydiceIconMat.SetFloat("_Dissolve", 0f);
            eurydiceIconMat.renderQueue = 3100;

            inkGroove = Unlit("Tablet carved groove", new Color(0.24f, 0.19f, 0.15f));
            inkGold = Unlit("Tablet gold path", new Color(1f, 0.78f, 0.36f));
            inkSolo = Unlit("Tablet walked alone", new Color(0.66f, 0.84f, 0.95f));
            inkDot = Unlit("Tablet stop dot", new Color(0.82f, 0.6f, 0.26f));

            var overlay = AssetDatabase.LoadAssetAtPath<Material>(OverlayMatPath);
            if (!overlay)
            {
                overlay = new Material(Shader.Find("OrpheusVR/Ending Overlay"));
                AssetDatabase.CreateAsset(overlay, OverlayMatPath);
            }
            AssetDatabase.SaveAssets();
        }

        static Material Lit(string name, string ph, Color tint, float smooth, float bump, string texPath = null)
        {
            var m = LoadOrCreate(MatDir + "/" + name + ".mat", "Universal Render Pipeline/Lit");
            Texture2D baseTex = null, nor = null;
            if (texPath != null) baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            else if (ph != null)
            {
                string folder = AssetDatabase.IsValidFolder(PH + "/Textures/" + ph) ? PH + "/Textures/" + ph : PH + "/Models/" + ph + "/textures";
                baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/" + ph + "_diff_1k.jpg");
                nor = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/" + ph + "_nor_gl_1k.jpg");
            }
            m.SetTexture("_BaseMap", baseTex);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (nor && bump > 0f) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
            else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Unlit(string name, Color c)
        {
            var m = LoadOrCreate(MatDir + "/" + name + ".mat", "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void DoubleSided(Material m)
        {
            m.SetFloat("_Cull", 0f);
            m.doubleSidedGI = true;
            EditorUtility.SetDirty(m);
        }

        static Material LoadOrCreate(string path, string shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != sh) m.shader = sh;
            return m;
        }

        // ── 방 ─────────────────────────────────────────────
        static void BuildRoom()
        {
            var g = Group("Room");
            // 바닥·천장
            Box(g, "Floor - terracotta tiles", new Vector3(0f, -0.05f, 0f), new Vector3(2 * HalfX + 2 * WallT, 0.1f, 2 * HalfZ + 2 * WallT), tiles, 0.6f, true);
            Box(g, "Mosaic border - marble", new Vector3(-0.35f, 0.005f, -0.95f), new Vector3(2.9f, 0.01f, 2.0f), marbleDark, 1f, false); // 면이 겹치지 않도록 높이 차를 cm 단위로
            Box(g, "Mosaic - pebbles", new Vector3(-0.35f, 0.01f, -0.95f), new Vector3(2.6f, 0.01f, 1.7f), pebbles, 0.9f, false);
            Box(g, "Ceiling - plaster", new Vector3(0f, Height + 0.05f, 0f), new Vector3(2 * HalfX + 2 * WallT, 0.1f, 2 * HalfZ + 2 * WallT), plaster, 0.5f, false);
            for (int i = 0; i < 5; i++)
                Box(g, "Ceiling beam " + i, new Vector3(-2.4f + i * 1.2f, Height - 0.09f, 0f), new Vector3(0.16f, 0.18f, 2 * HalfZ), wood, 1f, false);

            // 벽 (안쪽 면: 북 z=+2.5 / 남 z=-2.5 / 서 x=-3 / 동 x=+3)
            float zN = HalfZ + WallT / 2, zS = -HalfZ - WallT / 2, xW = -HalfX - WallT / 2, xE = HalfX + WallT / 2;
            float fullX = 2 * HalfX + 2 * WallT, fullZ = 2 * HalfZ + 2 * WallT;
            Box(g, "Wall N", new Vector3(0f, Height / 2, zN), new Vector3(fullX, Height, WallT), plaster, 0.5f, true);
            Box(g, "Wall E", new Vector3(xE, Height / 2, 0f), new Vector3(WallT, Height, fullZ), plaster, 0.5f, true);
            // 남쪽 벽: 문 x 1.0~2.0, 높이 2.3
            WallSegmentX(g, "Wall S", zS, -HalfX - WallT, 1.0f, 0f, Height);
            WallSegmentX(g, "Wall S", zS, 2.0f, HalfX + WallT, 0f, Height);
            WallSegmentX(g, "Wall S above door", zS, 1.0f, 2.0f, 2.3f, Height);
            // 서쪽 벽: 창 z -0.6~0.9, 높이 0.9~2.5
            WallSegmentZ(g, "Wall W", xW, -HalfZ - WallT, -0.6f, 0f, Height);
            WallSegmentZ(g, "Wall W", xW, 0.9f, HalfZ + WallT, 0f, Height);
            WallSegmentZ(g, "Wall W below window", xW, -0.6f, 0.9f, 0f, 0.9f);
            WallSegmentZ(g, "Wall W above window", xW, -0.6f, 0.9f, 2.5f, Height);

            // 붉은 황토 징두리(0~0.95m)와 메안더 띠(2.55~2.75m)
            const float skin = 0.02f;
            Box(g, "Dado N", new Vector3(0f, 0.475f, HalfZ - skin / 2), new Vector3(2 * HalfX, 0.95f, skin), ochre, 0.5f, false);
            Box(g, "Dado E", new Vector3(HalfX - skin / 2, 0.475f, 0f), new Vector3(skin, 0.95f, 2 * HalfZ - 2 * skin), ochre, 0.5f, false);
            Box(g, "Dado W", new Vector3(-HalfX + skin / 2, 0.45f, 0f), new Vector3(skin, 0.9f, 2 * HalfZ - 2 * skin), ochre, 0.5f, false);
            Box(g, "Dado S", new Vector3(-1f, 0.475f, -HalfZ + skin / 2), new Vector3(4f, 0.95f, skin), ochre, 0.5f, false);
            Box(g, "Dado S", new Vector3(2.5f, 0.475f, -HalfZ + skin / 2), new Vector3(1f, 0.95f, skin), ochre, 0.5f, false);
            Frieze(g, "Frieze N", new Vector3(0f, 2.65f, HalfZ - skin / 2), 2 * HalfX, 0f);
            Frieze(g, "Frieze S", new Vector3(0f, 2.65f, -HalfZ + skin / 2), 2 * HalfX, 180f);
            Frieze(g, "Frieze E", new Vector3(HalfX - skin / 2, 2.65f, 0f), 2 * HalfZ - 2 * skin, 90f);
            Frieze(g, "Frieze W", new Vector3(-HalfX + skin / 2, 2.65f, 0f), 2 * HalfZ - 2 * skin, -90f);
            // 징두리 위 얇은 몰딩
            Box(g, "Dado cap N", new Vector3(0f, 0.965f, HalfZ - 0.025f), new Vector3(2 * HalfX, 0.03f, 0.05f), marbleDark, 1f, false);
            Box(g, "Dado cap E", new Vector3(HalfX - 0.025f, 0.965f, -0.025f), new Vector3(0.05f, 0.03f, 2 * HalfZ - 0.05f), marbleDark, 1f, false);

            // 도리아식 기둥 2개 (침대 머리 양옆)
            Column(g, "Column L", new Vector3(-2.3f, 0f, 2.15f));
            Column(g, "Column R", new Vector3(1.1f, 0f, 2.15f));

            // 문 휘장 (남쪽 문)
            var curtain = Node(g, "Door curtain - indigo", new Vector3(1.5f, 0f, -HalfZ + 0.06f), Quaternion.identity);
            Attach(curtain, CurtainMesh(1.1f, 2.3f, 9, 0.05f), satinIndigo, false);
            Box(g, "Door lintel - wood", new Vector3(1.5f, 2.33f, -HalfZ + 0.04f), new Vector3(1.2f, 0.08f, 0.08f), wood, 1f, false);
        }

        static void WallSegmentX(Transform g, string name, float z, float x0, float x1, float y0, float y1)
            => Box(g, name, new Vector3((x0 + x1) / 2, (y0 + y1) / 2, z), new Vector3(x1 - x0, y1 - y0, WallT), plaster, 0.5f, true);
        static void WallSegmentZ(Transform g, string name, float x, float z0, float z1, float y0, float y1)
            => Box(g, name, new Vector3(x, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(WallT, y1 - y0, z1 - z0), plaster, 0.5f, true);

        static void Frieze(Transform g, string name, Vector3 pos, float length, float yaw)
        {
            // 0.2m 높이 띠, 문양 한 반복 ≈ 0.27m
            var t = Node(g, name, pos, Quaternion.Euler(0f, yaw, 0f));
            var m = BoxMesh(new Vector3(length, 0.2f, 0.02f), 1f);
            var uv = m.uv;
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(uv[i].x * (length / 2.2f) / length, uv[i].y / 0.2f);
            // 앞뒤 면만 의미 있음. 가로 반복 수 = 길이 / 2.2m(텍스처 한 장 = 8반복)
            var verts = m.vertices;
            for (int i = 0; i < verts.Length; i++) uv[i] = new Vector2(verts[i].x / 2.2f, verts[i].y / 0.2f + 0.5f);
            m.uv = uv;
            Attach(t, m, frieze, true);
        }

        static void Column(Transform g, string name, Vector3 pos)
        {
            var t = Node(g, name, pos, Quaternion.identity);
            Attach(Node(t, "Base", Vector3.zero, Quaternion.identity), Lathe(new[] { V(0.24f, 0f), V(0.24f, 0.06f), V(0.21f, 0.1f), V(0.19f, 0.12f), V(0f, 0.12f) }, 28, false), marble, true);
            // 기둥 몸통: 엔타시스(가운데가 살짝 부풂)
            var shaft = new List<Vector2>();
            for (int i = 0; i <= 10; i++) { float y = 0.12f + i * 0.295f; float r = 0.175f - 0.03f * (i / 10f) + 0.008f * Mathf.Sin(Mathf.PI * i / 10f); shaft.Add(V(r, y)); }
            Attach(Node(t, "Shaft", Vector3.zero, Quaternion.identity), Lathe(shaft.ToArray(), 28, true), marble, true);
            Attach(Node(t, "Echinus", Vector3.zero, Quaternion.identity), Lathe(new[] { V(0.145f, 3.07f), V(0.17f, 3.12f), V(0.22f, 3.2f), V(0.24f, 3.24f), V(0f, 3.24f) }, 28, false), marble, true);
            Box(t, "Abacus", new Vector3(0f, 3.32f, 0f), new Vector3(0.52f, 0.16f, 0.52f), marble, 1f, false);
        }

        // ── 창 ─────────────────────────────────────────────
        static void BuildWindow()
        {
            var g = Group("Window (west) and view");
            float x = -HalfX;
            Box(g, "Sill - marble", new Vector3(x - 0.02f, 0.885f, 0.15f), new Vector3(0.34f, 0.07f, 1.72f), marble, 1f, true);
            Box(g, "Lintel - marble", new Vector3(x + 0.01f, 2.555f, 0.15f), new Vector3(0.26f, 0.12f, 1.77f), marble, 1f, false);
            Box(g, "Jamb S - marble", new Vector3(x + 0.01f, 1.7f, -0.62f), new Vector3(0.25f, 1.58f, 0.09f), marble, 1f, false);
            Box(g, "Jamb N - marble", new Vector3(x + 0.01f, 1.7f, 0.92f), new Vector3(0.25f, 1.58f, 0.09f), marble, 1f, false);
            // 열린 덧문 (바깥으로 젖혀짐)
            var s1 = Node(g, "Shutter S", new Vector3(x - WallT, 1.7f, -0.6f), Quaternion.Euler(0f, 70f, 0f));
            Box(s1, "Panel", new Vector3(0f, 0f, -0.37f), new Vector3(0.04f, 1.5f, 0.72f), wood, 1f, false);
            var s2 = Node(g, "Shutter N", new Vector3(x - WallT, 1.7f, 0.9f), Quaternion.Euler(0f, -70f, 0f));
            Box(s2, "Panel", new Vector3(0f, 0f, 0.37f), new Vector3(0.04f, 1.5f, 0.72f), wood, 1f, false);
            // 창턱의 작은 화병
            Prop(g, "ceramic_vase_03", "Sill vase", new Vector3(x - 0.02f, 0.9f, 0.62f), 0f, 0.6f);

            // 창밖: 방 전체를 감싼 큰 구 안쪽에 바다 언덕 파노라마 (벽에 가려 창으로만 보임)
            var view = Node(g, "Window view - cape_hill panorama", new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            var mf = view.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            var mr = view.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = windowView;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            view.localScale = Vector3.one * 120f;
        }

        // ── 침대 ───────────────────────────────────────────
        static EndingHome BuildBed()
        {
            var home = root.gameObject.AddComponent<EndingHome>();
            var g = Group("Bed");
            g.localPosition = new Vector3(-0.6f, 0f, 1.425f); // 침대 중심 (머리 쪽 = +z, 북쪽 벽)
            const float W = 1.7f, L = 2.05f;
            var leg = Lathe(new[] { V(0.045f, 0f), V(0.03f, 0.04f), V(0.035f, 0.12f), V(0.055f, 0.18f), V(0.035f, 0.24f), V(0.03f, 0.33f), V(0.05f, 0.38f), V(0.05f, 0.44f), V(0f, 0.44f) }, 16, false);
            foreach (var c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                Attach(Node(g, "Leg", new Vector3(c.x * (W / 2 - 0.05f), 0f, c.y * (L / 2 - 0.05f)), Quaternion.identity), leg, wood, true);
            Box(g, "Rail L", new Vector3(-W / 2 + 0.035f, 0.37f, 0f), new Vector3(0.07f, 0.12f, L), wood, 1f, false);
            Box(g, "Rail R", new Vector3(W / 2 - 0.035f, 0.37f, 0f), new Vector3(0.07f, 0.12f, L), wood, 1f, false);
            Box(g, "Rail foot", new Vector3(0f, 0.365f, -L / 2 + 0.035f), new Vector3(W - 0.15f, 0.11f, 0.07f), wood, 1f, false); // 옆 레일 사이에 끼워 면 겹침 없앰
            Box(g, "Slats", new Vector3(0f, 0.405f, 0f), new Vector3(W - 0.16f, 0.03f, L - 0.16f), wood, 1f, false);
            Box(g, "Mattress", new Vector3(0f, 0.52f, 0f), new Vector3(W - 0.1f, 0.2f, L - 0.1f), linen, 1f, false);
            // 머리판: 돌린 기둥 + 판 + 메안더 상감
            var post = Lathe(new[] { V(0.05f, 0f), V(0.04f, 0.4f), V(0.06f, 0.46f), V(0.04f, 0.52f), V(0.04f, 1.05f), V(0.06f, 1.1f), V(0.05f, 1.16f), V(0.03f, 1.2f), V(0f, 1.22f) }, 16, false);
            Attach(Node(g, "Head post L", new Vector3(-W / 2 + 0.05f, 0f, L / 2 - 0.04f), Quaternion.identity), post, wood, true);
            Attach(Node(g, "Head post R", new Vector3(W / 2 - 0.05f, 0f, L / 2 - 0.04f), Quaternion.identity), post, wood, true);
            Box(g, "Headboard", new Vector3(0f, 0.85f, L / 2 - 0.035f), new Vector3(W - 0.12f, 0.5f, 0.045f), wood, 1f, false);
            var inlay = Node(g, "Headboard meander inlay", new Vector3(0f, 0.98f, L / 2 - 0.068f), Quaternion.identity);
            var im = BoxMesh(new Vector3(W - 0.3f, 0.13f, 0.01f), 1f);
            var uv = im.uv; var vv = im.vertices; for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(vv[i].x / 1.4f, vv[i].y / 0.13f + 0.5f); im.uv = uv;
            Attach(inlay, im, frieze, true);
            var footPost = Lathe(new[] { V(0.05f, 0f), V(0.04f, 0.4f), V(0.06f, 0.46f), V(0.04f, 0.56f), V(0.05f, 0.62f), V(0f, 0.66f) }, 16, false);
            Attach(Node(g, "Foot post L", new Vector3(-W / 2 + 0.05f, 0f, -L / 2 + 0.04f), Quaternion.identity), footPost, wood, true);
            Attach(Node(g, "Foot post R", new Vector3(W / 2 - 0.05f, 0f, -L / 2 + 0.04f), Quaternion.identity), footPost, wood, true);
            AddCollider(g, new Vector3(0f, 0.4f, 0f), new Vector3(W, 0.8f, L));

            // 리넨 시트(전체)와 사프란 양모 담요(발치~허리)
            Attach(Node(g, "Sheet - linen", new Vector3(0f, 0.636f, -0.03f), Quaternion.identity), Drape(W - 0.06f, L - 0.16f, 0.19f, 0.19f, 0.003f, 0.008f, 11), linen, false); // 매트리스보다 넓고 1.6cm 위 // 천은 라이트맵 대신 라이트 프로브 (얼룩 방지)
            Attach(Node(g, "Blanket - saffron wool", new Vector3(0f, 0.672f, -0.52f), Quaternion.identity), Drape(W + 0.02f, 1.0f, 0.23f, 0.26f, 0.01f, 0.02f, 5), wool, false);
            // 베개 둘 (그녀 쪽 = 창 쪽, 내 쪽은 눌린 자국)
            var pillow = Pillow();
            var p1 = Node(g, "Pillow - hers", new Vector3(-0.38f, 0.69f, 0.75f), Quaternion.Euler(0f, 3f, 0f)); p1.localScale = new Vector3(1f, 1f, 1f);
            Attach(p1, pillow, linen, false);
            var p2 = Node(g, "Pillow - mine (pressed)", new Vector3(0.38f, 0.675f, 0.72f), Quaternion.Euler(0f, -6f, 4f)); p2.localScale = new Vector3(1f, 0.7f, 1f);
            Attach(p2, pillow, linen, false);

            // 잠든 에우리디케 (성공): 침대에 반듯이 누운 2D 홀로그램. 머리는 베개(+z), 얼굴은 위로
            var she = Node(g, "Eurydice sleeping (brought back)", SleepingPos, SleepingRot);
            var img = Node(she, "Image", Vector3.zero, Quaternion.identity);
            img.localScale = SleepingScale;
            var qf = img.gameObject.AddComponent<MeshFilter>(); qf.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var qr = img.gameObject.AddComponent<MeshRenderer>(); qr.sharedMaterial = eurydiceSleep;
            qr.shadowCastingMode = ShadowCastingMode.Off; qr.receiveShadows = false;
            home.sleepingEurydice = she.gameObject;
            home.breathing = img;

            // 실패: 그녀의 자리에 개어 둔 옷과 금 허리띠
            var empty = Node(g, "Empty place - her folded dress", new Vector3(-0.4f, 0.72f, -0.62f), Quaternion.Euler(0f, 8f, 0f));
            Box(empty, "Folded peplos", new Vector3(0f, 0.025f, 0f), new Vector3(0.42f, 0.05f, 0.3f), linen, 1f, false);
            Box(empty, "Folded peplos top", new Vector3(0.01f, 0.06f, 0.01f), new Vector3(0.38f, 0.025f, 0.26f), linen, 1f, false);
            Attach(Node(empty, "Gold belt", new Vector3(0f, 0.075f, 0f), Quaternion.identity), Lathe(new[] { V(0.09f, 0f), V(0.1f, 0f), V(0.1f, 0.012f), V(0.09f, 0.012f), V(0.09f, 0f) }, 32, false), brass, false);
            home.emptyPlace = empty.gameObject;
            return home;
        }

        // ── 벽 부조판 ──────────────────────────────────────
        static JourneyTablet BuildTablet()
        {
            var t = Node(root, "Wall relief - journey tablet", new Vector3(-0.6f, 1.98f, HalfZ - 0.03f), Quaternion.identity);
            // 로컬 +z = 벽 안쪽. 앞면은 z = 0
            Box(t, "Slab - marble", new Vector3(0f, 0f, 0.03f), new Vector3(1.62f, 0.98f, 0.06f), marble, 0.7f, false);
            Box(t, "Frame top", new Vector3(0f, 0.525f, 0.01f), new Vector3(1.78f, 0.08f, 0.1f), marbleDark, 1f, false);
            Box(t, "Frame bottom", new Vector3(0f, -0.525f, 0.01f), new Vector3(1.78f, 0.08f, 0.1f), marbleDark, 1f, false);
            Box(t, "Frame left", new Vector3(-0.85f, 0f, 0.015f), new Vector3(0.08f, 0.97f, 0.09f), marbleDark, 1f, false); // 위아래 테와 앞면이 겹치지 않게 깊이 차
            Box(t, "Frame right", new Vector3(0.85f, 0f, 0.015f), new Vector3(0.08f, 0.97f, 0.09f), marbleDark, 1f, false);
            Box(t, "Shelf (ledge)", new Vector3(0f, -0.595f, -0.025f), new Vector3(1.9f, 0.05f, 0.17f), marbleDark, 1f, false);
            var tab = t.gameObject.AddComponent<JourneyTablet>();
            tab.grooveMaterial = inkGroove; tab.goldMaterial = inkGold; tab.soloMaterial = inkSolo; tab.dotMaterial = inkDot;
            tab.eurydiceMaterial = eurydiceIconMat;
            tab.eurydiceIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/OrpheusVR/Hologram/Textures/eurydice_standing_softglow.png");
            return tab;
        }

        // ── 소품 ───────────────────────────────────────────
        static void BuildFurniture()
        {
            var g = Group("Furniture and props");
            // 협탁 (세 다리 트라페자) + 기름등잔 + 석류 그릇
            var table = Node(g, "Side table (trapeza)", new Vector3(0.62f, 0f, 2.0f), Quaternion.identity);
            Attach(Node(table, "Top", new Vector3(0f, 0.56f, 0f), Quaternion.identity), Lathe(new[] { V(0f, 0f), V(0.27f, 0f), V(0.28f, 0.015f), V(0.28f, 0.035f), V(0f, 0.035f) }, 28, false), wood, true);
            var tleg = Lathe(new[] { V(0.022f, 0f), V(0.018f, 0.3f), V(0.025f, 0.5f), V(0.02f, 0.56f), V(0f, 0.56f) }, 10, false);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                Attach(Node(table, "Leg", new Vector3(Mathf.Cos(a) * 0.19f, 0f, Mathf.Sin(a) * 0.19f), Quaternion.identity), tleg, wood, true);
            }
            AddCollider(table, new Vector3(0f, 0.3f, 0f), new Vector3(0.56f, 0.6f, 0.56f));
            var lamp = Node(table, "Oil lamp - terracotta", new Vector3(-0.08f, 0.595f, 0.06f), Quaternion.Euler(0f, 30f, 0f));
            Attach(Node(lamp, "Body", Vector3.zero, Quaternion.identity), Lathe(new[] { V(0f, 0f), V(0.04f, 0f), V(0.055f, 0.02f), V(0.05f, 0.035f), V(0.015f, 0.045f), V(0.012f, 0.05f), V(0f, 0.05f) }, 20, false), terracotta, true);
            Box(lamp, "Nozzle", new Vector3(0.07f, 0.022f, 0f), new Vector3(0.06f, 0.022f, 0.03f), terracotta, 1f, false);
            Prop(table, "wooden_bowl_01", "Bowl", new Vector3(0.09f, 0.595f, -0.07f), 0f, 0.75f);
            for (int i = 0; i < 3; i++)
            {
                var pom = Node(table, "Pomegranate", new Vector3(0.09f + (i - 1) * 0.055f, 0.66f + (i == 1 ? 0.03f : 0f), -0.07f + (i == 1 ? 0.02f : -0.01f)), Quaternion.Euler(10f * i, 40f * i, 0f));
                pom.localScale = Vector3.one * 0.075f;
                Attach(pom, Resources.GetBuiltinResource<Mesh>("Sphere.fbx"), pomegranate, false, generateUv2: false);
            }

            // 침대 발치의 궤짝과 그 위에 놓인 리라
            var chest = Node(g, "Chest (kibotos)", new Vector3(-0.6f, 0f, 0.02f), Quaternion.identity);
            Box(chest, "Box", new Vector3(0f, 0.2f, 0f), new Vector3(1.0f, 0.4f, 0.46f), wood, 1f, false);
            Box(chest, "Lid", new Vector3(0f, 0.42f, 0f), new Vector3(1.04f, 0.05f, 0.5f), wood, 1f, false);
            for (int i = -1; i <= 1; i += 2) Box(chest, "Bronze strap", new Vector3(i * 0.32f, 0.22f, 0f), new Vector3(0.04f, 0.42f, 0.47f), brass, 1f, false);
            AddCollider(chest, new Vector3(0f, 0.22f, 0f), new Vector3(1.04f, 0.45f, 0.5f));
            Lyre(Node(chest, "Lyre (Orpheus)", new Vector3(0.12f, 0.45f, 0.02f), Quaternion.Euler(-80f, 25f, 0f)));

            // 창가 의자(디프로스) + 개어 둔 남색 천
            var stool = Node(g, "Stool (diphros)", new Vector3(-2.3f, 0f, -1.35f), Quaternion.Euler(0f, 20f, 0f));
            var sleg = Lathe(new[] { V(0.025f, 0f), V(0.02f, 0.15f), V(0.032f, 0.22f), V(0.022f, 0.36f), V(0.03f, 0.42f), V(0f, 0.42f) }, 10, false);
            foreach (var c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                Attach(Node(stool, "Leg", new Vector3(c.x * 0.2f, 0f, c.y * 0.16f), Quaternion.identity), sleg, wood, true);
            Box(stool, "Seat", new Vector3(0f, 0.44f, 0f), new Vector3(0.5f, 0.04f, 0.4f), wood, 1f, false);
            Box(stool, "Folded himation", new Vector3(0.02f, 0.485f, 0f), new Vector3(0.36f, 0.05f, 0.28f), satinIndigo, 1f, false);
            AddCollider(stool, new Vector3(0f, 0.25f, 0f), new Vector3(0.5f, 0.5f, 0.4f));

            // 북동쪽 구석의 암포라 둘
            Amphora(g, "Amphora tall", new Vector3(2.5f, 0f, 2.05f), 0.78f, 0f);
            Amphora(g, "Amphora small", new Vector3(2.02f, 0f, 2.22f), 0.6f, 35f);
            // 동쪽 벽: 항아리·바구니
            Prop(g, "ceramic_pot", "Clay pot", new Vector3(2.62f, 0f, 0.55f), 15f, 1f);
            Prop(g, "wicker_basket_02", "Wool basket", new Vector3(2.55f, 0f, -0.25f), -20f, 1f);
            // 남동쪽: 대리석 받침 위 흉상, 청동 항아리
            var ped = Node(g, "Pedestal - marble", new Vector3(2.45f, 0f, -1.85f), Quaternion.identity);
            Attach(ped, Lathe(new[] { V(0.2f, 0f), V(0.2f, 0.08f), V(0.15f, 0.12f), V(0.13f, 0.2f), V(0.13f, 0.9f), V(0.15f, 0.96f), V(0.19f, 1f), V(0.19f, 1.05f), V(0f, 1.05f) }, 24, false), marble, true);
            AddCollider(ped, new Vector3(0f, 0.52f, 0f), new Vector3(0.4f, 1.05f, 0.4f));
            Prop(g, "marble_bust_01", "Marble bust", new Vector3(2.45f, 1.05f, -1.85f), -130f, 1f);
            Prop(g, "brass_pot_01", "Bronze pot", new Vector3(1.95f, 0f, -2.15f), 0f, 1f);
        }

        static void Amphora(Transform g, string name, Vector3 pos, float h, float yaw)
        {
            var t = Node(g, name, pos, Quaternion.Euler(0f, yaw, 0f));
            float s = h;
            // 몸통 프로파일 (높이 1 기준): 발 → 몸통 → 어깨 → 목 → 입
            Attach(Node(t, "Foot", Vector3.zero, Quaternion.identity), Lathe(Scale(new[] { V(0f, 0f), V(0.12f, 0f), V(0.12f, 0.03f), V(0.08f, 0.06f), V(0.1f, 0.1f), V(0f, 0.1f) }, s), 24, false), blackGlaze, true);
            Attach(Node(t, "Body", Vector3.zero, Quaternion.identity), Lathe(Scale(new[] { V(0.1f, 0.1f), V(0.19f, 0.2f), V(0.25f, 0.35f), V(0.26f, 0.45f), V(0.24f, 0.58f), V(0.18f, 0.68f), V(0.1f, 0.74f) }, s), 28, true), terracotta, true);
            // 흑회식 띠
            var band = Lathe(Scale(new[] { V(0.252f, 0.35f), V(0.263f, 0.45f), V(0.243f, 0.55f) }, s), 28, true);
            var buv = band.uv; for (int i = 0; i < buv.Length; i++) buv[i] = new Vector2(buv[i].x * 6f, (band.vertices[i].y / s - 0.35f) / 0.2f); band.uv = buv;
            Attach(Node(t, "Black-figure band", Vector3.zero, Quaternion.identity), band, frieze, false);
            Attach(Node(t, "Neck", Vector3.zero, Quaternion.identity), Lathe(Scale(new[] { V(0.1f, 0.74f), V(0.075f, 0.8f), V(0.075f, 0.9f), V(0.11f, 0.95f), V(0.11f, 0.98f), V(0.09f, 0.98f), V(0.07f, 0.9f) }, s), 24, true), blackGlaze, true);
            // 손잡이 둘
            for (int i = -1; i <= 1; i += 2)
            {
                var hd = Node(t, "Handle", new Vector3(i * 0.135f * s, 0.8f * s, 0f), Quaternion.Euler(0f, 0f, i * 18f));
                Box(hd, "Grip", Vector3.zero, new Vector3(0.025f * s, 0.16f * s, 0.035f * s), blackGlaze, 1f, false);
            }
            AddCollider(t, new Vector3(0f, h / 2, 0f), new Vector3(0.5f * s, h, 0.5f * s));
        }

        static void Lyre(Transform t)
        {
            // 새 리라 모델(PR-01)이 있으면 그것을 쓴다
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(OrpheusVR.EditorTools.OrpheusPropModels.LyreFbx);
            if (model)
            {
                OrpheusVR.EditorTools.OrpheusPropModels.PrepareAssets();
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, t.gameObject.scene);
                go.name = "Lyre model (PR-01)";
                go.transform.SetParent(t, false);
                OrpheusVR.EditorTools.OrpheusPropModels.PlaceHomeLyre(go.transform);
                var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/OrpheusVR/Models/Lyre/M_Lyre.mat");
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true)) { r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
                return;
            }
            // (모델이 없을 때) 거북 등딱지 울림통 + 휘어진 두 팔 + 가로대 + 일곱 줄
            var shell = Node(t, "Tortoise shell", Vector3.zero, Quaternion.identity);
            shell.localScale = new Vector3(0.24f, 0.08f, 0.22f);
            Attach(shell, Resources.GetBuiltinResource<Mesh>("Sphere.fbx"), wood, false, generateUv2: false);
            for (int i = -1; i <= 1; i += 2)
            {
                var arm = Node(t, "Arm", new Vector3(i * 0.08f, 0.0f, 0.2f), Quaternion.Euler(90f, 0f, -i * 14f));
                arm.localScale = new Vector3(0.02f, 0.16f, 0.02f);
                Attach(arm, Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"), wood, false, generateUv2: false);
            }
            var yoke = Node(t, "Yoke", new Vector3(0f, 0f, 0.35f), Quaternion.Euler(0f, 0f, 90f));
            yoke.localScale = new Vector3(0.018f, 0.16f, 0.018f);
            Attach(yoke, Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"), brass, false, generateUv2: false);
            for (int i = 0; i < 7; i++)
            {
                float x = -0.06f + i * 0.02f;
                Box(t, "String", new Vector3(x, 0.042f, 0.2f), new Vector3(0.002f, 0.002f, 0.3f), brass, 1f, false);
            }
        }

        // ── 조명 ───────────────────────────────────────────
        static void BuildLighting(Scene scene)
        {
            var g = Group("Lighting (baked)");
            // 서쪽 창으로 들어오는 낮은 햇빛 → 바닥과 침대 발치에 빛 웅덩이
            var sun = Node(g, "Sun through window", Vector3.zero, Quaternion.LookRotation(new Vector3(1f, -0.5f, 0.3f).normalized));
            var sl = sun.gameObject.AddComponent<Light>();
            sl.type = LightType.Directional; sl.color = new Color(1f, 0.9f, 0.76f); sl.intensity = 3.2f;
            sl.lightmapBakeType = LightmapBakeType.Baked; sl.shadows = LightShadows.Soft; sl.shadowAngle = 1.5f;
            // 창에서 퍼지는 하늘빛 (면광원, 굽기 전용)
            var sky = Node(g, "Sky light from window", new Vector3(-HalfX + 0.02f, 1.7f, 0.15f), Quaternion.LookRotation(Vector3.right));
            var al = sky.gameObject.AddComponent<Light>();
            al.type = LightType.Rectangle; al.areaSize = new Vector2(1.5f, 1.6f); al.color = new Color(0.86f, 0.92f, 1f); al.intensity = 4f;
            al.lightmapBakeType = LightmapBakeType.Baked;
            // 방 안쪽을 살짝 채우는 따뜻한 반사광
            var fill = Node(g, "Warm bounce fill", new Vector3(0.5f, 2.6f, 0.3f), Quaternion.identity);
            var fl = fill.gameObject.AddComponent<Light>();
            fl.type = LightType.Point; fl.range = 6f; fl.color = new Color(1f, 0.85f, 0.7f); fl.intensity = 0.6f;
            fl.lightmapBakeType = LightmapBakeType.Baked; fl.shadows = LightShadows.None;

            var probe = Node(g, "Reflection probe (baked)", new Vector3(0f, 1.5f, 0f), Quaternion.identity);
            var rp = probe.gameObject.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked; rp.size = new Vector3(2 * HalfX, Height, 2 * HalfZ); rp.boxProjection = true; rp.resolution = 128;

            var lp = Node(g, "Light probes", Vector3.zero, Quaternion.identity).gameObject.AddComponent<LightProbeGroup>();
            var pts = new List<Vector3>();
            for (float x = -2.5f; x <= 2.51f; x += 1.25f) for (float z = -2f; z <= 2.01f; z += 1f) for (float y = 0.4f; y <= 2.6f; y += 1.1f) pts.Add(new Vector3(x, y, z));
            lp.probePositions = pts.ToArray();

            // 씬 환경: 안개 없음, 따뜻한 3색 주변광 (동굴 씬과 별개로 이 씬이 활성일 때 적용)
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.66f, 0.74f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.46f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.24f, 0.19f);
            RenderSettings.sun = sl;

            var ls = new LightingSettings
            {
                name = "Ending Home Lighting",
                bakedGI = true,
                realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
                lightmapResolution = 22f,
                lightmapPadding = 2,
                lightmapMaxSize = 1024,
                lightmapCompression = LightmapCompression.NormalQuality,
                directionalityMode = LightmapsMode.NonDirectional,
                ao = true,
                aoMaxDistance = 0.6f,
                directSampleCount = 64,
                indirectSampleCount = 512,
                filteringMode = LightingSettings.FilterMode.Auto, // 노이즈 얼룩 제거 (기본 디노이저)
                environmentSampleCount = 128,
                maxBounces = 3,
                mixedBakeMode = MixedLightingMode.IndirectOnly,
            };
            string lsPath = Dir + "/Ending Home Lighting.lighting";
            if (File.Exists(lsPath)) AssetDatabase.DeleteAsset(lsPath);
            AssetDatabase.CreateAsset(ls, lsPath);
            Lightmapping.SetLightingSettingsForScene(scene, ls);
        }

        // ── 도우미: 노드·상자·선반 ──────────────────────────
        static Transform Group(string name) => Node(root, name, Vector3.zero, Quaternion.identity);

        static Transform Node(Transform parent, string name, Vector3 localPos, Quaternion localRot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos; t.localRotation = localRot;
            return t;
        }

        static Transform Anchor(string name, Vector3 local) => Node(root, name, local, Quaternion.identity);

        static void Box(Transform parent, string name, Vector3 localCenter, Vector3 size, Material mat, float uvPerMeter, bool collider)
        {
            var t = Node(parent, name, localCenter, Quaternion.identity);
            Attach(t, BoxMesh(size, uvPerMeter), mat, true);
            if (collider) t.gameObject.AddComponent<BoxCollider>().size = size;
        }

        static void AddCollider(Transform t, Vector3 center, Vector3 size)
        {
            var c = t.gameObject.AddComponent<BoxCollider>();
            c.center = center; c.size = size;
        }

        static void Attach(Transform t, Mesh mesh, Material mat, bool isStatic, bool generateUv2 = true)
        {
            if (generateUv2 && !meshes.Contains(mesh))
            {
                if (mesh.uv2 == null || mesh.uv2.Length == 0) Unwrapping.GenerateSecondaryUVSet(mesh);
                meshes.Add(mesh);
            }
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = t.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            var flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccludeeStatic;
            if (isStatic && generateUv2) flags |= StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            if (!(isStatic && generateUv2)) mr.receiveGI = ReceiveGI.LightProbes;
        }

        /// <summary>Poly Haven FBX를 놓고 재질을 텍스처로 직접 만들어 입힘. 바닥(y=0) 기준으로 맞춤</summary>
        static void Prop(Transform parent, string id, string name, Vector3 localPos, float yaw, float scale)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(PH + "/Models/" + id + "/" + id + "_1k.fbx");
            if (!src) { Debug.LogWarning("[Ending Home] 소품 없음: " + id); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            go.transform.localPosition = localPos;
            var mat = Lit("Prop " + id, id, Color.white, id.Contains("brass") ? 0.6f : 0.35f, 1f);
            if (id.Contains("brass")) mat.SetFloat("_Metallic", 0.85f);
            if (id.Contains("marble")) mat.SetFloat("_Smoothness", 0.55f);
            var bounds = new Bounds(); bool first = true;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccludeeStatic);
                if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
            }
            // 바닥에 정확히 놓기
            if (!first) go.transform.position += Vector3.up * (parent.TransformPoint(localPos).y - bounds.min.y);
        }

        static void SaveMeshes()
        {
            if (meshes.Count == 0) return;
            AssetDatabase.CreateAsset(meshes[0], MeshPath);
            for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], meshes[0]);
            AssetDatabase.SaveAssets();
        }

        // ── 메시 생성 ──────────────────────────────────────
        static Vector2 V(float r, float y) => new Vector2(r, y);
        static Vector2[] Scale(Vector2[] p, float s) { var o = new Vector2[p.Length]; for (int i = 0; i < p.Length; i++) o[i] = p[i] * s; return o; }

        /// <summary>UV가 실제 크기(m)에 비례하는 상자 (텍스처가 늘어나지 않음)</summary>
        static Mesh BoxMesh(Vector3 size, float uvPerMeter)
        {
            var h = size * 0.5f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Face(Vector3 normal, Vector3 u, Vector3 w, float su, float sw)
            {
                int b = v.Count;
                Vector3 c = Vector3.Scale(normal, h);
                Vector3 hu = u * (su / 2), hw = w * (sw / 2);
                v.Add(c - hu - hw); v.Add(c + hu - hw); v.Add(c + hu + hw); v.Add(c - hu + hw);
                for (int i = 0; i < 4; i++) n.Add(normal);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(su * uvPerMeter, 0)); uv.Add(new Vector2(su * uvPerMeter, sw * uvPerMeter)); uv.Add(new Vector2(0, sw * uvPerMeter));
                tri.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
            Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
            Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.down, Vector3.left, Vector3.forward, size.x, size.z);
            var m = new Mesh { name = "Box " + size.ToString("F2") };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>회전체 (반지름, 높이) 단면을 y축으로 돌림. openTop이면 마지막 점에서 닫지 않음</summary>
        static Mesh Lathe(Vector2[] profile, int segments, bool open)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float len = 0f; var acc = new float[profile.Length];
            for (int i = 1; i < profile.Length; i++) { len += Vector2.Distance(profile[i], profile[i - 1]); acc[i] = len; }
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                for (int i = 0; i < profile.Length; i++)
                {
                    v.Add(new Vector3(profile[i].x * c, profile[i].y, profile[i].x * sn));
                    uv.Add(new Vector2(s / (float)segments * 2f, acc[i] * 2f));
                }
            }
            int rows = profile.Length;
            for (int s = 0; s < segments; s++)
                for (int i = 0; i < rows - 1; i++)
                {
                    int a0 = s * rows + i, a1 = a0 + 1, b0 = a0 + rows, b1 = b0 + 1;
                    tri.AddRange(new[] { a0, a1, b1, a0, b1, b0 });
                }
            var m = new Mesh { name = "Lathe" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            // 법선이 안쪽을 향하면 뒤집기 (단면 진행 방향에 따라)
            var nrm = m.normals; int outward = 0;
            for (int i = 0; i < v.Count; i++) { var r = new Vector3(v[i].x, 0, v[i].z); if (Vector3.Dot(nrm[i], r) >= 0) outward++; }
            if (outward < v.Count / 2) { for (int i = 0; i < tri.Count; i += 3) { int t = tri[i]; tri[i] = tri[i + 1]; tri[i + 1] = t; } m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateTangents(); }
            return m;
        }

        /// <summary>침대 위로 덮여 가장자리가 부드럽게 접혀 내려오는 천. 머리 쪽(+z)은 늘어뜨리지 않음</summary>
        static Mesh Drape(float w, float l, float sideDrop, float footDrop, float wrinkle, float bulge, int seed)
        {
            const float step = 0.05f, r = 0.05f;
            float ex = sideDrop + r * 1.6f, ez = footDrop + r * 1.6f;
            int nx = Mathf.CeilToInt((w + 2 * ex) / step), nz = Mathf.CeilToInt((l + ez) / step);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var rnd = new System.Random(seed);
            float ph1 = (float)rnd.NextDouble() * 6f, ph2 = (float)rnd.NextDouble() * 6f;
            for (int j = 0; j <= nz; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = -w / 2 - ex + i * (w + 2 * ex) / nx;
                    float z = -l / 2 - ez + j * (l + ez) / nz; // 머리 쪽 끝은 l/2
                    float ox = Mathf.Max(Mathf.Abs(x) - w / 2, 0f), oz = Mathf.Max(-l / 2 - z, 0f);
                    float s = Mathf.Sqrt(ox * ox + oz * oz); // 가장자리 밖으로 나간 길이
                    float y; Vector3 p;
                    float wr = wrinkle * (Mathf.Sin(x * 13f + ph1 + z * 3f) * 0.6f + Mathf.Sin(z * 9f + ph2 - x * 4f) * 0.4f);
                    if (s <= 0f)
                    {
                        float inner = Mathf.Clamp01(Mathf.Min(w / 2 - Mathf.Abs(x), l / 2 + z) / 0.25f);
                        y = bulge * inner + wr; p = new Vector3(x, y, z);
                    }
                    else
                    {
                        // 모서리를 반지름 r로 감아 돌고 그다음은 수직으로 늘어짐
                        Vector2 dir = new Vector2(Mathf.Sign(x) * ox, -oz).normalized;
                        float arc = r * Mathf.PI / 2f;
                        float limit = Mathf.Abs(dir.x) > 0.7f ? sideDrop : (Mathf.Abs(dir.y) > 0.7f ? footDrop : Mathf.Min(sideDrop, footDrop));
                        float sd = Mathf.Min(s, arc + limit);
                        float out_, down;
                        if (sd < arc) { float a = sd / r; out_ = Mathf.Sin(a) * r; down = (1f - Mathf.Cos(a)) * r; }
                        else { out_ = r; down = r + (sd - arc); }
                        float edgeX = Mathf.Sign(x) * Mathf.Min(Mathf.Abs(x), w / 2), edgeZ = Mathf.Max(z, -l / 2);
                        p = new Vector3(edgeX + dir.x * out_, -down + wr * 1.5f, edgeZ + dir.y * out_);
                        if (s > arc + limit) p.y = -down - (s - arc - limit) * 0.02f; // 남는 천은 바닥 쪽으로 거의 안 내려감(접힘)
                    }
                    v.Add(p); uv.Add(new Vector2(x, z) * 1.6f);
                }
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
                    tri.AddRange(new[] { a, c, d, a, d, b });
                }
            var m = new Mesh { name = "Drape" };
            m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>문 휘장: 세로로 주름진 천</summary>
        static Mesh CurtainMesh(float w, float h, int folds, float depth)
        {
            int nx = folds * 6, ny = 12;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int j = 0; j <= ny; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = -w / 2 + w * i / nx, y = h * j / ny;
                    float z = Mathf.Sin(i / (float)nx * folds * Mathf.PI * 2f) * depth * (0.6f + 0.4f * (1f - y / h));
                    v.Add(new Vector3(x, y, z)); uv.Add(new Vector2(x, y) * 1.5f);
                }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
                    tri.AddRange(new[] { a, c, d, a, d, b });
                }
            var m = new Mesh { name = "Curtain" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>베개: 가장자리가 납작하고 가운데가 부푼 쿠션</summary>
        static Mesh Pillow()
        {
            const int n = 16; const float w = 0.62f, d = 0.4f, t = 0.15f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                int b = v.Count;
                for (int j = 0; j <= n; j++)
                    for (int i = 0; i <= n; i++)
                    {
                        float u = i / (float)n * 2f - 1f, q = j / (float)n * 2f - 1f;
                        float puff = Mathf.Pow(Mathf.Max(0f, (1f - u * u) * (1f - q * q)), 0.6f);
                        float y = (side == 0 ? 1f : -1f) * t / 2f * puff;
                        float pinch = 1f - 0.05f * (1f - puff);
                        v.Add(new Vector3(u * w / 2f * pinch, y, q * d / 2f * pinch)); uv.Add(new Vector2(u, q));
                    }
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int a = b + j * (n + 1) + i, bb = a + 1, c = a + n + 1, dd = c + 1;
                        if (side == 0) tri.AddRange(new[] { a, c, dd, a, dd, bb }); else tri.AddRange(new[] { a, dd, c, a, bb, dd });
                    }
            }
            var m = new Mesh { name = "Pillow" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }
    }
}
