using System.Collections.Generic;
using System.IO;
using System.Linq;
using OrpheusVR;
using OrpheusVR.Hologram;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 홀로그램 캐릭터 조립 메뉴 (씬 파일을 텍스트로 고치지 않음).
/// 1. 에셋: 공용 셰이더 머티리얼, 에우리디케 프리팹에 입체감 부품(HologramPresence·발밑 빛·빛 알갱이) 추가,
///    하데스·정령 프리팹 생성 (Assets/OrpheusVR/Prefabs)
/// 2. 씬: 열린 씬의 OrpheusFlow 옆에 하데스·정령 무리를 배치하고 연결 (다시 실행하면 교체)
/// 원화 PNG: Assets/OrpheusVR/Characters/hades_face*.png (talk 프레임 선택), spirit_*.png
/// </summary>
public static class HologramCharacterBuilder
{
    const string MatDir = "Assets/OrpheusVR/Hologram/Materials";
    const string PrefabDir = "Assets/OrpheusVR/Prefabs";
    const string CharDir = "Assets/OrpheusVR/Characters";
    const string TexDir = "Assets/OrpheusVR/Hologram/Textures";
    const string EurydicePrefab = MatDir + "/EurydiceHologram.prefab";
    const string EurydiceGroundedMat = MatDir + "/Eurydice_Grounded.mat";
    const string HadesPrefab = PrefabDir + "/HadesHologram.prefab";
    const string SpiritPrefab = PrefabDir + "/SpiritHologram.prefab";
    const string HadesName = "Hades (hologram)", SpiritsName = "Spirits (chorus)";

