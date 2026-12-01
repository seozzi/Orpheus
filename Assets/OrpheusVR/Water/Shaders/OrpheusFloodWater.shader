// S2-3 침수 수면 (Quest 3용 가벼운 물).
// 노멀맵 2장 스크롤 + 프레넬 + 큐브맵 반사 + 근처 점광원 4개 하이라이트 + 폭포 낙하점 거품.
// 굴절·Depth Fade·실시간 반사 없음 (Opaque/Depth Texture 불필요). 싱글 패스 인스턴스드/멀티뷰 지원.
// 텍스처(_NoiseTex)는 OrpheusFlood가 실행 시 만들어 넣음: rg=노멀, b=거품, a=물빛 일렁임.
Shader "OrpheusVR/Flood Water"
{
 Properties
 {
  _NoiseTex("Noise (rg normal, b foam, a caustic)", 2D) = "bump" {}
  _DeepColor("Deep", Color) = (0.004, 0.03, 0.04, 0.93)
  _ShallowColor("Shallow", Color) = (0.015, 0.12, 0.14, 0.78)
  _GlowColor("Underworld glow", Color) = (0.12, 0.85, 0.8, 1)
  _FoamColor("Foam", Color) = (0.8, 0.96, 1, 1)
  _Scale("UV per meter", Float) = 0.32
  _Flow("Flow dir (xy) speed (z)", Vector) = (0, -1, 0.12, 0)
  _Turbulence("Turbulence", Range(0, 1)) = 0
  _Foam("Foam", Range(0, 1)) = 0
  _WaveAmp("Wave amplitude (m)", Float) = 0.025
  _NormalStrength("Normal strength", Float) = 0.45
  _Reflect("Reflection", Range(0, 2)) = 0.18
  _Glow("Glow", Range(0, 2)) = 0.12
  _Alpha("Alpha", Range(0, 1)) = 1
  _EdgeFade("Edge fade (m)", Float) = 2.5
  _Bounds("Bounds xz min/max", Vector) = (18, 53, 38, 84)
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

   TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
   CBUFFER_START(UnityPerMaterial)
    float4 _NoiseTex_ST;
    half4 _DeepColor, _ShallowColor, _GlowColor, _FoamColor;
    float _Scale; float4 _Flow; float _Turbulence, _Foam, _WaveAmp, _NormalStrength, _Reflect, _Glow, _Alpha, _EdgeFade;
    float4 _Bounds;
    // 폭포 낙하점 xyz, w=반경 (OrpheusFlood가 매 프레임 갱신)
    float4 _Impact0, _Impact1, _Impact2, _Impact3;
    // 근처 점광원: 위치 xyz + 1/범위, 색(강도 포함)
    float4 _LPos0, _LPos1, _LPos2, _LPos3;
    half4 _LCol0, _LCol1, _LCol2, _LCol3;
   CBUFFER_END

   struct A { float4 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct V
   {
    float4 p:SV_POSITION;
    float3 wp:TEXCOORD0;
    float2 mask:TEXCOORD1; // x=낙하점 거품, y=가장자리 페이드
    half fog:TEXCOORD2;
    UNITY_VERTEX_OUTPUT_STEREO
   };

   float Impact(float3 wp, float4 imp, float t, inout float bump)
   {
    if (imp.w <= 0) return 0;
    float d = distance(wp.xz, imp.xz);
    float k = saturate(1 - d / imp.w);
    bump += sin(d * 5.5 - t * 9) * exp(-d * 0.45) * 0.06 * saturate(imp.w);
    return k * k;
   }

   V vert(A v)
   {
    V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 wp = TransformObjectToWorld(v.p.xyz);
    float t = _Time.y;
    float amp = _WaveAmp * (1 + 2.2 * _Turbulence);
    float h = sin(dot(wp.xz, float2(0.9, 0.4)) * 1.7 + t * 2.1) * 0.5
            + sin(dot(wp.xz, float2(-0.3, 1.0)) * 2.3 + t * 2.7) * 0.35
            + sin(dot(wp.xz, float2(0.6, -0.8)) * 3.1 + t * 3.4) * 0.15;
    float bump = 0;
    float foam = Impact(wp, _Impact0, t, bump) + Impact(wp, _Impact1, t, bump) + Impact(wp, _Impact2, t, bump) + Impact(wp, _Impact3, t, bump);
    float2 e = min(wp.xz - _Bounds.xy, _Bounds.zw - wp.xz);
    float edge = saturate(min(e.x, e.y) / max(_EdgeFade, 0.01));
    wp.y += (h * amp + bump * _Turbulence) * edge;
    o.wp = wp;
    o.mask = float2(saturate(foam), edge);
    o.p = TransformWorldToHClip(wp);
    o.fog = ComputeFogFactor(o.p.z);
    return o;
   }

   half3 PointSpec(float3 wp, float3 N, float3 Vd, float4 lp, half4 lc)
   {
    float3 L = lp.xyz - wp;
    float d2 = dot(L, L);
    L *= rsqrt(max(d2, 1e-4));
    float att = saturate(1 - d2 * lp.w * lp.w);
    float3 H = normalize(L + Vd);
    float s = pow(saturate(dot(N, H)), 180) * 6 + pow(saturate(dot(N, H)), 24) * 0.25;
    return lc.rgb * s * att * att;
   }

   half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float t = _Time.y;
    float spd = _Flow.z * (1 + 3 * _Turbulence);
    float2 dir = normalize(_Flow.xy + 1e-4);
    float2 uv = i.wp.xz * _Scale;
    half4 n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv + dir * t * spd);
    half4 n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv * 1.73 + float2(-dir.y, dir.x) * t * spd * 0.7 + 0.37);
    float2 nxy = (n1.rg * 2 - 1) + (n2.rg * 2 - 1);
    float k = _NormalStrength * (1 + 1.3 * _Turbulence);
    float3 N = normalize(float3(nxy.x * k, 1, nxy.y * k));
    float3 Vd = GetWorldSpaceNormalizeViewDir(i.wp);
    if (!front) N = float3(-N.x, -N.y, -N.z);

    float ndv = saturate(dot(N, Vd));
    float fres = 0.03 + 0.97 * pow(1 - ndv, 4);

    half3 refl = GlossyEnvironmentReflection(reflect(-Vd, N), 0.08h, 1.0h) * _Reflect;
    half3 body = lerp(_ShallowColor.rgb, _DeepColor.rgb, saturate(fres * 1.6));
    // 저승 물빛: 노멀맵 a 채널 두 장을 곱해 생기는 일렁이는 줄무늬
    half caust = saturate(n1.a * n2.a * 2.2);
    half3 glow = _GlowColor.rgb * _Glow * (0.25 + caust * (0.9 + _Turbulence));

    half3 spec = PointSpec(i.wp, N, Vd, _LPos0, _LCol0) + PointSpec(i.wp, N, Vd, _LPos1, _LCol1)
               + PointSpec(i.wp, N, Vd, _LPos2, _LCol2) + PointSpec(i.wp, N, Vd, _LPos3, _LCol3);
    Light ml = GetMainLight();
    spec += ml.color * pow(saturate(dot(N, normalize(ml.direction + Vd))), 220) * 2;

    // 거품: 난류 + 폭포 낙하점 주변
    half foamAmt = saturate(_Foam * 0.22 + i.mask.x * (0.7 + 0.5 * _Turbulence));
    half fn = n1.b * n2.b * 1.7 + n1.b * 0.25;
    half foam = smoothstep(0.95 - foamAmt * 0.65, 1.05 - foamAmt * 0.45, fn) * saturate(foamAmt * 1.5);

    half3 col = body + glow + refl * fres + spec;
    col = lerp(col, _FoamColor.rgb * (0.55 + 0.45 * caust), foam);
    half a = lerp(_ShallowColor.a, _DeepColor.a, fres);
    a = saturate(max(a, foam * 0.95) + Luminance(spec) * 0.5);
    if (!front) { col = _DeepColor.rgb * 2 + glow * 0.6 + spec * 0.3; a = 0.85; }
    col = MixFog(col, i.fog);
    return half4(col, a * i.mask.y * _Alpha);
   }
   ENDHLSL
  }
 }
 FallBack Off
}
