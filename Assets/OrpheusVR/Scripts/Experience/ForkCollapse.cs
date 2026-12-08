using System.Collections;
using UnityEngine;

namespace OrpheusVR
{
    /// <summary>
    /// S2-2 갈림길의 왼쪽 길(막다른 길) 연출.
    /// 처음에는 왼쪽 길이 열린 길처럼 보이게 하고(입구 기둥을 숨기고 희미한 빛·반딧불로 유인),
    /// 플레이어가 왼쪽 길로 몇 걸음 들어가면 앞쪽 천장이 무너져(바위·먼지·굉음·진동) 길이 막힘.
    /// 그 순간 에우리디케가 "뒤로 돌아와!"라고 외치고, 뒷걸음 모드가 켜짐:
    /// 팔 흔들기(제자리 걷기) 동작은 앞뒤 구분이 없으므로, 갈림길로 돌아갈 때까지 걷는 방향을 뒤로 뒤집음.
    /// 갈림길(본선)로 돌아오면 뒷걸음 모드를 끄고 오른쪽 길 안내 불빛을 켬.
    /// 참조는 Setup 메뉴(OrpheusForkCollapseSetup)가 연결. OrpheusFlow의 기존 막다른 길 안내는 이 부품이 대신함.
    /// </summary>
    public class ForkCollapse : MonoBehaviour
    {
        [Header("시스템")]
        public OrpheusPlayer player;
        public OrpheusRoute route;
        public OrpheusSubtitle subtitle;
        public OrpheusFlow flow;
        [Tooltip("비우면 flow.eurydice")]
        public EurydiceCompanion eurydice;

        [Header("길 모양")]
        [Tooltip("갈림길 지점 (막다른 가지의 시작)")]
        public Transform fork;
        [Tooltip("낙석이 쌓일 지점 (막다른 가지 위, 갈림길에서 몇 걸음 안쪽)")]
        public Transform collapsePoint;
        [Tooltip("이 거리(m, 수평)까지 낙석 지점에 다가가면 무너짐")]
        public float triggerDistance = 3.2f;
        [Tooltip("시작할 때 숨기는 오브젝트 (왼쪽 입구를 막아 보이게 하던 기둥 등)")]
        public GameObject[] hideAtStart;
        [Tooltip("시작할 때 켜 두는 유인 빛·반딧불. 무너지면 꺼짐")]
        public GameObject lure;
        [Tooltip("낙석 때 꺼지는 유인 빛")]
        public Light lureLight;
        [Tooltip("돌아온 뒤 켜는 오른쪽 길 안내 (비우면 flow.alternateGuide)")]
        public GameObject alternateGuide;

        [Header("바닥 안내 빛 (처음엔 왼쪽 길로, 낙석 뒤 오른쪽 길로)")]
        [Tooltip("본선 푸른 물길과 같은 재질")]
        public Material streamMaterial;
        [Tooltip("본선 물길이 갈림길에서 끝나는 지점. 왼쪽 물길이 여기서 이어짐 (비우면 fork)")]
        public Transform streamStart;
        [Tooltip("왼쪽 물길 길이 (m). 낙석 지점을 지나 어둠 속으로 흐려짐. streamToEnd면 무시")]
        public float streamLength = 11f;
        [Tooltip("왼쪽 물길을 막다른 끝(검은 막 뒤)까지 끊김 없이 이음")]
        public bool streamToEnd = true;
        [Tooltip("갈림길 뒤 본선(오른쪽 길~출구) 바닥 물길을 처음엔 끄고, 왼쪽 길을 다녀오거나 오른쪽으로 바로 가면 켬")]
        public bool hideRightStream = true;
        [Tooltip("왼쪽을 안 가고 오른쪽으로 바로 들어선 뒤 물길을 켜기까지 (초)")]
        public float directRightRevealDelay = 3f;
        [Tooltip("물길 구간이 갈림길부터 차례로 켜지는 간격 (초)")]
        public float revealStagger = 0.25f;
        [Tooltip("끝에서 흐려지는 길이 (m)")]
        public float streamFadeLength = 3.5f;
        [Tooltip("낙석 후 왼쪽 물길이 꺼지는 시간 (초)")]
        public float streamFadeOut = 1.2f;

        [Header("왼쪽 길 끝 가리기 (길이 계속 이어져 보이게)")]
        [Tooltip("막다른 끝 앞에 겹쳐 세우는 부드러운 검은 막 재질 (가장자리가 투명한 원형 그라데이션). 비우면 생략")]
        public Material endVoidMaterial;
        [Tooltip("막다른 끝에서 갈림길 쪽으로 각 막까지의 거리 (m). 앞쪽 막일수록 옅게")]
        public float[] endVoidDistances = { 0.4f, 1.6f, 3.0f };
        [Tooltip("각 막의 불투명도 (endVoidDistances와 같은 순서)")]
        public float[] endVoidAlphas = { 1f, 0.8f, 0.5f };
        [Tooltip("막 크기 (가로, 세로 m). 통로 단면보다 조금 크게")]
        public Vector2 endVoidSize = new Vector2(8f, 6.5f);
        [Tooltip("갈림길에서 보이는 굽이 벽(왼쪽 길이 꺾이는 곳 정면 벽)에도 검은 막을 세워, 벽 대신 통로가 어둠 속으로 이어지는 것처럼 보이게")]
        public bool bendVoid = true;
        [Tooltip("굽이 막 크기 (가로, 세로 m). 막 텍스처는 가운데만 진하고(최대 약 65%) 가장자리로 빠르게 옅어지므로 통로 단면보다 넉넉히")]
        public Vector2 bendVoidSize = new Vector2(10f, 8f);
        [Tooltip("굽이 막 겹 수. 한 장이 가운데 약 65%라서 여러 장 겹쳐야 벽이 안 보임")]
        public int bendVoidLayers = 6;
        [Tooltip("굽이 막 사이 간격 (m)")]
        public float bendVoidSpacing = 0.5f;
        [Tooltip("굽이 막을 통로 왼쪽(-)/오른쪽(+)으로 옮기는 양 (m)")]
        public float bendVoidSideOffset = 0f;
        [Tooltip("굽이 지점에서 가장 진한 막까지의 거리 (m). 굽이 너머가 모두 어둠에 잠기게 굽이 바로 뒤에 세움 (벽 장식 메시보다 앞)")]
        public float bendVoidDepth = 3.4f;