    [MenuItem("Tools/Orpheus VR/Characters/1. Build Hologram Assets")]
    public static void BuildAssets()
    {
        var report = new List<string>();
        Shader character = Shader.Find("OrpheusVR/Hologram Character");
        Shader ground = Shader.Find("OrpheusVR/Hologram Ground Glow");
        Shader mote = Shader.Find("OrpheusVR/Hologram Mote");
        Shader shell = Shader.Find("OrpheusVR/Hologram Shell");
        if (!character || !ground || !mote || !shell) { Debug.LogError("[OrpheusVR] 홀로그램 셰이더를 찾지 못함 (컴파일 확인)"); return; }
        Directory.CreateDirectory(PrefabDir);
        Directory.CreateDirectory(CharDir);

        foreach (var path in CharacterTextures("")) FixImport(path);

        // ── 머티리얼 ─────────────────────────────
        // 에우리디케는 홀로그램이 아니라 공간에 실제로 있는 사람처럼: Character Grounded 셰이더 + 접지 그림자 (2026-12-01)
        var grounded = Shader.Find("OrpheusVR/Character Grounded");
        var contact = Shader.Find("OrpheusVR/Contact Shadow");
        var eStanding = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/eurydice_standing.png");
        var eFallen = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/eurydice_fallen.png");
        Material eMat = grounded ? Mat(EurydiceGroundedMat, grounded, m => m.mainTexture = eStanding) : null;
        Material eShadow = contact ? Mat(MatDir + "/Eurydice_ContactShadow.mat", contact, null) : null;
        Material moteMat = Mat(MatDir + "/Hologram_Mote.mat", mote, null);
        Material hShell = Mat(MatDir + "/Hologram_Shell_Hades.mat", shell, m => { m.SetColor("_Color", new Color(.75f, .4f, .7f)); m.SetFloat("_BottomFade", .28f); });
        Material sShell = Mat(MatDir + "/Hologram_Shell_Spirit.mat", shell, m => { m.SetColor("_Color", new Color(.55f, .55f, 1f)); m.SetFloat("_BottomFade", 0f); });

        Texture2D[] hadesTex = CharacterTextures("hades_face").Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToArray();
        Texture2D[] spiritTex = CharacterTextures("spirit").Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToArray();
        Material hMat = Mat(MatDir + "/Hades_Hologram.mat", character, m =>
        {
            if (hadesTex.Length > 0) m.SetTexture("_MainTex", hadesTex[0]);
            m.SetColor("_Tint", Color.white);
            m.SetFloat("_GlowOpacity", 1f);
            m.SetFloat("_Opacity", .9f);
            m.SetVector("_KeyDir", new Vector4(.45f, .55f, -.5f, 0f));
            m.SetFloat("_Ambient", .6f);
            m.SetColor("_FillColor", new Color(.25f, .2f, .45f));
            m.SetColor("_RimColor", new Color(1f, .55f, .3f));
            m.SetFloat("_RimStrength", .4f); m.SetFloat("_RimWidth", 3f); m.SetFloat("_ScanAlpha", .14f);
            m.SetColor("_AuraColor", new Color(.6f, .3f, .55f));
            m.SetFloat("_AuraStrength", .7f);
            m.SetFloat("_BandStrength", .12f);
            m.SetFloat("_BottomFade", .28f); // 흉상 아래가 연기처럼 흩어짐
            m.SetColor("_EdgeColor", new Color(1.5f, .6f, .2f));
            m.SetFloat("_Flutter", .003f); m.SetFloat("_HemLow", .0f); m.SetFloat("_HemHigh", .35f); m.SetFloat("_HairFlutter", .6f);
            m.SetFloat("_Flicker", .35f);
        });
        Material sMat = Mat(MatDir + "/Spirit_Hologram.mat", character, m =>
        {
            if (spiritTex.Length > 0) m.SetTexture("_MainTex", spiritTex[0]);
            m.SetColor("_Tint", new Color(.85f, .9f, 1f, 1f));
            m.SetFloat("_GlowOpacity", .6f);
            m.SetFloat("_Opacity", .42f);
            m.SetColor("_RimColor", new Color(.6f, .65f, 1.1f));
            m.SetColor("_AuraColor", new Color(.35f, .35f, .75f));
            m.SetFloat("_AuraStrength", .8f);
            m.SetFloat("_Flutter", .012f); m.SetFloat("_HemLow", 0f); m.SetFloat("_HemHigh", .65f); m.SetFloat("_HairFlutter", .3f);
            m.SetFloat("_Flicker", .5f);
            m.SetFloat("_BandStrength", .3f);
        });

        // ── 에우리디케 프리팹에 입체감 부품 ───────────
        var root = PrefabUtility.LoadPrefabContents(EurydicePrefab);
        Mesh quad = null;
        try
        {
            var actor = root.GetComponent<EurydiceHologramActor>();
            quad = actor && actor.image ? actor.image.GetComponent<MeshFilter>().sharedMesh : null;
            var p = root.GetComponent<HologramPresence>() ?? root.AddComponent<HologramPresence>();
            p.actor = actor; p.image = actor ? actor.image : null; p.billboard = false;
            // 영상 자체가 움직이므로 호흡·기울임 없음. 빛 껍질·빛 알갱이 없음
            p.breathe = 0f; p.swayDegrees = 0f; p.bobHeight = 0f; p.facingSharpness = 5f;
            if (actor) { if (eMat) actor.image.sharedMaterial = eMat; if (eStanding) actor.standing = eStanding; if (eFallen) actor.fallen = eFallen; }
            var shadowT = root.transform.Find("Contact shadow");
            Renderer shadowR = shadowT ? shadowT.GetComponent<Renderer>() : GroundGlow(root.transform, eShadow, .75f);
            if (shadowR) { shadowR.gameObject.name = "Contact shadow"; if (eShadow) shadowR.sharedMaterial = eShadow; }
            p.groundGlow = shadowR; p.groundIntensity = 1f;
            var motesT = root.transform.Find("Aura motes");
            if (motesT) motesT.gameObject.SetActive(false);
            p.motes = null;
            p.shellMaterial = null; p.shells = 0;
            PrefabUtility.SaveAsPrefabAsset(root, EurydicePrefab);
            report.Add("에우리디케 프리팹: 실제 인물 셰이더 + 접지 그림자 (홀로그램 효과 없음)");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        if (!quad) quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        // ── 하데스 ─────────────────────────────
        {
            float faceHeight = 2.2f;
            var go = new GameObject("HadesHologram");
            var face = ImageQuad(go.transform, "Face", quad, hMat, hadesTex.FirstOrDefault(), faceHeight);
            var p = go.AddComponent<HologramPresence>();
            p.image = face; p.billboard = true; p.opacity = .85f;
            p.breathe = .008f; p.breatheRate = .14f; p.swayDegrees = .6f; p.swayRate = .07f;
            p.bobHeight = .09f; p.bobRate = .1f; p.facingSharpness = 3f; // 거울처럼 천천히 떠오름
            p.talkFrames = hadesTex.Length > 1 ? hadesTex : new Texture2D[0];
            p.motes = Motes(go.transform, moteMat, new Color(1f, .55f, .3f, .8f), new Color(.7f, .3f, .9f, .5f), .55f, faceHeight, .07f, .06f, 40);
            p.motes.transform.localPosition = new Vector3(0f, faceHeight * .22f, .05f);
            p.motesRate = 8f;
            p.shellMaterial = hShell; p.shells = 3; p.shellSpacing = .06f; p.shellStrength = .3f;
            var h = go.AddComponent<HadesHologram>();
            h.presence = p; h.faceHeight = faceHeight;
            PrefabUtility.SaveAsPrefabAsset(go, HadesPrefab);
            Object.DestroyImmediate(go);
            report.Add("하데스 프리팹: " + HadesPrefab + (hadesTex.Length == 0 ? " ⚠ 원화 없음 (" + CharDir + "/hades_face.png)" : " (프레임 " + hadesTex.Length + ")"));
        }

        // ── 정령 ─────────────────────────────
        {
            float height = 1.4f;
            var go = new GameObject("SpiritHologram");
            var body = ImageQuad(go.transform, "Body", quad, sMat, spiritTex.FirstOrDefault(), height);
            var p = go.AddComponent<HologramPresence>();
            p.image = body; p.billboard = true; p.opacity = .42f;
            p.breathe = .025f; p.breatheRate = .3f; p.swayDegrees = 4f; p.swayRate = .18f;
            p.bobHeight = .12f; p.bobRate = .22f; p.facingSharpness = 2.5f;
            p.motes = Motes(go.transform, moteMat, new Color(.6f, .6f, 1f, .6f), new Color(.8f, .95f, 1f, .4f), .2f, height * .8f, .05f, .03f, 16);
            p.motesRate = 4f;
            p.shellMaterial = sShell; p.shells = 2; p.shellSpacing = .05f; p.shellStrength = .25f;
            PrefabUtility.SaveAsPrefabAsset(go, SpiritPrefab);
            Object.DestroyImmediate(go);
            report.Add("정령 프리팹: " + SpiritPrefab + (spiritTex.Length == 0 ? " ⚠ 원화 없음 (" + CharDir + "/spirit_*.png)" : " (변형 " + spiritTex.Length + ")"));
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[OrpheusVR] 홀로그램 캐릭터 에셋\n- " + string.Join("\n- ", report));
    }

    [MenuItem("Tools/Orpheus VR/Characters/2. Place Hades & Spirits in Open Scene")]
    public static void PlaceInScene()
    {
        var flow = Object.FindFirstObjectByType<OrpheusFlow>();
        if (!flow) { Debug.LogError("[OrpheusVR] 열린 씬에 OrpheusFlow 없음 (Orpheus_VR_Main을 열고 실행)"); return; }
        var hadesPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HadesPrefab);
        var spiritPrefab = AssetDatabase.LoadAssetAtPath<HologramPresence>(SpiritPrefab);
        if (!hadesPrefab || !spiritPrefab) { Debug.LogError("[OrpheusVR] 먼저 1. Build Hologram Assets 실행"); return; }
        var report = new List<string>();

        var old = flow.transform.Find(HadesName);
        if (old) Object.DestroyImmediate(old.gameObject);
        var hadesGo = (GameObject)PrefabUtility.InstantiatePrefab(hadesPrefab, flow.transform);
        hadesGo.name = HadesName;
        var hades = hadesGo.GetComponent<HadesHologram>();
        hades.flow = flow; hades.subtitle = flow.subtitle; hades.chamberAnchor = flow.hades;
        if (flow.hades) hadesGo.transform.position = flow.hades.position - Vector3.up * hades.faceHeight * .5f;
        report.Add("하데스: " + (flow.hades ? flow.hades.name + " 위치" : "⚠ flow.hades 없음"));

        old = flow.transform.Find(SpiritsName);
        if (old) Object.DestroyImmediate(old.gameObject);
        var chorusGo = new GameObject(SpiritsName);
        chorusGo.transform.SetParent(flow.transform, false);
        var chorus = chorusGo.AddComponent<SpiritChorus>();
        chorus.flow = flow; chorus.subtitle = flow.subtitle; chorus.spiritPrefab = spiritPrefab;
        chorus.variants = CharacterTextures("spirit").Select(AssetDatabase.LoadAssetAtPath<Texture2D>).Where(t => t).ToArray();
        report.Add("정령 무리: " + chorus.count + "명, 변형 텍스처 " + chorus.variants.Length);
        int ghosts = BuildGhostFlyoverPrefab();
        if (ghosts > 0) report.Add("영상 유령 " + ghosts + "명 프리팹 (Resources/" + SpiritChorus.FlyoverResource + ", 실행 시 정령 무리가 불러옴)");

        var cam = Camera.main;
        foreach (var p in Object.FindObjectsByType<HologramPresence>(FindObjectsSortMode.None))
            if (cam && !p.viewer) { p.viewer = cam.transform; EditorUtility.SetDirty(p); }

        EditorSceneManager.MarkSceneDirty(flow.gameObject.scene);
        EditorSceneManager.SaveScene(flow.gameObject.scene);
        Debug.Log("[OrpheusVR] 하데스·정령 배치\n- " + string.Join("\n- ", report));
    }

    /// <summary>
    /// 영상 유령(그린 스크린 flyover) 프리팹을 Resources에 만듦. 실행 시 SpiritChorus가 불러와 PNG 정령 대신 씀 (씬 수정 없음).
    /// 만든 유령 수 반환 (영상 없으면 0 → PNG 정령 유지)
    /// </summary>
    [MenuItem("Tools/Orpheus VR/Characters/3. Build Ghost Flyovers (video)")]
    public static int BuildGhostFlyoverPrefab()
    {
        const string PrefabPath = "Assets/OrpheusVR/Resources/" + SpiritChorus.FlyoverResource + ".prefab";
        const string VideoDir = "Assets/OrpheusVR/Hologram/Video/";
        var specs = new[] {
            (clip: "Ghost02_Pass", key: new Color(31 / 255f, 244 / 255f, 20 / 255f), side: 0.25f),
            (clip: "Ghost03_Pass", key: new Color(49 / 255f, 240 / 255f, 33 / 255f), side: -0.25f) };
        var keyMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Hologram_ChromaKey.mat");
        var grounded = Shader.Find("OrpheusVR/Character Grounded");
        if (!keyMat || !grounded) return 0;
        var ghostMat = Mat(MatDir + "/Ghost_Flyover.mat", grounded, m =>
        {
            m.SetFloat("_SceneLighting", 0.55f); // 동굴 조명을 받되 어둠 속에서도 보이게
            m.SetFloat("_MinLight", 0.5f);
            m.SetFloat("_EdgeDarken", 0f);
            m.SetFloat("_AlphaClip", 0.03f);     // 얇은 천의 반투명 유지
        });
        var root = new GameObject("Ghost flyovers");
        int made = 0;
        foreach (var sp in specs)
        {
            var clip = AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>(VideoDir + sp.clip + ".mp4");
            if (!clip) continue;
            var go = new GameObject("Ghost flyover " + sp.clip.Substring(5, 2));
            go.transform.SetParent(root.transform, false);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = "Video screen";
            quad.transform.SetParent(go.transform, false);
            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = ghostMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var g = go.AddComponent<GhostFlyover>();
            g.clip = clip; g.keyMaterial = keyMat; g.keyColor = sp.key; g.image = mr; g.side = sp.side;
            made++;
        }
        if (made > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log("[OrpheusVR] 영상 유령 프리팹: " + PrefabPath + " (" + made + "명)");
        }
        Object.DestroyImmediate(root);
        return made;
    }

    // ── 도우미 ─────────────────────────────
    static IEnumerable<string> CharacterTextures(string prefix)
    {
        if (!AssetDatabase.IsValidFolder(CharDir)) return Enumerable.Empty<string>();
        return AssetDatabase.FindAssets("t:Texture2D", new[] { CharDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetFileName(p).StartsWith(prefix))
            .OrderBy(p => p);
    }

    static void FixImport(string path)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!ti) return;
        bool dirty = ti.textureType != TextureImporterType.Default || !ti.alphaIsTransparency || !ti.mipmapEnabled || ti.wrapMode != TextureWrapMode.Clamp || ti.maxTextureSize > 2048;
        if (!dirty) return;
        ti.textureType = TextureImporterType.Default;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true; // 셰이더가 밉으로 흐림(오라·입체감)
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.maxTextureSize = Mathf.Min(ti.maxTextureSize, 2048);
        ti.SaveAndReimport();
    }

