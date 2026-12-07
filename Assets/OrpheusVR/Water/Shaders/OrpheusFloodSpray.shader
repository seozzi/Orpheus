// 침수 물줄기·물보라·물안개 (프리멀티플라이드 알파, 안개 반영, 싱글 패스 인스턴스드/멀티뷰).
// 기본: 파티클용 절차적 원형 (_Ring=1이면 수면에 퍼지는 물결 고리, _Drop=1이면 하이라이트가 있는 물방울).
// FLOOD_STREAM 키워드: 벽 균열에서 쏟아지는 물줄기 본체 튜브 메시. 노이즈를 길이 방향으로 흘려 물살 줄무늬,
// 가장자리(시선과 비스듬한 면)는 투명하게 해서 부피감, 끝으로 갈수록 물줄기가 갈라짐.
// 키워드는 같은 머티리얼(Resources/OrpheusFloodSpray)을 복제해서 켜므로 셰이더가 빌드에 포함됨.
Shader "OrpheusVR/Flood Spray"
{
 Properties
 {
  _Boost("Boost", Range(0, 4)) = 1
  _Soft("Softness", Range(0.05, 1)) = 0.6
  _Ring("Ring (0 disc, 1 ripple ring)", Range(0, 1)) = 0
  _Drop("Droplet (highlight core)", Range(0, 1)) = 0
  _NoiseTex("Noise (b foam, a caustic)", 2D) = "gray" {}
  _Color("Stream color", Color) = (0.88, 0.98, 1, 1)
  _Tint("Stream deep tint", Color) = (0.16, 0.52, 0.66, 1)
  _Speed("Stream scroll (m/s)", Float) = 4.5
  _Intensity("Stream intensity", Range(0, 1)) = 1
  _Reveal("Stream reveal (0-1 along length)", Range(0, 1.2)) = 1.2
  _Expand("Sheath expand (m)", Float) = 0
  _Seed("Seed", Float) = 0
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Blend One OneMinusSrcAlpha
   ZWrite Off
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #pragma multi_compile_fog
   #pragma multi_compile_local _ FLOOD_STREAM
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

   TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
   CBUFFER_START(UnityPerMaterial)
    float _Boost, _Soft, _Ring, _Drop;
    float4 _NoiseTex_ST;
    half4 _Color, _Tint;
    float _Speed, _Intensity, _Reveal, _Expand, _Seed;
   CBUFFER_END

   struct A
   {
    float4 p:POSITION; half4 c:COLOR; float2 uv:TEXCOORD0;
   #if defined(FLOOD_STREAM)
    float3 n:NORMAL;
   #endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
   };
   struct V
   {
    float4 p:SV_POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; half fog:TEXCOORD1;
   #if defined(FLOOD_STREAM)
    float3 wp:TEXCOORD2; float3 wn:TEXCOORD3;
   #endif
    UNITY_VERTEX_OUTPUT_STEREO
   };

   V vert(A v)
   {
    V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
   #if defined(FLOOD_STREAM)
    // c.g = 길이 진행도(0 균열 → 1 수면). 바깥 물보라 껍질은 끝으로 갈수록 더 퍼짐
    float3 pos = v.p.xyz + v.n * _Expand * (0.35 + v.c.g * 1.3);
    float3 wp = TransformObjectToWorld(pos);
    o.wp = wp; o.wn = TransformObjectToWorldNormal(v.n);
    o.p = TransformWorldToHClip(wp);
   #else
    o.p = TransformObjectToHClip(v.p.xyz);
   #endif
    o.c = v.c; o.uv = v.uv; o.fog = ComputeFogFactor(o.p.z);
    return o;
   }

   half4 frag(V i) : SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
   #if defined(FLOOD_STREAM)
    float t = _Time.y;
    float prog = i.c.g;
    // uv.x = 둘레(0~1), uv.y = 균열에서부터 길이(m). 가늘고 빠른 물살 가닥 두 겹
    // 둘레 방향은 촘촘, 길이 방향은 길게 늘려서 셀 무늬가 아니라 흐르는 가닥으로
    float2 uvA = float2(i.uv.x * 4.0 + _Seed, i.uv.y * 0.12 - t * _Speed * 0.12);
    float2 uvB = float2(i.uv.x * 7.0 - _Seed * 0.7, i.uv.y * 0.22 - t * _Speed * 0.2);
    half4 nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvA);
    half4 nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvB);
    half strands = saturate(nA.b * 1.35 + nB.b * 1.05);
    half lines = smoothstep(0.22, 0.85, strands);              // 흰 물살 가닥 (사이사이는 비침)
    float3 N = normalize(i.wn);
    // 물살 굴곡으로 법선을 살짝 흔들어 하이라이트가 가닥을 따라 반짝이게
    N = normalize(N + (half3(nA.a, nB.a, nA.b) - 0.5) * 0.6);
    float3 Vd = GetWorldSpaceNormalizeViewDir(i.wp);
    half ndv = abs(dot(N, Vd));
    half rim = 1 - ndv;
    half core = smoothstep(0.15, 0.9, ndv);
    // 투명한 물 + 가닥 + 가장자리(실루엣) 거품
    half bodyA = core * (0.07 + 0.48 * lines);
    half edgeFoam = smoothstep(0.55, 0.95, rim) * smoothstep(0.35, 0.75, nB.a + nA.b * 0.6);
    half a = max(bodyA, edgeFoam * 0.45);
    // 끝으로 갈수록 갈라져서 물방울로
    half breakup = saturate((nB.b + nA.a * 0.6) * 1.8 - prog * prog * 1.3);
    a *= lerp(1, breakup, prog);
    // 처음 터질 때 균열에서 수면까지 뻗어 나감
    a *= saturate((_Reveal - prog) * 8);
    a *= i.c.a * _Intensity;
    // 색: 맑은 청록 몸통 → 흰 가닥, 프레넬 반사, 위쪽 조명 하이라이트, 반짝임
    half3 col = lerp(_Tint.rgb, _Color.rgb, saturate(lines * 0.85 + edgeFoam));
    col += pow(rim, 3) * half3(0.55, 0.8, 0.9) * 0.6;
    float3 L = normalize(float3(0.25, 1.0, 0.15));
    float3 H = normalize(L + Vd);
    col += pow(saturate(dot(N, H)), 70) * 1.4 * (0.4 + lines);
    col += pow(saturate(nA.a * nB.b * 2.2), 4) * 0.8;
    col *= _Boost;
    col = MixFog(col, i.fog);
    a = saturate(a);
    return half4(col * a, a);
   #else
    float r = length(i.uv * 2 - 1);
    half disc = saturate((1 - r) / _Soft);
    half ring = saturate(1 - abs(r - 0.78) / 0.14) * saturate((1 - r) * 12);
    half a = lerp(disc, ring, _Ring);
    half3 c = i.c.rgb;
    // 물방울: 가운데가 맑고 한쪽에 흰 반짝임 (가늘게 늘린 스트레치 빌보드와 함께 쓰면 물줄기 가닥)
    float2 d = i.uv * 2 - 1;
    half drop = pow(saturate(1 - r), 1.3);
    half hl = pow(saturate(1 - length(d - float2(0.2, -0.2)) * 1.8), 3);
    a = lerp(a, drop, _Drop);
    c = lerp(c, lerp(c * 0.75, half3(1, 1, 1), hl), _Drop);
    a *= i.c.a;
    c = MixFog(c * _Boost, i.fog);
    return half4(c * a, a);
   #endif
   }
   ENDHLSL
  }
 }
 FallBack Off
}
