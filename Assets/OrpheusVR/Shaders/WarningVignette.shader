// 뒤돌아봄 경고용 화면 가장자리 붉은 비네트 (절차적, 텍스처 없음).
// 카메라 앞 쿼드에 그려서 포스트 프로세싱 없이 동작 (Quest 3 멀티뷰 지원).
// _Intensity(0~1)는 LookBackWarningFX가 경고 강도에 맞춰 설정.
Shader "OrpheusVR/Warning Vignette"
{
 Properties
 {
  _Color("Color",Color)=(0.45,0,0,1)
  _Intensity("Intensity (script)",Range(0,1))=0
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   ZTest Always
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float4 _Color;float _Intensity;
   CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
   V vert(A v){V o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
   half4 frag(V i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float I=saturate(_Intensity);
    float r=length(i.uv*2-1);           // 화면 중앙 0, 가장자리 1, 모서리 1.41
    float inner=lerp(0.95,0.3,I);        // 강할수록 붉은 테두리가 안쪽으로 파고듦
    float a=smoothstep(inner,inner+0.6,r);
    return half4(_Color.rgb,a*lerp(0.35,0.9,I)*step(0.001,I));
   }
   ENDHLSL
  }
 }
}