    static Material Mat(string path, Shader shader, System.Action<Material> setup)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.enableInstancing = true;
        setup?.Invoke(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    static MeshRenderer ImageQuad(Transform parent, string name, Mesh mesh, Material mat, Texture2D tex, float height)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        float aspect = tex ? (float)tex.width / tex.height : .75f;
        go.transform.localScale = new Vector3(height * aspect, height, 1f);
        if (mesh && mesh.bounds.min.y > -.1f) go.transform.localPosition = Vector3.zero; // 아래 피벗 쿼드
        else go.transform.localPosition = Vector3.up * height * .5f;                         // 기본 Quad(중심 피벗)
        return r;
    }

    static Renderer GroundGlow(Transform parent, Material mat, float size)
    {
        var t = parent.Find("Ground glow");
        if (!t)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Ground glow";
            t = go.transform;
            t.SetParent(parent, false);
        }
        t.localPosition = new Vector3(0f, .01f, 0f);
        t.localRotation = Quaternion.Euler(90f, 0f, 0f);
        t.localScale = new Vector3(size, size, 1f);
        var r = t.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    static ParticleSystem Motes(Transform parent, Material mat, Color a, Color b, float halfWidth, float height, float rise, float size, int max)
    {
        var t = parent.Find("Aura motes");
        var ps = t ? t.GetComponent<ParticleSystem>() : null;
        if (!ps)
        {
            var go = new GameObject("Aura motes");
            go.transform.SetParent(parent, false);
            ps = go.AddComponent<ParticleSystem>();
            t = go.transform;
        }
        t.localPosition = new Vector3(0f, height * .5f, 0f);
        t.localRotation = Quaternion.identity;

        var main = ps.main;
        main.loop = true; main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(size * .4f, size);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.simulationSpace = ParticleSystemSimulationSpace.World; // 걸어가면 빛이 뒤에 남음
        main.maxParticles = max;
        main.scalingMode = ParticleSystemScalingMode.Shape;

        var em = ps.emission; em.rateOverTime = 8f;
        var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(halfWidth * 2f, height, .3f);

        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-.03f, .03f);
        vel.y = new ParticleSystem.MinMaxCurve(rise * .5f, rise);
        vel.z = new ParticleSystem.MinMaxCurve(-.03f, .03f);

        var noise = ps.noise; noise.enabled = true; noise.strength = .06f; noise.frequency = .5f; noise.quality = ParticleSystemNoiseQuality.Low;

        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(.8f, .7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }
}