        [Header("낙석")]
        public Mesh[] rockMeshes;
        public Material rockMaterial;
        public Material dustMaterial;
        [Tooltip("막는 바위 수")]
        public int rockCount = 11;
        [Tooltip("통로를 가로지르는 폭 (m)")]
        public float wallWidth = 7f;
        [Tooltip("바위 크기 범위 (m)")]
        public Vector2 rockSize = new Vector2(1.1f, 2.0f);
        [Tooltip("바닥에서 천장을 못 찾을 때 바위가 떨어지기 시작하는 높이 (m)")]
        public float dropHeight = 4f;
        [Tooltip("비우면 소리를 즉석에서 합성 (우르르 + 바위 깨지는 소리)")]
        public AudioClip rockfallClip;
        [Range(0f, 1f)] public float rockfallVolume = 1f;

        [Header("대사")]
        public string eurydiceLine = "오르페우스, 길이 무너지고 있어! 뒤로 돌아와!";
        public string hintLine = "(뒤돌아보지 말고, 그대로 팔을 흔들면 뒷걸음질로 걸어요)";
        public string lostHintLine = "(길이 막혔다. 뒤돌아보지 말고 팔을 흔들어 뒷걸음질로 갈림길까지 돌아가자)";
        public string returnedLine = "(갈림길로 돌아왔다. 빛을 따라 다른 길로 가자)";

        [Header("상태 (읽기 전용)")]
        public bool collapsed;
        public bool backstepping;
        public bool returned;
        public bool turningToExit;

        [Header("돌아와서 옆길로 돌기 (뒤돌아보기 판정과 충돌 방지)")]
        [Tooltip("왼쪽(무너진 길)·오른쪽 길 중 어느 쪽을 보는지 바꿀 때 필요한 각도 차 (떨림 방지)")]
        public float guidedSwitchMargin = 12f;
        [Tooltip("낙석 뒤 갈림길 구간 동안 에우리디케가 기다리는 자리: 갈림목에서 왔던 통로 쪽으로 이만큼(m) 뒤")]
        public float eurydiceWaitBack = 6f;
        [Header("갈림길 양쪽 균형")]
        [Tooltip("오른쪽 길 꺾이는 곳에도 왼쪽과 같은 어둠을 둠 (왼쪽만 어두워 가기 싫어 보이지 않게). 오른쪽 길이 열리면 걷힘")]
        public bool rightBendVoid = true;
        [Tooltip("왼쪽 길 반딧불 추가 무리 수 (통로를 따라 배치)")]
        public int extraLureFireflies = 3;
        [Tooltip("왼쪽 길 반딧불 양 배율")]
        public float lureFireflyMultiplier = 2f;
        [Tooltip("갈림길에서 이 거리(m) 안에 오면 옆길 방향도 정면으로 인정")]
        public float forkZoneRadius = 4f;
        [Tooltip("옆길(본선) 정면과 이 각도 안을 보며")]
        public float exitAlignAngle = 45f;
        [Tooltip("갈림길에서 이만큼(m) 나가면 평소 판정으로 복귀")]
        public float exitResumeDistance = 5f;
        [Tooltip("판정을 다시 켠 뒤 경고 없이 두는 시간 (초)")]
        public float exitGrace = 1.5f;

        const string EURY = "에우리디케", NARR = "";
        LookBackJudge Judge => flow ? flow.judge : null;
        bool guidedBack;
        Vector3 exitDir; // 갈림길 → 본선 다음 경유점 (수평, 정규화). 돌아와서 향할 옆길
        AudioSource source;
        Vector3 floorAtCollapse;
        Vector3 forkDir; // 낙석 지점 → 갈림길 (수평, 정규화). 뒷걸음질 방향
        MeshRenderer leftStream;

        void Start()
        {
            if (!eurydice && flow) eurydice = flow.eurydice;
            if (!alternateGuide && flow) alternateGuide = flow.alternateGuide;
            if (flow) flow.guideShown = true; // 기존 '막다른 끝에서 안내' 대신 이 부품이 처리
            if (hideAtStart != null) foreach (var go in hideAtStart) if (go) go.SetActive(false);
            if (lure) lure.SetActive(true);
            if (alternateGuide) alternateGuide.SetActive(false); // 오른쪽 길 안내는 낙석 뒤에
            if (alternateGuide)
                foreach (var r in alternateGuide.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.StartsWith("Revealed jade route")) r.gameObject.SetActive(false); // 초록 표식은 안 씀
            if (hideRightStream) CollectRightStreams();
            BuildLeftStream();
            BuildEndVoid();
            BuildRightVoid();
            BoostLure();

            if (collapsePoint)
            {
                floorAtCollapse = FloorBelow(collapsePoint.position);
                Vector3 d = (fork ? fork.position : transform.position) - collapsePoint.position; d.y = 0f;
                forkDir = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.back;
            }
            exitDir = ExitDirection();
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 3f;
            source.maxDistance = 30f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
            if (!rockfallClip) rockfallClip = Resources.Load<AudioClip>("Audio/SFX/SFX_18_Debris"); // 낙석 녹음 (SFX-18)
            if (!rockfallClip) rockfallClip = SynthRockfall();
        }

