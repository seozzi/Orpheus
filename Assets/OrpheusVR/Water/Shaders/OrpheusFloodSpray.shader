// 침수 물줄기·물보라·물안개 (프리멀티플라이드 알파, 안개 반영, 싱글 패스 인스턴스드/멀티뷰).
// 기본: 파티클용 절차적 원형 (_Ring=1이면 수면에 퍼지는 물결 고리).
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
  _NoiseTex("Noise (b foam, a caustic)", 2D) = "gray" {}
  _Color("Stream color", Color) = (0.78, 0.95, 1, 1)
  _Tint("Stream deep tint", Color) = (0.08, 0.36, 0.42, 1)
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
    float _Boost, _Soft, _Ring;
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
    // uv.x = 둘레(0~1), uv.y = 균열에서부터 길이(m)
    float2 uvA = float2(i.uv.x * 1.0 + _Seed, i.uv.y * 0.28 - t * _Speed * 0.28);
    float2 uvB = float2(i.uv.x * 2.0 - _Seed * 0.7, i.uv.y * 0.55 - t * _Speed * 0.42);
    half4 nA = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvA);
    half4 nB = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvB);
    half streak = saturate(nA.b * 1.3 + nB.b * 0.9);          // 흰 물살 줄무늬
    half body = saturate(nA.a * 0.8 + nB.a * 0.6 + 0.25);       // 물빛 덩어리
    float3 Vd = GetWorldSpaceNormalizeViewDir(i.wp);
    half ndv = abs(dot(normalize(i.wn), Vd));
    // 가운데(정면)는 진하고 가장자리는 투명 → 둥근 물기둥으로 읽힘
    half core = smoothstep(0.05, 0.75, ndv);
    half a = core * (0.32 + 0.68 * streak) * body;
    // 끝으로 갈수록 갈라져서 물방울로
    half breakup = saturate((nB.b + nA.a * 0.6) * 1.8 - prog * prog * 1.3);
    a *= lerp(1, breakup, prog);
    // 처음 터질 때 균열에서 수면까지 뻗어 나감
    a *= saturate((_Reveal - prog) * 8);
    a *= i.c.a * _Intensity;
    half3 col = lerp(_Tint.rgb, _Color.rgb, saturate(streak * 0.9 + (1 - core) * 0.3));
    col += pow(saturate(nA.a * nB.b * 2.2), 4) * 1.2;           // 반짝이는 하이라이트
    col *= _Boost;
    col = MixFog(col, i.fog);
    a = saturate(a);
    return half4(col * a, a);
   #else
    float r = length(i.uv * 2 - 1);
    half disc = saturate((1 - r) / _Soft);
    half ring = saturate(1 - abs(r - 0.78) / 0.14) * saturate((1 - r) * 12);
    half a = lerp(disc, ring, _Ring) * i.c.a;
    half3 c = MixFog(i.c.rgb * _Boost, i.fog);
    return half4(c * a, a);
   #endif
   }
   ENDHLSL
  }
 }
 FallBack Off
}
