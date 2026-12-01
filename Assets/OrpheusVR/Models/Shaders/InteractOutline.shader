// 상호작용 가능한 소품의 흰색 빛나는 외곽선 (포스트 프로세싱 없이, Quest용)
// 두 머티리얼로 씀: Mask(_Mode=0)가 물체 실루엣을 스텐실에 찍고, Outline(_Mode=1)이 법선 방향으로 부풀린 껍데기를 실루엣 밖에만 그림.
// 렌더러 머티리얼 배열 끝에 [Mask, Outline] 순서로 추가. 큐로 순서를 보장(Mask 3009 → Outline 3010).
Shader "OrpheusVR/Interact Outline"
{
 Properties
 {
  [HDR]_Color("Outline Color",Color)=(1.6,1.6,1.6,1)
  _Width("Width (m, world)",Range(0,0.05))=0.012
  _PulseSpeed("Pulse Speed",Range(0,6))=2.2
  _PulseMin("Pulse Min",Range(0,1))=0.45
  [Enum(Mask,0,Outline,1)]_Mode("Mode",Float)=1
  [Enum(UnityEngine.Rendering.ColorWriteMask)]_ColorMask("Color Mask",Float)=15
  [Enum(UnityEngine.Rendering.CompareFunction)]_StencilComp("Stencil Comp",Float)=6
  [Enum(UnityEngine.Rendering.StencilOp)]_StencilPass("Stencil Pass",Float)=0
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Blend SrcAlpha One
   ZWrite Off
   ZTest LEqual
   Cull Back
   ColorMask [_ColorMask]
   Stencil {Ref 64 ReadMask 64 WriteMask 64 Comp [_StencilComp] Pass [_StencilPass]}
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float4 _Color;float _Width,_PulseSpeed,_PulseMin,_Mode,_ColorMask,_StencilComp,_StencilPass;
   CBUFFER_END
   struct A{float4 p:POSITION;float3 n:NORMAL;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V{float4 p:SV_POSITION;UNITY_VERTEX_OUTPUT_STEREO};
   V vert(A v)
   {
    V o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 w=TransformObjectToWorld(v.p.xyz);
    w+=normalize(TransformObjectToWorldNormal(v.n))*_Width*_Mode; // Mask는 원래 형태 그대로
    o.p=TransformWorldToHClip(w);
    return o;
   }
   half4 frag(V i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float pulse=lerp(_PulseMin,1,0.5+0.5*sin(_Time.y*_PulseSpeed));
    return half4(_Color.rgb,pulse*_Color.a);
   }
   ENDHLSL
  }
 }
}
