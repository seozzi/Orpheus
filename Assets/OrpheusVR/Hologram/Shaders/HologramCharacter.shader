// 2D PNG 홀로그램 캐릭터 (에우리디케·하데스·정령 공용). EurydiceHologram.shader와 속성 이름 호환
// 입체감: 알파 윤곽에서 만든 가짜 노멀 + 월드 조명 방향(빌보드가 돌면 밝은 쪽이 바뀜), 안쪽 림, 바깥 오라(추가 패스), 옷자락 흔들림(UV)
// Quest 3: 텍스처 샘플 본 패스 6회, 오라 패스 2회. 포스트 프로세싱 없음
Shader "OrpheusVR/Hologram Character"
{
 Properties
 {
  _MainTex("Character PNG",2D)="white"{}
  _Tint("Tint",Color)=(1,1,1,1)
  _GlowOpacity("Cyan Glow Opacity",Range(0,1))=0.12
  _Opacity("Opacity",Range(0,1))=0.7
  _Dissolve("Dissolve",Range(0,1))=0
  _EdgeColor("Dissolve Edge",Color)=(0.15,1.5,1.25,1)
  _NoiseScale("Noise Scale",Float)=24
  [Header(Volume)]
  _KeyDir("Key Light Dir (world)",Vector)=(0.35,0.9,-0.25,0)
  _Ambient("Shadow Side Brightness",Range(0,1))=0.62
  _FillColor("Shadow Fill Color",Color)=(0.25,0.55,0.6,1)
  _NormalStrength("Pseudo Normal Strength",Range(0,12))=5
  _NormalSpread("Pseudo Normal Spread (uv)",Range(0.002,0.05))=0.014
  _BlurMip("Blur Mip",Range(0,7))=3.5
  _RimColor("Rim Color",Color)=(0.45,1.1,1.0,1)
  _RimStrength("Rim Strength",Range(0,3))=0.9
  _RimWidth("Rim Sharpness",Range(0.5,8))=3
  [Header(Aura)]
  _AuraColor("Aura Color",Color)=(0.25,0.85,0.8,1)
  _AuraStrength("Aura Strength",Range(0,3))=0.75
  _AuraMip("Aura Mip (blur)",Range(2,8))=5
  _AuraSpread("Aura Spread",Range(0.8,1))=0.93
  [Header(Motion)]
  _Flutter("Cloth Flutter (uv)",Range(0,0.02))=0.004
  _FlutterSpeed("Flutter Speed",Float)=1.6
  _HemLow("Flutter Zone Low (uv y)",Range(0,1))=0.04
  _HemHigh("Flutter Zone High (uv y)",Range(0,1))=0.55
  _HairFlutter("Top Flutter",Range(0,1))=0.5
  _Flicker("Flicker",Range(0,1))=0.25
  _BandStrength("Scan Band",Range(0,1))=0.18
  _ScanAlpha("Scanline See-through",Range(0,0.8))=0.22
  _ScanFreq("Scanline Density (per m)",Float)=140
  _BottomFade("Bottom Fade (uv y, 흉상 아래를 연기처럼)",Range(0,0.6))=0
  _Speak("Speaking (script)",Range(0,1))=0
  _Seed("Seed (script)",Float)=0
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
  CBUFFER_START(UnityPerMaterial)
   float4 _MainTex_ST,_Tint,_EdgeColor,_KeyDir,_FillColor,_RimColor,_AuraColor;
   float _Opacity,_Dissolve,_NoiseScale,_GlowOpacity,_Ambient,_NormalStrength,_NormalSpread,_BlurMip,_RimStrength,_RimWidth;
   float _AuraStrength,_AuraMip,_AuraSpread,_Flutter,_FlutterSpeed,_HemLow,_HemHigh,_HairFlutter,_Flicker,_BandStrength,_Speak,_Seed,_BottomFade,_ScanAlpha,_ScanFreq;
  CBUFFER_END
  struct Attributes {float4 positionOS:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
  struct Varyings {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;float3 lightQ:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
  float hash21(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
  float noise21(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);}
  Varyings vert(Attributes v)
  {
   Varyings o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
   o.positionCS=TransformObjectToHClip(v.positionOS.xyz);o.world=TransformObjectToWorld(v.positionOS.xyz);o.uv=TRANSFORM_TEX(v.uv,_MainTex);
   // 조명 방향을 쿼드 기준(오른쪽 x, 위 y, 보는 사람 쪽 z)으로. 비균등 스케일 영향을 없애려고 축을 정규화
   float3 r=normalize(UNITY_MATRIX_M._m00_m10_m20),u=normalize(UNITY_MATRIX_M._m01_m11_m21),f=normalize(UNITY_MATRIX_M._m02_m12_m22);
   float3 L=normalize(_KeyDir.xyz+1e-5);
   o.lightQ=float3(dot(L,r),dot(L,u),-dot(L,f));
   return o;
  }
  float2 FlutterUV(float2 uv)
  {
   float t=_Time.y*_FlutterSpeed+_Seed;
   float hem=smoothstep(_HemLow,_HemLow+.12,uv.y)*smoothstep(_HemHigh,_HemHigh-.3,uv.y);
   float top=smoothstep(.72,.97,uv.y)*_HairFlutter;
   float s=sin(t+uv.y*13)*.6+sin(t*1.73+uv.y*29+1.7)*.4;
   float inner=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv,4).a;
   float edgeOnly=1-smoothstep(.55,.95,inner); // 안쪽(얼굴·몸통)은 고정, 바깥 천·머리카락만
   uv.x+=s*_Flutter*(hem+top)*edgeOnly*(1+_Speak*.5);
   return uv;
  }
  float BottomFade(float2 uv)
  {
   if(_BottomFade<=0.001)return 1;
   float w=noise21(float2(uv.x*6,_Time.y*.35+_Seed))*.35;
   return smoothstep(0,_BottomFade,uv.y-_BottomFade*(w-.1));
  }
  float DissolveMask(float2 uv,out float edge)
  {
   float n=noise21(uv*_NoiseScale),threshold=lerp(-.065,1.065,_Dissolve);
   edge=(1-smoothstep(.025,.07,abs(n-threshold)))*step(.001,_Dissolve)*step(_Dissolve,.999);
   return smoothstep(threshold-.03,threshold+.03,n);
  }
  ENDHLSL

  // 1) 바깥 오라: 흐린 알파(밉)에서 실루엣 바깥만, 위로 흐르는 노이즈. 가산
  Pass
  {
   Name "HologramAura"
   Tags {"LightMode"="SRPDefaultUnlit"}
   Blend One One
   ZWrite Off
   ZTest LEqual
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment fragAura
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   half4 fragAura(Varyings i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    if(_AuraStrength<=0.001)discard;
    float2 uv=(i.uv-.5)*_AuraSpread+.5;
    float soft=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv,_AuraMip).a;
    float sharp=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).a;
    float t=_Time.y;
    float n=noise21(i.uv*float2(7,4)+float2(_Seed,-t*.45))*.7+noise21(i.uv*float2(15,9)+float2(0,-t*.9))*.3;
    float pulse=.85+.15*sin(t*1.3+_Seed)+_Speak*(.35+.35*sin(t*11));
    float edge;float mask=DissolveMask(i.uv,edge);
    float a=soft*(1-sharp)*(.45+n)*_AuraStrength*pulse*_Opacity*_Tint.a*lerp(mask,1,.3)*(1-_Dissolve)*BottomFade(i.uv);
    return half4(_AuraColor.rgb*a,0);
   }
   ENDHLSL
  }

  // 2) 캐릭터 본체: 가짜 입체 조명 + 안쪽 림 + 디졸브
  Pass
  {
   Name "HologramBody"
   Tags {"LightMode"="UniversalForward"}
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off
   ZTest LEqual
   Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment fragBody
   #pragma multi_compile_instancing
   #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
   half4 fragBody(Varyings i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float2 uv=FlutterUV(i.uv);
    half4 c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,uv);clip(c.a-.035);
    float edge;float mask=DissolveMask(i.uv,edge);
    // 흐린 알파의 기울기 = 실루엣이 둥글게 말려 들어가는 방향
    float d=_NormalSpread;
    float aL=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv-float2(d,0),_BlurMip).a;
    float aR=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv+float2(d,0),_BlurMip).a;
    float aD=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv-float2(0,d*.6),_BlurMip).a;
    float aU=SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_MainTex,uv+float2(0,d*.6),_BlurMip).a;
    float blur=(aL+aR+aD+aU)*.25;
    float3 n=normalize(float3((aL-aR)*_NormalStrength,(aD-aU)*_NormalStrength,1));
    float ndl=dot(n,normalize(i.lightQ));
    float lit=lerp(_Ambient,1.08,saturate(ndl*.5+.5));
    float3 col=c.rgb*_Tint.rgb*lit+_FillColor.rgb*saturate(-ndl)*.18;
    float rim=saturate((c.a-blur)*_RimWidth)*_RimStrength*(1+_Speak*(.6+.4*sin(_Time.y*13)));
    float band=smoothstep(.9,1,frac(i.world.y*.45-_Time.y*.22+_Seed*.1))*_BandStrength;
    float sl=.5+.5*sin(i.world.y*_ScanFreq-_Time.y*3);
    float scan=1-_ScanAlpha*.35*sl;
    col=col*scan+_RimColor.rgb*(rim+band)+_EdgeColor.rgb*edge;
    float flick=1-_Flicker*.45*step(.965,hash21(float2(floor(_Time.y*14),_Seed)));
    float cyan=smoothstep(.02,.14,min(c.g,c.b)-c.r);
    float glowAlpha=lerp(1,_GlowOpacity,cyan);
    return half4(col,saturate(c.a*_Opacity*_Tint.a*mask*glowAlpha*flick*(1-_ScanAlpha*sl)+rim*.15*c.a*mask)*BottomFade(i.uv));
   }
   ENDHLSL
  }
 }
 FallBack Off
}
