using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OrpheusVR
{
    /// <summary>
    /// 걷는 법 안내창 (S1이 끝나고 통로 앞에서 걷기 시작할 때 한 번).
    /// 시야 앞에 반투명 패널(그림 + 설명 + 확인 버튼)을 띄우고, 머리를 천천히 따라오게 함 (걸어도 앞에 남음).
    /// 닫힘: 확인 버튼(A·X·트리거, 또는 손으로 버튼을 누름, 데스크톱은 E) → 바로 닫힘.
    ///       누르지 않아도, 실제로 걷기 시작하면 autoCloseSeconds(5초) 뒤 자동으로 닫힘 (버튼에 남은 초 표시).
    /// 그림: Resources/WalkGuide/walk_guide.png (같은 이름으로 덮어쓰면 교체됨, 16:9 권장, 투명 배경 PNG).
    /// 씬에 따로 둘 필요 없이 OrpheusFlow가 WalkTutorial.Show(player)로 만듦.
    /// </summary>
    public class WalkTutorial : MonoBehaviour
    {
        public const string ImageResource = "WalkGuide/walk_guide";
        /// <summary>애니메이션 프레임 폴더 (이름순으로 재생). 비어 있으면 정지 그림(walk_guide) 사용</summary>
        public const string AnimResource = "WalkGuide/Anim";

        public OrpheusPlayer player;
        [Tooltip("머리 앞 거리 (m)")] public float distance = 1.2f;
        [Tooltip("눈높이 기준 높이 (m, +면 위)")] public float heightOffset = 0.06f;
        public float followSpeed = 2f;
        [Tooltip("걷기 시작한 뒤 자동으로 닫히기까지 (초)")] public float autoCloseSeconds = 5f;
        [Tooltip("나타난 직후 이 시간 동안은 버튼 입력 무시 (손잡기 입력이 이어지지 않게)")] public float inputDelay = 1f;
        [Tooltip("손이 버튼에 이만큼 가까우면 누른 것으로 (m)")] public float pokeDistance = 0.12f;
        [Tooltip("이 속도(m/s) 이상으로 움직이면 '걷는 중'")] public float walkingSpeed = 0.35f;
        [Tooltip("그림 애니메이션 초당 프레임 (24프레임 = 걸음 두 번 한 바퀴)")] public float animFps = 22f;

        public bool Closed { get; private set; }

        const string Title = "앞으로 걷는 법";
        const string Body = "<color=#FFC88C><b><size=80>제자리에서</size></b></color> 종종걸음을 걸으며\n평소 걷듯이 두 팔을 앞뒤로 흔들면\n바라보는 방향으로 앞으로 나아갑니다.";

        Transform panel, button;
        SpriteRenderer picture;
        readonly List<Sprite> animFrames = new List<Sprite>();
        TextMesh buttonLabel;
        SpriteRenderer buttonSprite;
        readonly List<SpriteRenderer> sprites = new List<SpriteRenderer>();
        readonly List<TextMesh> texts = new List<TextMesh>();
        readonly Dictionary<Object, float> baseAlpha = new Dictionary<Object, float>();
        readonly Dictionary<TextMesh, string> baseText = new Dictionary<TextMesh, string>();
        float shownAt, countdownEnd = -1f, alpha;
        Vector3 lastFeet;
        bool closing;

        static readonly Color Panel = new Color(0.04f, 0.07f, 0.08f, 0.8f);
        static readonly Color Edge = new Color(0.6f, 0.95f, 0.9f, 0.3f);
        static readonly Color ButtonColor = new Color(1f, 0.78f, 0.55f, 0.9f);
        static readonly Color TextColor = new Color(0.92f, 0.96f, 0.94f, 1f);

        /// <summary>안내창을 만들어 띄움</summary>
        public static WalkTutorial Show(OrpheusPlayer player)
        {
            var go = new GameObject("Walk tutorial (runtime)");
            var t = go.AddComponent<WalkTutorial>();
            t.player = player;
            return t;
        }

        void Start()
        {
            Build();
            shownAt = Time.time;
            if (player) lastFeet = player.FeetPosition;
            PlaceImmediately();
            SetAlpha(0f);
        }

        void Build()
        {
            panel = new GameObject("Panel").transform;
            panel.SetParent(transform, false);

            Material mat = null; // SpriteRenderer 기본 재질(URP Sprite-Unlit-Default, 빌드에 항상 포함)을 그대로 씀
            Sprite rounded = RoundedSprite();

            const float w = 0.92f, h = 0.78f;
            AddSprite("Edge", rounded, new Vector3(0f, 0f, 0.002f), new Vector2(w + 0.012f, h + 0.012f), Edge, 0, mat);
            AddSprite("Background", rounded, new Vector3(0f, 0f, 0.001f), new Vector2(w, h), Panel, 1, mat);

            // 애니메이션 프레임이 있으면 그것을, 없으면 정지 그림
            var frames = Resources.LoadAll<Texture2D>(AnimResource);
            System.Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var f in frames) animFrames.Add(Sprite.Create(f, new Rect(0, 0, f.width, f.height), new Vector2(0.5f, 0.5f), 100f));
            var tex = frames.Length > 0 ? frames[0] : Resources.Load<Texture2D>(ImageResource);
            if (tex)
            {
                var img = animFrames.Count > 0 ? animFrames[0] : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                float ih = 0.34f, iw = ih * tex.width / tex.height;
                if (iw > w - 0.08f) { iw = w - 0.08f; ih = iw * tex.height / tex.width; }
                picture = AddSprite("Picture", img, new Vector3(0f, 0.13f, 0f), new Vector2(iw, ih), Color.white, 2, mat);
            }
            else Debug.LogWarning("[OrpheusVR] 걷는 법 그림 없음: Resources/" + ImageResource);

            AddText("Title", Title, new Vector3(0f, 0.33f, -0.001f), 0.0065f, new Color(1f, 0.82f, 0.62f, 1f));
            AddText("Body", Body, new Vector3(0f, -0.115f, -0.001f), 0.0052f, TextColor);

            buttonSprite = AddSprite("Button", rounded, new Vector3(0f, -0.3f, 0f), new Vector2(0.3f, 0.085f), ButtonColor, 2, mat);
            button = buttonSprite.transform;
            buttonLabel = AddText("Button label", "확인", new Vector3(0f, -0.3f, -0.002f), 0.0055f, new Color(0.08f, 0.06f, 0.05f, 1f));
        }

        SpriteRenderer AddSprite(string name, Sprite sprite, Vector3 pos, Vector2 size, Color c, int order, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(panel, false);
            go.transform.localPosition = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            if (mat) sr.sharedMaterial = mat;
            sr.sprite = sprite;
            if (sprite.border.sqrMagnitude > 0f) { sr.drawMode = SpriteDrawMode.Sliced; sr.size = size; } // 둥근 모서리 유지
            else { Vector2 native = sprite.bounds.size; go.transform.localScale = new Vector3(size.x / native.x, size.y / native.y, 1f); }
            sr.color = c;
            sr.sortingOrder = 30000 + order;
            sprites.Add(sr);
            baseAlpha[sr] = c.a;
            return sr;
        }

        TextMesh AddText(string name, string text, Vector3 pos, float size, Color c)
        {
            var tm = OrpheusText.Create(panel, name, size, TextAnchor.MiddleCenter);
            tm.transform.localPosition = pos;
            tm.text = text;
            tm.color = c;
            tm.GetComponent<MeshRenderer>().sortingOrder = 30010;
            texts.Add(tm);
            baseAlpha[tm] = c.a;
            baseText[tm] = text;
            return tm;
        }

        /// <summary>둥근 모서리 사각형 (9-slice 없이 단순 스프라이트)</summary>
        Texture2D roundedTex;

        Sprite RoundedSprite()
        {
            const int W = 256, H = 128, R = 18;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = Mathf.Max(R - x, x - (W - 1 - R), 0), dy = Mathf.Max(R - y, y - (H - 1 - R), 0);
                    float a = Mathf.Clamp01(R + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * W + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            roundedTex = tex;
            // 1000px = 1m → 모서리 반경 약 1.8cm. 9-slice 경계 = 반경+여유
            return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 1000f, 0, SpriteMeshType.FullRect, new Vector4(R + 2, R + 2, R + 2, R + 2));
        }

        Vector3 Target()
        {
            return player.HeadPosition + player.HeadForwardFlat * distance + Vector3.up * heightOffset;
        }

        void PlaceImmediately()
        {
            if (!player) return;
            panel.position = Target();
            Face();
        }

        void Face()
        {
            Vector3 look = panel.position - player.HeadPosition; look.y = 0f;
            if (look.sqrMagnitude > 1e-4f) panel.rotation = Quaternion.LookRotation(look);
        }

        void Update()
        {
            if (!player || !panel) return;

            // 머리를 천천히 따라옴 (멀어지면 바로 앞으로)
            Vector3 target = Target();
            float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            panel.position = Vector3.Distance(panel.position, target) > 3f ? target : Vector3.Lerp(panel.position, target, k);
            Face();

            // 그림 애니메이션 (닫히는 중에도 계속)
            if (picture && animFrames.Count > 1)
                picture.sprite = animFrames[(int)((Time.time - shownAt) * animFps) % animFrames.Count];

            if (closing) return;
            if (alpha < 1f) SetAlpha(Mathf.MoveTowards(alpha, 1f, Time.deltaTime / 0.5f));

            // 실제로 걷기 시작하면 자동 닫힘 카운트다운
            Vector3 feet = player.FeetPosition;
            float speed = Time.deltaTime > 1e-5f ? Vector3.Distance(new Vector3(feet.x, 0f, feet.z), new Vector3(lastFeet.x, 0f, lastFeet.z)) / Time.deltaTime : 0f;
            lastFeet = feet;
            if (countdownEnd < 0f && speed > walkingSpeed && Time.time - shownAt > inputDelay) countdownEnd = Time.time + autoCloseSeconds;

            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 4f);
            if (buttonSprite) { var c = ButtonColor; c.a *= pulse * alpha; buttonSprite.color = c; }
            if (countdownEnd >= 0f)
            {
                int left = Mathf.Max(1, Mathf.CeilToInt(countdownEnd - Time.time));
                buttonLabel.text = "확인 (" + left + ")";
                if (Time.time >= countdownEnd) { Close(false); return; }
            }

            if (Time.time - shownAt >= inputDelay && (ButtonPressed() || Poked())) Close(true);
        }

        bool ButtonPressed()
        {
            var kb = Keyboard.current;
            return player.InteractDown
                   || (kb != null && kb.eKey.wasPressedThisFrame)
                   || OVRInput.GetDown(OVRInput.RawButton.X)
                   || OVRInput.GetDown(OVRInput.RawButton.LIndexTrigger);
        }

        bool Poked()
        {
            if (!player.IsXR || !button) return false;
            Vector3 p = button.position;
            return Vector3.Distance(player.RightHandPosition, p) < pokeDistance || Vector3.Distance(player.LeftHandPosition, p) < pokeDistance;
        }

        /// <summary>닫기 (pressed: 버튼으로 확인)</summary>
        public void Close(bool pressed)
        {
            if (closing) return;
            closing = true;
            Closed = true;
            if (pressed && player) player.Haptic(0.35f, 0.12f);
            StartCoroutine(FadeOutAndDestroy(pressed));
        }

        IEnumerator FadeOutAndDestroy(bool pressed)
        {
            if (pressed && buttonSprite) { buttonSprite.color = Color.white; button.localScale *= 0.94f; yield return new WaitForSeconds(0.12f); }
            float from = alpha;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { SetAlpha(Mathf.Lerp(from, 0f, t / 0.5f)); yield return null; }
            Destroy(gameObject);
        }

        void SetAlpha(float a)
        {
            alpha = a;
            foreach (var s in sprites) { if (!s) continue; var c = s.color; c.a = baseAlpha[s] * a; s.color = c; }
            foreach (var t in texts)
            {
                if (!t) continue;
                var c = t.color; c.a = baseAlpha[t] * a; t.color = c;
                // 리치 텍스트 <color=#RRGGBB>는 글자 색 알파를 무시하므로 알파를 붙여 함께 흐려지게
                string src; if (baseText.TryGetValue(t, out src) && src.Contains("<color=#") && t != buttonLabel)
                    t.text = System.Text.RegularExpressions.Regex.Replace(src, "<color=#([0-9A-Fa-f]{6})>", m => "<color=#" + m.Groups[1].Value + ((int)(Mathf.Clamp01(a) * 255)).ToString("X2") + ">");
            }
        }

        void OnDestroy()
        {
            if (roundedTex) Destroy(roundedTex);
        }
    }
}