        void Update()
        {
            UpdateDirectRight();
            if (backstepping || turningToExit) UpdateGuidedWalk();
            if (turningToExit) { UpdateTurnToExit(); return; }
            if (!player || !collapsePoint || returned) return;
            Vector3 feet = player.FeetPosition;

            if (!collapsed)
            {
                if (Flat(feet - collapsePoint.position) < triggerDistance && (!route || route.InDeadEnd(feet)))
                    StartCoroutine(Collapse());
                return;
            }

            if (backstepping)
            {
                // 에우리디케는 내 등 뒤(갈림길 쪽)에서 같이 물러남
                float toFork = fork ? Flat(feet - fork.position) : float.MaxValue;
                // 갈림길 가까이 오면 나갈 옆길 쪽도 정면으로 인정 → 몸을 옆길로 돌려도 경고 없음
                if (Judge && toFork < forkZoneRadius && exitDir.sqrMagnitude > 1e-4f) Judge.altForward2 = exitDir;
                bool back = toFork < 1.5f
                            || (route ? !route.InDeadEnd(feet) && Flat(feet - collapsePoint.position) > triggerDistance + 1f
                                      : Flat(feet - collapsePoint.position) > triggerDistance + 4f);
                if (back) Return();
            }
        }

        static Texture2D voidTex;
        /// <summary>가운데 절반은 완전히 불투명, 바깥으로 부드럽게 투명해지는 원형 검은 텍스처</summary>
        static Texture2D VoidTexture()
        {
            if (voidTex) return voidTex;
            const int n = 64;
            voidTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Left path void (runtime)", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, r));
                    px[y * n + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
                }
            voidTex.SetPixels32(px);
            voidTex.Apply(false, true);
            return voidTex;
        }

        /// <summary>
        /// 왼쪽 길이 꺾이는 곳마다, 들어오는 방향 정면 벽에 가장자리가 투명한 검은 막을 겹쳐 세움.
        /// 갈림길에서 보면 굽이 벽이 '막다른 끝'처럼 보이므로, 그 벽을 어둠으로 덮어 통로가 계속 이어지는 것처럼 보이게 함.
        /// </summary>
        void BuildBendVoids(Transform root, Transform[] br, MaterialPropertyBlock block)
        {
            for (int b = 1; b < br.Length - 1; b++)
            {
                if (!br[b] || !br[b - 1]) continue;
                Vector3 dir = br[b].position - br[b - 1].position; dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f) continue;
                dir.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                Vector3 baseFloor = FloorBelow(br[b].position + Vector3.up * 1f) + side * bendVoidSideOffset;
                RaycastHit hit;
                if (!Physics.Raycast(baseFloor + Vector3.up * 1.6f, dir, out hit, 15f, ~0, QueryTriggerInteraction.Ignore)) hit.distance = 15f;
                float wall = hit.distance;
                for (int i = 0; i < bendVoidLayers; i++)
                {
                    float d = Mathf.Clamp(bendVoidDepth - i * bendVoidSpacing, 0.2f, Mathf.Max(0.2f, wall - 0.3f));
                    Vector3 p = baseFloor + dir * d;
                    Vector3 floor = FloorBelow(p + Vector3.up * 1f);
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    q.name = "Bend void " + b + "-" + i;
                    Destroy(q.GetComponent<Collider>());
                    q.transform.SetParent(root, false);
                    q.transform.position = floor + Vector3.up * bendVoidSize.y * 0.42f;
                    q.transform.rotation = Quaternion.LookRotation(dir, Vector3.up); // 앞면이 갈림길 쪽
                    q.transform.localScale = new Vector3(bendVoidSize.x, bendVoidSize.y, 1f);
                    var r = q.GetComponent<MeshRenderer>();
                    r.sharedMaterial = endVoidMaterial;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    block.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
                    r.SetPropertyBlock(block);
                }
            }
        }

