// 홀로그램 '두께' 껍질: 캐릭터 뒤 몇 cm 간격으로 겹쳐 그리는 흐린 가산 잔상.
// VR 양안에서 실제 깊이 차가 생겨 한 장짜리 판이 아니라 빛의 덩어리처럼 보이게 함. 텍스처 샘플 1회(밉)
Shader "OrpheusVR/Hologram Shell"
{
 Properties
 {
  _MainTex("Character PNG (script)",2D)="white"{}
  _Color("Color",Color)=(0.3,0.9,0.85,1)
  _Strength("Strength (script)",Range(0,2))=0.35
  _Mip("Blur Mip",Range(0,6))=1.5
  _Dissolve("Dissolve (script)",Range(0,1))=0
  _BottomFade("Bottom Fade",Range(0,0.6))=0
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-2" "RenderType"="Transparent" "IgnoreProjector"="True"}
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
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST,_Color;float _Strength,_Mip,_Dissolve,_BottomFade;
   CBUFFER_END
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;float wy:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
   V vert(A v){V o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;o.wy=TransformObjectToWorld(v.p.xyz).y;return o;}
   half4 frag(V i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    half4 c=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,i.uv,_Mip);
    float lines=.55+.45*sin(i.wy*90-_Time.y*2.5);
    float fade=_BottomFade>0.001?smoothstep(0,_BottomFade,i.uv.y-_BottomFade*.1):1;
    float a=c.a*_Strength*(1-_Dissolve)*lines*fade;
    float3 col=lerp(_Color.rgb,c.rgb*_Color.rgb*2,.35);
    return half4(col*a,0);
   }
   ENDHLSL
  }
 }
}
