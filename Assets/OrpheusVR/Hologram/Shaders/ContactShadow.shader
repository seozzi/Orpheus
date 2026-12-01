// 발밑 접지 그림자 (절차적, 텍스처 없음). 빛 웅덩이 대신 어두운 타원으로 '바닥에 서 있음'을 보여 줌
// _Intensity는 HologramPresence가 보이는 정도에 맞춰 설정 (Hologram Ground Glow와 같은 속성 이름)
Shader "OrpheusVR/Contact Shadow"
{
 Properties
 {
  _Color("Shadow Color",Color)=(0,0,0,1)
  _Intensity("Intensity (script)",Range(0,2))=1
  _Darkness("Darkness",Range(0,1))=0.55
  _Softness("Softness",Range(0.05,1))=0.75
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-1" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float4 _Color;float _Intensity,_Darkness,_Softness;
   CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
   V vert(A v){V o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
   half4 frag(V i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float2 q=i.uv*2-1;q.y*=1.6; // 앞뒤로 납작한 타원
    float r=length(q);
    float a=1-smoothstep(1-_Softness,1,r);
    return half4(_Color.rgb,a*a*_Darkness*saturate(_Intensity));
   }
   ENDHLSL
  }
 }
}