        /// <summary>
        /// 막다른 끝 벽이 보이지 않도록, 끝 앞에 가장자리가 투명한 검은 막을 몇 겹 세움 (갈림길 쪽을 향함).
        /// 플레이어는 낙석 지점(끝에서 약 10m 앞)에서 막히므로 가까이서 볼 일이 없고, 멀리서는 통로가 어둠 속으로 계속 이어지는 것처럼 보임.
        /// </summary>
        void BuildEndVoid()
        {
            if (!endVoidMaterial || !route || route.deadEndBranch == null || route.deadEndBranch.Length < 2) return;
            var br = route.deadEndBranch;
            Transform end = br[br.Length - 1], prev = br[br.Length - 2];
            if (!end || !prev) return;
            Vector3 back = prev.position - end.position; back.y = 0f; // 끝 → 갈림길 쪽
            if (back.sqrMagnitude < 1e-4f) return;
            back.Normalize();
            var root = new GameObject("Left path end void").transform;
            root.SetParent(transform, false);
            var block = new MaterialPropertyBlock();
            // 재질의 원래 그라데이션 텍스처는 가운데도 약 65%라 벽이 비쳐 보임 → 가운데가 완전히 검고 가장자리만 부드럽게 빠지는 텍스처로 바꿔 씀
            block.SetTexture("_BaseMap", VoidTexture());
            if (bendVoid) BuildBendVoids(root, br, block);
            for (int i = 0; i < endVoidDistances.Length; i++)
            {
                Vector3 p = end.position + back * endVoidDistances[i];
                Vector3 floor = FloorBelow(p);
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Void " + i;
                Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(root, false);
                q.transform.position = floor + Vector3.up * endVoidSize.y * 0.42f;
                q.transform.rotation = Quaternion.LookRotation(-back, Vector3.up); // 앞면이 갈림길 쪽
                q.transform.localScale = new Vector3(endVoidSize.x, endVoidSize.y, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = endVoidMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                float a = i < endVoidAlphas.Length ? endVoidAlphas[i] : 0.5f;
                block.SetColor("_BaseColor", new Color(0f, 0f, 0f, a));
                r.SetPropertyBlock(block);
            }
        }

        IEnumerator Collapse()
        {
            collapsed = true;
            if (eurydice) eurydice.behindOverride = forkDir; // 무너지는 순간에도 등 뒤에 있게

            // 먼저 천장에서 돌가루·잔돌이 떨어지고 우르르 소리
            source.transform.position = floorAtCollapse + Vector3.up * 2f;
            source.clip = rockfallClip;
            source.volume = rockfallVolume;
            source.Play();
            player.Haptic(0.35f, 0.5f);
            Vector3 ceiling = CeilingAbove(floorAtCollapse);
            Dust(ceiling - Vector3.up * 0.3f, 25, 0.25f, 0.6f, new Color(.45f, .42f, .38f, .7f), true);
            yield return new WaitForSeconds(0.5f);

            // 바위가 쏟아져 통로를 막음 (헤드셋 흔들기 대신 진동)
            if (lureLight) StartCoroutine(FlickerOut(lureLight, 1.2f));
            player.Haptic(1f, 1.6f);
            Vector3 across = Vector3.Cross(Vector3.up, forkDir).normalized;
            var pile = new GameObject("Rockfall pile").transform;
            pile.SetParent(transform, false);
            for (int i = 0; i < rockCount; i++)
            {
                float t = rockCount > 1 ? (float)i / (rockCount - 1) : 0.5f;
                float layer = i % 3 == 2 ? 1f : 0f; // 셋 중 하나는 위에 얹힘
                Vector3 p = floorAtCollapse + across * ((t - 0.5f) * wallWidth + Random.Range(-0.3f, 0.3f))
                            - forkDir * Random.Range(0.1f, 1.0f);
                float size = Random.Range(rockSize.x, rockSize.y) * (layer > 0f ? 0.8f : 1f);
                Vector3 rest = FloorBelow(p + Vector3.up * 1.5f) + Vector3.up * (size * 0.35f + layer * size * 0.7f);
                StartCoroutine(FallRock(pile, rest, size, Mathf.Min(ceiling.y - 0.3f, rest.y + dropHeight), Random.Range(0f, 0.9f) + layer * 0.35f));
            }
            // 통과 못 하게 보이지 않는 벽
            var wall = new GameObject("Rockfall blocker");
            wall.transform.SetParent(pile, false);
            wall.transform.position = floorAtCollapse + Vector3.up * 2f - forkDir * 0.5f;
            wall.transform.rotation = Quaternion.LookRotation(forkDir, Vector3.up);
            var box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(wallWidth + 2f, 4f, 1.6f);

            yield return new WaitForSeconds(0.35f);
            if (subtitle)
            {
                subtitle.Clear();
                bool withHer = flow ? !flow.lost : eurydice != null;
                if (withHer) { subtitle.Say(EURY, eurydiceLine); subtitle.Say(NARR, hintLine); }
                else subtitle.Say(NARR, lostHintLine);
            }
            // 떨어지고 나서 뒷걸음 모드. 뒷걸음질 동안 정면 = 무너진 쪽 (갈림길 근처에서 본선 접선으로 바뀌며 생기는 오경고 방지)
            backstepping = true;
            // 갈림길 구간에서만: 기존 판정(경로 정면) ∪ 무너진 쪽 ∪ (갈림목 가까이에선) 나아갈 오른쪽 길. 구간을 벗어나면 모두 지움
            if (Judge) { Judge.forwardOverride = null; Judge.altForward = -forkDir; Judge.altForward2 = null; Judge.Recalibrate(0.5f); }
            if (eurydice) eurydice.waitAt = EurydiceWaitPoint(); // 갈림목 뒤쪽에서 대기 (플레이어 옆을 지나가지 않게)
            // 보는 방향으로 앞/뒤: 무너진 왼쪽 길을 보면 뒷걸음, 오른쪽 길을 보면 전진 (UpdateGuidedWalk)
            guidedBack = true;
            UpdateGuidedWalk();
            yield return new WaitForSeconds(0.9f);
            Dust(floorAtCollapse + Vector3.up * 0.8f, 60, 1.2f, 2.6f, new Color(.5f, .47f, .42f, .55f), false);
            if (lure) lure.SetActive(false);
            // 길이 막힌 뒤에야 바닥 빛이 오른쪽 길로 바뀜
            yield return FadeLeftStream();
            if (alternateGuide) alternateGuide.SetActive(true);
            RevealRightStreams();
        }

        /// <summary>
        /// 본선 푸른 물길이 갈림길에서 끊기지 않도록 왼쪽 길로 이어지는 물길을 만듦 (본선과 같은 두 겹 리본, 같은 재질).
        /// 낙석 지점을 지나 어둠 속으로 흐려짐.
        /// </summary>
        void BuildLeftStream()
        {
            if (!streamMaterial) FindMainStreamEnd(); // 씬에 연결 안 돼 있으면 본선 물길에서 한 번 찾음 (Start에서만)
                        if (!streamMaterial || !collapsePoint || !route || route.deadEndBranch == null || route.deadEndBranch.Length < 2) return;
            var path = new System.Collections.Generic.List<Vector3>();
            path.Add(streamStart ? streamStart.position : streamStartAuto.HasValue ? streamStartAuto.Value : fork ? fork.position : route.deadEndBranch[0].position);
            path.Add(collapsePoint.position);
            Vector3 cpFlat = collapsePoint.position; cpFlat.y = 0f;
            Vector3 cpDir = collapsePoint.position - path[0]; cpDir.y = 0f;
            foreach (var t in route.deadEndBranch)
            {
                if (!t) continue;
                Vector3 rel = t.position - collapsePoint.position; rel.y = 0f;
                if (Vector3.Dot(rel, cpDir) > 0.5f) path.Add(t.position); // 낙석 지점보다 안쪽 점만
            }

            float maxLen = streamLength;
            if (streamToEnd)
            {
                maxLen = 0f;
                for (int i = 0; i < path.Count - 1; i++) { Vector3 d = path[i + 1] - path[i]; d.y = 0f; maxLen += d.magnitude; }
            }

            // 0.2m 간격으로 바닥 위 점 찍기 (본선과 같은 굽이)
            var core = new System.Collections.Generic.List<Vector3>();
            float s = 0f;
            for (int i = 0; i < path.Count - 1 && s < maxLen; i++)
            {
                Vector3 a = path[i], b = path[i + 1];
                Vector3 dir = b - a; dir.y = 0f;
                float len = dir.magnitude;
                if (len < 0.05f) continue;
                dir /= len;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                for (float d = core.Count == 0 ? 0f : 0.2f; d <= len + 0.01f && s + d <= maxLen + 0.01f; d += 0.2f)
                {
                    float u = s + d;
                    float wiggle = (Mathf.Sin(u * 0.85f) * 0.38f + Mathf.Sin(u * 2.1f + 1.3f) * 0.12f) * Mathf.Clamp01(u / 1.5f); // 이음매는 곧게
                    core.Add(FloorBelow(Vector3.Lerp(a, b, d / len) + side * wiggle + Vector3.up * 1f) + Vector3.up * 0.025f);
                }
                s += len;
            }
            if (core.Count < 3) return;

            var v = new System.Collections.Generic.List<Vector3>();
            var uv = new System.Collections.Generic.List<Vector2>();
            var col = new System.Collections.Generic.List<Color>();
            var tri = new System.Collections.Generic.List<int>();
            int n = core.Count;
            float fadePts = Mathf.Max(1f, streamFadeLength / 0.2f);
            foreach (var layer in new[] { (w: 0.11f, c: new Color(0.45f, 0.75f, 1f, 0.75f)), (w: 0.55f, c: new Color(0.3f, 0.55f, 1f, 0.22f)) })
            {
                int start = v.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector3 fwd = core[Mathf.Min(i + 1, n - 1)] - core[Mathf.Max(i - 1, 0)]; fwd.y = 0f; fwd.Normalize();
                    Vector3 side = Vector3.Cross(Vector3.up, fwd);
                    float pulse = 0.75f + 0.25f * Mathf.Sin(i * 0.9f) * Mathf.Sin(i * 0.23f);
                    float tail = Mathf.Clamp01((n - 1 - i) / fadePts); // 끝으로 갈수록 어둠 속으로
                    Color c = layer.c; c.a *= pulse * tail * tail;
                    v.Add(core[i] - side * layer.w); v.Add(core[i] + side * layer.w);
                    uv.Add(new Vector2(0, i * 0.2f)); uv.Add(new Vector2(1, i * 0.2f));
                    col.Add(c); col.Add(c);
                    if (i > 0) { int k = start + i * 2; tri.AddRange(new[] { k - 2, k, k - 1, k - 1, k, k + 1 }); }
                }
            }
            var mesh = new Mesh { name = "Left stream (runtime)" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
            var go = new GameObject("Left path stream (guide)");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            if (go.transform.lossyScale != Vector3.one) go.transform.SetParent(null, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            leftStream = go.AddComponent<MeshRenderer>();
            leftStream.sharedMaterial = streamMaterial;
            leftStream.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            leftStream.receiveShadows = false;
        }

        Vector3? streamStartAuto;

        /// <summary>본선 '푸른 물길' 중 갈림길에 가장 가까이 끝나는 구간을 찾아 재질과 끝점을 가져옴</summary>
        void FindMainStreamEnd()
        {
            var holder = GameObject.Find("ORPHEUS - Key Visual/Blue stream");
            if (!holder) return;
            Vector3 f = fork ? fork.position : route && route.deadEndBranch != null && route.deadEndBranch.Length > 0 ? route.deadEndBranch[0].position : transform.position;
            float best = float.MaxValue;
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>())
            {
                Vector3? e = StreamEnd(r);
                if (!e.HasValue) continue;
                float d = Vector3.Distance(e.Value, f);
                if (d < best) { best = d; streamMaterial = r.sharedMaterial; streamStartAuto = e; }
            }
        }

        /// <summary>물길 리본 메시의 끝 중심점 (첫 겹의 마지막 정점 두 개의 가운데, 월드 좌표)</summary>
        public static Vector3? StreamEnd(MeshRenderer r)
        {
            var mf = r ? r.GetComponent<MeshFilter>() : null;
            if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return null;
            var v = mf.sharedMesh.vertices;
            int n = v.Length / 4; // 두 겹 × (좌우 2개)
            if (n < 2) return null;
            return r.transform.TransformPoint((v[2 * n - 2] + v[2 * n - 1]) * 0.5f);
        }

        /// <summary>왼쪽 물길을 깜빡이며 끔 (재질은 공유하므로 정점 색 알파를 낮춤)</summary>
        IEnumerator FadeLeftStream()
        {
            if (!leftStream) yield break;
            Mesh m = leftStream.GetComponent<MeshFilter>().sharedMesh;
            var baseCol = new System.Collections.Generic.List<Color>();
            m.GetColors(baseCol);
            var cur = new Color[baseCol.Count];
            for (float t = 0f; t < streamFadeOut; t += Time.deltaTime)
            {
                float k = (1f - t / streamFadeOut) * (Random.value > 0.25f ? 1f : 0.3f);
                for (int i = 0; i < cur.Length; i++) { Color c = baseCol[i]; c.a *= k; cur[i] = c; }
                m.colors = cur;
                yield return null;
            }
            leftStream.gameObject.SetActive(false);
        }

        void Return()
        {
            backstepping = false;
            returned = true;
            player.reverseWalk = false;
            if (eurydice) eurydice.behindOverride = null;
            if (alternateGuide) alternateGuide.SetActive(true);
            RevealRightStreams();
            if (subtitle) subtitle.Say(NARR, returnedLine);
            player.Haptic(0.25f, 0.3f);
            // 갈림길 구역을 벗어날 때까지 '무너진 쪽'과 '옆길' 둘 다 정면으로 인정 (몸을 돌리는 동안 경고 없음).
            // 진짜 뒤(왔던 통로, 에우리디케 쪽)를 보면 여전히 경고.
            var judge = Judge;
            if (judge)
            {
                judge.forwardOverride = null;
                judge.altForward = -forkDir;
                if (exitDir.sqrMagnitude > 1e-4f) judge.altForward2 = exitDir;
                turningToExit = true;
            }
        }

        void UpdateTurnToExit()
        {
            var judge = Judge;
            if (!judge || !player || (flow && (flow.lost || flow.stayed))) { EndTurnToExit(false); return; }
            // 옆길로 exitResumeDistance만큼 나가면 평소 판정(경로 정면)으로 복귀
            Vector3 feet = player.FeetPosition;
            float dist = Flat(feet - (fork ? fork.position : transform.position));
            bool away = dist > exitResumeDistance && (!route || !route.InDeadEnd(feet));
            bool aligned = exitDir.sqrMagnitude > 1e-4f && Vector3.Angle(player.HeadForwardFlat, exitDir) < exitAlignAngle;
            bool farOnRight = dist > exitResumeDistance * 2f && route && route.IsValid && fork && route.Station(feet) > route.Station(fork.position);
            if ((away && aligned) || farOnRight) EndTurnToExit(true);
        }

        void EndTurnToExit(bool recalibrate)
        {
            turningToExit = false;
            if (player) player.guidedBackDir = null;
            if (eurydice && eurydice.waitAt.HasValue) eurydice.ReleaseWait(fork ? fork.position : (Vector3?)null); // 대기 자리 → 갈림목 → 내 뒤로 따라옴
            var judge = Judge;
            if (!judge) return;
            judge.suspended = false;
            judge.forwardOverride = null;
            judge.altForward = null;
            judge.altForward2 = null;
            if (recalibrate) judge.Recalibrate(exitGrace);
        }

        // ── 오른쪽 길~출구 바닥 물길: 처음엔 끄고, 왼쪽을 다녀오면(낙석) 또는 오른쪽으로 바로 가면 몇 초 뒤 켬 ──
        readonly System.Collections.Generic.List<(GameObject go, float station)> rightStreams = new System.Collections.Generic.List<(GameObject, float)>();
        bool rightRevealed;
        float directRightSince = -1f;

        void CollectRightStreams()
        {
            if (!route || !route.IsValid) return;
            float forkStation = route.Station(fork ? fork.position : route.deadEndBranch != null && route.deadEndBranch.Length > 0 ? route.deadEndBranch[0].position : transform.position);
            var holders = new System.Collections.Generic.List<Transform>();
            var main = GameObject.Find("ORPHEUS - Key Visual/Blue stream");
            if (main) holders.Add(main.transform);
            if (alternateGuide) holders.Add(alternateGuide.transform);
            foreach (var h in holders)
                foreach (var r in h.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!r.name.Contains("Stream")) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable || mf.sharedMesh.vertexCount < 2) continue;
                    var v = mf.sharedMesh.vertices;
                    float st = route.Station(r.transform.TransformPoint((v[0] + v[1]) * 0.5f));
                    if (st < forkStation - 0.5f) continue; // 갈림길 앞 본선은 그대로
                    rightStreams.Add((r.gameObject, st));
                    r.gameObject.SetActive(false);
                }
            rightStreams.Sort((a, b) => a.station.CompareTo(b.station));
        }

        void RevealRightStreams()
        {
            if (rightRevealed) return;
            rightRevealed = true;
            if (rightVoid) StartCoroutine(LiftRightVoid());
            if (rightStreams.Count > 0) StartCoroutine(RevealRightRoutine());
        }

        IEnumerator RevealRightRoutine()
        {
            foreach (var r in rightStreams)
            {
                if (r.go) r.go.SetActive(true);
                yield return new WaitForSeconds(revealStagger);
            }
        }

        /// <summary>왼쪽 길을 안 가고 오른쪽(본선)으로 바로 들어서면 directRightRevealDelay 뒤에 오른쪽 안내를 켬</summary>
        void UpdateDirectRight()
        {
            if (rightRevealed || collapsed || !player || !route || !route.IsValid) return;
            Vector3 feet = player.FeetPosition;
            Vector3 f = fork ? fork.position : transform.position;
            bool onRight = !route.InDeadEnd(feet) && route.Station(feet) > route.Station(f) + 1f;
            if (!onRight) { directRightSince = -1f; return; }
            if (directRightSince < 0f) directRightSince = Time.time;
            if (Time.time - directRightSince >= directRightRevealDelay)
            {
                if (alternateGuide) alternateGuide.SetActive(true);
                RevealRightStreams();
            }
        }

        /// <summary>
        /// 낙석 뒤 갈림길 구역의 앞/뒤 걷기: 무너진 왼쪽 길 쪽을 보면 뒷걸음, 오른쪽 길 쪽을 보면 전진.
        /// 두 방향 중 더 가까운 쪽으로 정하고, 거의 같을 땐(가운데) 직전 상태 유지.
        /// 뒷걸음은 왼쪽 길 안에서는 통로를 따라 갈림길 쪽으로, 갈림길을 지나면 보는 방향의 정반대로 계속 물러남 (멈추는 경계 없음).
        /// </summary>
        void UpdateGuidedWalk()
        {
            if (!player) return;
            Vector3 head = player.HeadForwardFlat;
            float toLeft = Vector3.Angle(head, -forkDir);
            float toRight = exitDir.sqrMagnitude > 1e-4f ? Vector3.Angle(head, exitDir) : 180f;
            if (toLeft + guidedSwitchMargin < toRight) guidedBack = true;
            else if (toRight + guidedSwitchMargin < toLeft) guidedBack = false;
            if (!guidedBack) { player.guidedBackDir = null; return; }
            bool inBranch = route && route.InDeadEnd(player.FeetPosition);
            player.guidedBackDir = inBranch ? forkDir : -head;
        }

        GameObject rightVoid;

        /// <summary>오른쪽 길(본선) 첫 굽이에도 왼쪽과 같은 겹 검은 막을 세움 → 갈림길에서 두 길이 똑같이 어둠 속으로 이어져 보임</summary>
        void BuildRightVoid()
        {
            if (!rightBendVoid || !endVoidMaterial || !route || !route.IsValid || !fork) return;
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < route.points.Length; i++)
            {
                if (!route.points[i]) continue;
                float d = Flat(route.points[i].position - fork.position);
                if (d < bd) { bd = d; best = i; }
            }
            if (best + 2 >= route.points.Length) return;
            var root = new GameObject("Right path bend void (until revealed)").transform;
            root.SetParent(transform, false);
            var block = new MaterialPropertyBlock();
            block.SetTexture("_BaseMap", VoidTexture());
            BuildBendVoids(root, new[] { route.points[best], route.points[best + 1], route.points[best + 2] }, block);
            rightVoid = root.gameObject;
        }

        /// <summary>오른쪽 길이 열릴 때 가까운 막부터 차례로 걷음</summary>
        IEnumerator LiftRightVoid()
        {
            if (!rightVoid) yield break;
            var layers = new System.Collections.Generic.List<Transform>();
            foreach (Transform t in rightVoid.transform) layers.Add(t);
            layers.Reverse(); // 만든 순서는 먼 것부터 → 가까운 것부터 걷음
            foreach (var t in layers) { if (t) t.gameObject.SetActive(false); yield return new WaitForSeconds(0.12f); }
            rightVoid.SetActive(false);
        }

        /// <summary>왼쪽 길 유인 반딧불을 늘림: 기존 무리의 양을 키우고, 통로를 따라 무리를 더 둠 (낙석 때 lure와 함께 꺼짐)</summary>
        void BoostLure()
        {
            if (!lure) return;
            var src = lure.GetComponentInChildren<ParticleSystem>(true);
            if (!src) return;
            Scale(src, lureFireflyMultiplier);
            if (!fork || !route || route.deadEndBranch == null || route.deadEndBranch.Length < 2 || extraLureFireflies <= 0) return;
            Vector3 a = fork.position, b = route.deadEndBranch[1].position; // 갈림목 → 왼쪽 길 굽이
            for (int i = 0; i < extraLureFireflies; i++)
            {
                float t = (i + 1f) / (extraLureFireflies + 1f);
                Vector3 p = FloorBelow(Vector3.Lerp(a, b, t) + Vector3.up * 1.5f) + Vector3.up * 1.4f;
                var copy = Instantiate(src.gameObject, p, src.transform.rotation, lure.transform);
                copy.name = "Lure fireflies (extra " + i + ")";
                var ps = copy.GetComponent<ParticleSystem>();
                var sh = ps.shape; sh.scale = new Vector3(2.5f, 1.4f, 3f);
                ps.Clear(); ps.Simulate(4f, true, true); ps.Play(); // 처음부터 떠 있게
            }
            src.Simulate(4f, true, true); src.Play();
        }

        static void Scale(ParticleSystem ps, float k)
        {
            var m = ps.main; m.maxParticles = Mathf.RoundToInt(m.maxParticles * k);
            var e = ps.emission; var r = e.rateOverTime; r.constant *= k; e.rateOverTime = r;
        }

        /// <summary>에우리디케가 갈림길 구간 동안 기다리는 자리: 갈림목에서 왔던 통로(본선) 쪽으로 eurydiceWaitBack m 뒤</summary>
        Vector3 EurydiceWaitPoint()
        {
            Vector3 f = fork ? fork.position : transform.position;
            Vector3 inDir = Vector3.forward;
            if (route && route.IsValid)
            {
                int best = 0; float bd = float.MaxValue;
                for (int i = 0; i < route.points.Length; i++)
                {
                    if (!route.points[i]) continue;
                    float d = Flat(route.points[i].position - f);
                    if (d < bd) { bd = d; best = i; }
                }
                if (best > 0 && route.points[best - 1])
                {
                    Vector3 d = route.points[best].position - route.points[best - 1].position; d.y = 0f;
                    if (d.sqrMagnitude > 1e-4f) inDir = d.normalized;
                }
            }
            return FloorBelow(f - inDir * eurydiceWaitBack + Vector3.up * 1.5f);
        }

        /// <summary>갈림길과 가장 가까운 본선 경유점 → 그다음 경유점 방향 (= 돌아와서 나갈 옆길)</summary>
        Vector3 ExitDirection()
        {
            if (!route || !route.IsValid) return Vector3.zero;
            Vector3 f = fork ? fork.position : route.deadEndBranch != null && route.deadEndBranch.Length > 0 ? route.deadEndBranch[0].position : transform.position;
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < route.points.Length; i++)
            {
                if (!route.points[i]) continue;
                float d = Flat(route.points[i].position - f);
                if (d < bd) { bd = d; best = i; }
            }
            if (best + 1 >= route.points.Length || !route.points[best + 1]) return Vector3.zero;
            Vector3 dir = route.points[best + 1].position - route.points[best].position; dir.y = 0f;
            return dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.zero;
        }

        void OnDisable()
        {
            if (player) { player.reverseWalk = false; player.guidedBackDir = null; }
            if (eurydice) eurydice.behindOverride = null;
            var judge = Judge;
            if (judge && (backstepping || turningToExit)) { judge.forwardOverride = null; judge.altForward = null; judge.altForward2 = null; judge.suspended = false; }
            if (eurydice && eurydice.waitAt.HasValue) eurydice.ReleaseWait();
        }

        IEnumerator FallRock(Transform parent, Vector3 rest, float size, float startY, float delay)
        {
            yield return new WaitForSeconds(delay);
            var go = new GameObject("Fallen rock");
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(size, size * Random.Range(0.7f, 1f), size * Random.Range(0.8f, 1.1f));
            go.AddComponent<MeshFilter>().sharedMesh = rockMeshes != null && rockMeshes.Length > 0 ? rockMeshes[Random.Range(0, rockMeshes.Length)] : null;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = rockMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Quaternion spin = Random.rotation, end = Quaternion.Euler(Random.Range(-20f, 20f), Random.Range(0f, 360f), Random.Range(-20f, 20f));
            Vector3 start = new Vector3(rest.x, Mathf.Max(startY, rest.y + 0.5f), rest.z);
            float fall = Mathf.Sqrt(2f * (start.y - rest.y) / 9.81f), t = 0f;
            while (t < fall)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / fall);
                go.transform.position = Vector3.Lerp(start, rest, k * k);
                go.transform.rotation = Quaternion.Slerp(spin, end, k);
                yield return null;
            }
            go.transform.SetPositionAndRotation(rest, end);
            Dust(rest - Vector3.up * size * 0.3f, 10, 0.5f, 1.4f, new Color(.5f, .47f, .42f, .5f), false);
            // 작게 튕김
            Vector3 up = rest + Vector3.up * size * 0.08f;
            for (t = 0f; t < 0.18f; t += Time.deltaTime)
            {
                float k = t / 0.18f;
                go.transform.position = Vector3.Lerp(rest, up, Mathf.Sin(k * Mathf.PI));
                yield return null;
            }
            go.transform.position = rest;
        }

        IEnumerator FlickerOut(Light l, float seconds)
        {
            float start = l.intensity, t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                l.intensity = start * (1f - t / seconds) * (Random.value > 0.3f ? 1f : 0.2f);
                yield return null;
            }
            l.intensity = 0f;
            l.enabled = false;
        }

        /// <summary>한 번 터지고 사라지는 먼지 (파티클 수 적게)</summary>
        void Dust(Vector3 at, int count, float minSize, float maxSize, Color color, bool falling)
        {
            var go = new GameObject(falling ? "Falling grit" : "Rock dust");
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = falling ? new ParticleSystem.MinMaxCurve(0.8f, 1.2f) : new ParticleSystem.MinMaxCurve(2.5f, 4f);
            main.startSpeed = falling ? new ParticleSystem.MinMaxCurve(0f, 0.3f) : new ParticleSystem.MinMaxCurve(0.4f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = color;
            main.gravityModifier = falling ? 0.6f : -0.02f;
            main.maxParticles = count;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = falling ? ParticleSystemShapeType.Box : ParticleSystemShapeType.Sphere;
            if (falling) shape.scale = new Vector3(wallWidth, 0.2f, 1.5f); else shape.radius = 0.8f;
            if (falling) go.transform.rotation = Quaternion.LookRotation(forkDir, Vector3.up);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime;
            sz.enabled = !falling;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = dustMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }

        static Vector3 FloorBelow(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : p;
        }

        Vector3 CeilingAbove(Vector3 floor)
        {
            return Physics.Raycast(floor + Vector3.up * 0.3f, Vector3.up, out RaycastHit hit, dropHeight + 2f, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point : floor + Vector3.up * dropHeight;
        }

        static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

        /// <summary>낙석 소리 합성: 낮은 우르르(갈색 잡음) + 바위 깨지는 소리 여러 번. 녹음 소리가 생기면 rockfallClip에 넣으면 됨</summary>
        static AudioClip SynthRockfall()
        {
            const int rate = 44100;
            const float seconds = 4f;
            int n = (int)(rate * seconds);
            var data = new float[n];
            var rng = new System.Random(7);
            float brown = 0f, low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                brown = Mathf.Clamp(brown + white * 0.02f, -1f, 1f) * 0.998f;
                low += (brown - low) * 0.05f;
                float env = Mathf.Clamp01(t / 0.4f) * Mathf.Exp(-Mathf.Max(0f, t - 1.2f) * 1.2f);
                data[i] = low * 6f * env;
            }
            // 바위가 부딪치는 소리: 짧고 거친 잡음 덩어리
            for (int k = 0; k < 16; k++)
            {
                float at = 0.5f + (float)rng.NextDouble() * 1.8f;
                float amp = 0.25f + (float)rng.NextDouble() * 0.45f;
                float decay = 18f + (float)rng.NextDouble() * 25f;
                int start = (int)(at * rate), len = (int)(0.35f * rate);
                float lp = 0f;
                for (int j = 0; j < len && start + j < n; j++)
                {
                    float w = (float)rng.NextDouble() * 2f - 1f;
                    lp += (w - lp) * 0.25f;
                    data[start + j] += lp * amp * Mathf.Exp(-j / (float)rate * decay);
                }
            }
            float peak = 0f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            if (peak > 0.95f) for (int i = 0; i < n; i++) data[i] *= 0.95f / peak;
            var clip = AudioClip.Create("Rockfall (synth)", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
