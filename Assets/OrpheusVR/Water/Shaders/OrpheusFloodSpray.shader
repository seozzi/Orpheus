// 침수 물줄기·물보라·물안개 파티클 (절차적 원형, 텍스처 없음). 프리멀티플라이드 알파, 정점 색 사용, 안개 반영
Shader "OrpheusVR/Flood Spray"
{
 Properties { _Boost("Boost", Range(0, 4)) = 1 _Soft("Softness", Range(0.05, 1)) = 0.6 }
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
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float _Boost, _Soft;
   CBUFFER_END
   struct A { float4 p:POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct V { float4 p:SV_POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; half fog:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
   V vert(A v)
   {
    V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.p = TransformObjectToHClip(v.p.xyz); o.c = v.c; o.uv = v.uv; o.fog = ComputeFogFactor(o.p.z);
    return o;
   }
   half4 frag(V i) : SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float r = length(i.uv * 2 - 1);
    half a = saturate((1 - r) / _Soft);
    a *= i.c.a;
    half3 c = MixFog(i.c.rgb * _Boost, i.fog);
    return half4(c * a, a);
   }
   ENDHLSL
  }
 }
 FallBack Off
}
