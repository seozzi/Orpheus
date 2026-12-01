// 홀로그램 발밑 빛 웅덩이 (절차적, 텍스처 없음). 가산. _Intensity는 HologramPresence가 설정
Shader "OrpheusVR/Hologram Ground Glow"
{
 Properties
 {
  _Color("Color",Color)=(0.25,0.9,0.85,1)
  _Intensity("Intensity (script)",Range(0,2))=1
  _RingSpeed("Ring Speed",Float)=0.22
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-1" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Blend One One
   ZWrite Off
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float4 _Color;float _Intensity,_RingSpeed;
   CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
   V vert(A v){V o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
   half4 frag(V i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float r=length(i.uv*2-1);
    float core=saturate(1-r);core*=core;
    float k=frac(_Time.y*_RingSpeed);
    float ring=(1-smoothstep(0,.06,abs(r-k*.95)))*(1-k)*saturate(1-r);
    return half4(_Color.rgb*(core*.55+ring*.35)*_Intensity,0);
   }
   ENDHLSL
  }
 }
}
