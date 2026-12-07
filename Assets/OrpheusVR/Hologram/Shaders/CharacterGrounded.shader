// 에우리디케: 홀로그램이 아니라 '그 공간에 실제로 서 있는 사람'처럼 보이게 하는 셰이더 (영상·PNG 공용)
// - 테두리 빛·오라·스캔라인·깜빡임·청록 글로우 없음. 불투명한 사람 (가장자리만 부드럽게)
// - 동굴의 실시간 조명(포인트 라이트·주광·환경광)을 받아 색이 공간에 맞춰짐 → 붙여 넣은 사진처럼 뜨지 않게
// - 알파 윤곽을 흐려 만든 가짜 노멀로 몸의 둥근 면이 빛을 다르게 받음 (빌보드가 돌면 밝은 쪽이 바뀜)
// - 안개(Fog) 적용, 디졸브는 빛나는 테두리 없이 흩어지듯 사라짐
// - 속성 이름(_MainTex, _Opacity, _Dissolve, _Seed)은 EurydiceHologramActor·HologramPresence와 호환
// Quest 3: 본 패스 1개, 텍스처 샘플 5회, 추가 라이트 루프. 포스트 프로세싱 없음
Shader "OrpheusVR/Character Grounded"
{
 Properties
 {
  _MainTex("Character (video or PNG)",2D)="white"{}
  _Tint("Tint",Color)=(1,1,1,1)
  _Opacity("Opacity",Range(0,1))=1
  _Dissolve("Dissolve",Range(0,1))=0
  _NoiseScale("Dissolve Noise Scale",Float)=18
  [Header(Scene Lighting)]
  _SceneLighting("Scene Lighting Amount",Range(0,1))=0.85
  _Exposure("Exposure",Range(0.5,4))=1.6
  _MinLight("Minimum Light",Range(0,1))=0.32
  _AmbientScale("Ambient Scale",Range(0,4))=1.5
  _MainLightScale("Main (directional) Light Scale",Range(0,1))=0.25
  _Wrap("Light Wrap (soft skin/cloth)",Range(0,1))=0.6
  _AdditionalLightScale("Point/Spot Light Scale",Range(0,1))=1
  _LightCeiling("Light Ceiling (hue-preserving clamp)",Range(0.5,8))=8
  _LightSaturation("Light Color Saturation",Range(0,1))=1
  _NormalStrength("Pseudo Normal Strength",Range(0,12))=4
  _NormalSpread("Pseudo Normal Spread (uv)",Range(0.002,0.05))=0.014
  _BlurMip("Blur Mip",Range(0,7))=3.5
  [Header(Edge)]
  _EdgeDarken("Silhouette Edge Darken (contact)",Range(0,1))=0.25
  _AlphaClip("Alpha Clip",Range(0,0.5))=0.08
  _Seed("Seed (script)",Float)=0
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
  Pass
  {
   Name "CharacterGrounded"
   Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   ZTest LEqual
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
   #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST,_Tint;
    float _Opacity,_Dissolve,_NoiseScale,_SceneLighting,_Exposure,_MinLight,_AmbientScale,_MainLightScale,_Wrap;
    float _AdditionalLightScale,_LightCeiling,_LightSaturation;
    float _NormalStrength,_NormalSpread,_BlurMip,_EdgeDarken,_AlphaClip,_Seed;
   CBUFFER_END
   struct Attributes {float4 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct Varyings
   {
    float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;
    float3 axR:TEXCOORD2;float3 axU:TEXCOORD3;float3 axF:TEXCOORD4;float fog:TEXCOORD5;
    UNITY_VERTEX_OUTPUT_STEREO
   };
   float hash21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float noise21(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);}
   Varyings vert(Attributes v)
   {
    Varyings o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world=TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS=TransformWorldToHClip(o.world);
    o.uv=TRANSFORM_TEX(v.uv,_MainTex);
    // 쿼드 축 (비균등 스케일 제거). forward = 보는 사람 반대쪽
    o.axR=normalize(UNITY_MATRIX_M._m00_m10_m20);o.axU=normalize(UNITY_MATRIX_M._m01_m11_m21);o.axF=normalize(UNITY_MATRIX_M._m02_m12_m22);
    o.fog=ComputeFogFactor(o.positionCS.z);
    return o;
   }
   half3 Accumulate(float3 n,float3 pos,float2 screenUV)
   {
    half3 sum=SampleSH(n)*_AmbientScale;
    Light ml=GetMainLight();
    sum+=ml.color*saturate((dot(n,ml.direction)+_Wrap)/(1+_Wrap))*_MainLightScale;
    #if defined(_ADDITIONAL_LIGHTS)
    InputData inputData=(InputData)0;
    inputData.positionWS=pos;inputData.normalizedScreenSpaceUV=screenUV;
    uint count=GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
     Light l=GetAdditionalLight(lightIndex,pos);
     sum+=l.color*l.distanceAttenuation*_AdditionalLightScale*saturate((dot(n,l.direction)+_Wrap)/(1+_Wrap));
    LIGHT_LOOP_END
    #endif
    return sum;
   }
   half4 frag(Varyings i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    half4 c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
    clip(c.a-_AlphaClip);
    // 디졸브: 빛나는 테두리 없이 부드럽게 흩어짐
    float n0=noise21(i.uv*_NoiseScale+_Seed)*.7+noise21(i.uv*_NoiseScale*2.7)*.3;
    float th=lerp(-.08,1.08,_Dissolve);
    float mask=smoothstep(th-.06,th+.06,n0);
    // 가짜 노멀 (실루엣이 둥글게 말려 들어가는 방향)
    float d=_NormalSpread;
    float aL=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,i.uv-float2(d,0),_BlurMip).a;
    float aR=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,i.uv+float2(d,0),_BlurMip).a;
    float aD=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,i.uv-float2(0,d*.6),_BlurMip).a;
    float aU=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,i.uv+float2(0,d*.6),_BlurMip).a;
    float blur=(aL+aR+aD+aU)*.25;
    float3 nq=normalize(float3((aL-aR)*_NormalStrength,(aD-aU)*_NormalStrength,1));
    float3 nWS=normalize(i.axR*nq.x+i.axU*nq.y-i.axF*nq.z);
    float2 suv=GetNormalizedScreenSpaceUV(i.positionCS);
    half3 light=Accumulate(nWS,i.world,suv)*_Exposure;
    // 가까운 색 조명에 얼굴이 하얗게/한 색으로 날아가지 않게: 채도 낮추고 색상 유지한 채 상한
    light=lerp((half3)dot(light,half3(.299,.587,.114)),light,_LightSaturation);
    light*=min(1,_LightCeiling/max(max(light.r,max(light.g,light.b)),1e-3));
    light=max(light,_MinLight);
    half3 col=c.rgb*_Tint.rgb;
    col*=lerp(half3(1,1,1),light,_SceneLighting);
    // 실루엣 가장자리를 살짝 어둡게 (빛나는 테두리의 반대: 공간에 놓인 물체처럼)
    col*=1-_EdgeDarken*saturate((c.a-blur)*3);
    col=MixFog(col,i.fog);
    return half4(col,saturate(c.a*_Opacity*_Tint.a*mask));
   }
   ENDHLSL
  }
 }
 FallBack Off
}
