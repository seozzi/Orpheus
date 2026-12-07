using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// 침수 구간의 공명 바위(손을 얹으면 물이 빠지는 바위)를 눈에 띄게 한다.
    /// 바위에 손을 얹을 수 있게 되는 순간(물이 차오르고 resonanceDelay가 지난 뒤)부터
    /// 물이 빠질 때까지: 맥동하는 옥빛 외곽선 + 바위 위로 떠오르는 반짝이.
    /// 정적 배칭된 바위는 메시를 바꿀 수 없으므로, 같은 메시로 외곽선 전용 복제본을 따로 그린다.
    /// 참조(메시·재질)는 에디터에서 넣어 둔다 (빌드에서 Resources/Shader.Find에 기대지 않음).
    /// </summary>
    public class ResonanceStoneHint : MonoBehaviour
    {
        public OrpheusFlow flow;
        [Tooltip("공명 바위 (씬의 정적 렌더러)")]
        public Transform stone;
        public Mesh stoneMesh;
        public Material outlineMask, outlineLine, sparkMaterial;
        public Color outlineColor = new Color(0.45f, 1.6f, 1.45f, 1f);
        public float outlineWidth = 0.03f;
        public Color sparkColor = new Color(0.55f, 1f, 0.92f, 1f);

        GameObject outline;
        ParticleSystem sparks;
        Material lineInstance;
        float floodSeen = -1f;
        bool shown;

        void Start()
        {
            if (!flow) flow = FindFirstObjectByType<OrpheusFlow>();
            if (!stone && flow) stone = flow.resonanceStone;
            Build();
            Show(false);
        }

        void Build()
        {
            if (!stone || !stoneMesh) return;
            if (outlineMask && outlineLine)
            {
                outline = new GameObject("Resonance stone outline");
                outline.transform.SetParent(stone.parent, false);
                outline.transform.SetPositionAndRotation(stone.position, stone.rotation);
                outline.transform.localScale = stone.localScale;
                outline.AddComponent<MeshFilter>().sharedMesh = stoneMesh;
                var mr = outline.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                lineInstance = new Material(outlineLine);
                lineInstance.SetColor("_Color", outlineColor);
                lineInstance.SetFloat("_Width", outlineWidth);
                mr.sharedMaterials = new[] { outlineMask, lineInstance };
            }

            var b = stone.GetComponent<Renderer>() ? stone.GetComponent<Renderer>().bounds : new Bounds(stone.position, Vector3.one);
            var go = new GameObject("Resonance stone sparkles");
            go.transform.SetParent(transform, false);
            go.transform.position = b.center;
            sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.playOnAwake = false; main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(sparkColor, Color.white);
            main.gravityModifier = -0.03f;
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = sparks.emission; em.rateOverTime = 28f;
            var sh = sparks.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = b.size * 0.9f;
            var col = sparks.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = sparks.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.3f, 1f), new Keyframe(1, 0f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = sparkMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void Update()
        {
            if (!flow) return;
            if (flow.flooding && floodSeen < 0f) floodSeen = Time.time;
            if (!flow.flooding) floodSeen = -1f;
            // OrpheusFlow가 바위 손 얹기를 받기 시작하는 조건과 같게
            bool want = flow.flooding && !flow.drained && floodSeen >= 0f && Time.time - floodSeen >= flow.resonanceDelay;
            if (want != shown) Show(want);
        }

        void Show(bool on)
        {
            shown = on;
            if (outline) outline.SetActive(on);
            if (sparks) { if (on) sparks.Play(); else sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        }

        void OnDestroy() { if (lineInstance) Destroy(lineInstance); }
    }
}
