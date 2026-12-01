// 그린 스크린 영상 → 알파 있는 텍스처 (HologramVideoSource가 새 프레임마다 Graphics.Blit으로 1회 실행)
// 결과 텍스처는 기존 OrpheusVR/Hologram Character·Shell 셰이더가 PNG 대신 그대로 사용 (가짜 노멀·림·오라·디졸브 유지)
// 키: 초록 우세도 d = g - max(r,b) 로 알파 (배경과 섞인 가장자리는 반투명으로 남김)
// 언믹스: 가장자리 색에서 배경 초록(_KeyColor)을 빼내 원래 색 복원 → 연한 초록 테두리 없음
// 스필 억제: 초록이 우세한 픽셀은 g를 (r+b)/2로, 그 외는 max(r,b)로 눌러 남은 초록기 제거. 마젠타 과보정 방지
// 두 영상(_MainTex, _BlendTex)을 _Blend로 섞어 동작 전환 (서기→걷기 등)을 부드럽게
Shader "Hidden/OrpheusVR/Hologram Chroma Key"
{
 Properties
 {
  _MainTex("Video A",2D)="black"{}
  _BlendTex("Video B",2D)="black"{}
  _Blend("Blend A→B",Range(0,1))=0
  _KeyColor("Background Green",Color)=(0.39,0.86,0.43,1)
  _KeyLow("Key Low (green dominance)",Range(-0.1,0.5))=0.01
  _KeyHigh("Key High",Range(0,0.6))=0.32
  _Spill("Spill Suppression",Range(0,1))=1
  _EdgeShrink("Edge Shrink (alpha gamma)",Range(0.5,3))=1.5
  [MaterialToggle] _LinearIO("sRGB RenderTexture (script, Linear 색공간)",Float)=1
 }
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline"}
  ZTest Always ZWrite Off Cull Off Blend Off
  Pass
  {
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   TEXTURE2D(_BlendTex); SAMPLER(sampler_BlendTex);
   float4 _KeyColor;
   float _Blend,_KeyLow,_KeyHigh,_Spill,_EdgeShrink,_LinearIO;
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   V vert(A v){V o;o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
   // 임계값은 영상 원본(감마) 값 기준. Linear 색공간의 sRGB RT는 샘플이 선형이라 감마로 바꿔 키잉 후 되돌림
   half4 Key(half3 c)
   {
    half3 key=_KeyColor.rgb;
    if(_LinearIO>.5){c=LinearToSRGB(c);key=LinearToSRGB(key);}
    half d=c.g-max(c.r,c.b);
    half a=1-saturate((d-_KeyLow)/max(_KeyHigh-_KeyLow,1e-3h));
    a=pow(a,_EdgeShrink);
    // 언믹스: c = a*fg + (1-a)*key → fg
    half3 fg=saturate((c-(1-a)*key)/max(a,.004h));
    half capG=d>-.02h?min(fg.g,(fg.r+fg.b)*.5h+.025h):min(fg.g,max(fg.r,fg.b)+.02h);
    capG=max(capG,min(fg.r,fg.b));
    fg.g=lerp(fg.g,capG,_Spill);
    if(_LinearIO>.5)fg=SRGBToLinear(fg);
    return half4(fg,a);
   }
   half4 frag(V i):SV_Target
   {
    half4 a=Key(SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb);
    if(_Blend<=0.001)return a;
    half4 b=Key(SAMPLE_TEXTURE2D(_BlendTex,sampler_BlendTex,i.uv).rgb);
    // 알파 가중 섞기: 투명한 쪽 색이 번지지 않게
    half4 o;o.a=lerp(a.a,b.a,_Blend);
    o.rgb=(a.rgb*a.a*(1-_Blend)+b.rgb*b.a*_Blend)/max(o.a,1e-3h);
    return o;
   }
   ENDHLSL
  }
 }
 FallBack Off
}
