// 그린 스크린 영상 → 알파 있는 텍스처 (HologramVideoSource가 새 프레임마다 Graphics.Blit으로 1회 실행)
// 결과 텍스처는 기존 OrpheusVR/Hologram Character·Shell 셰이더가 PNG 대신 그대로 사용 (가짜 노멀·림·오라·디졸브 유지)
// 키: 초록 우세도 d = g - max(r,b) 로 알파, 스필 억제: g를 max(r,b) 쪽으로 눌러 가장자리 초록 번짐 제거
// 두 영상(_MainTex, _BlendTex)을 _Blend로 섞어 동작 전환 (서기→걷기 등)을 부드럽게
Shader "Hidden/OrpheusVR/Hologram Chroma Key"
{
 Properties
 {
  _MainTex("Video A",2D)="black"{}
  _BlendTex("Video B",2D)="black"{}
  _Blend("Blend A→B",Range(0,1))=0
  _KeyLow("Key Low (green dominance)",Range(0,0.5))=0.07
  _KeyHigh("Key High",Range(0,0.6))=0.2
  _Spill("Spill Suppression",Range(0,1))=1
  _EdgeShrink("Edge Shrink (alpha gamma)",Range(0.5,3))=1.3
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
   TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
   TEXTURE2D(_BlendTex); SAMPLER(sampler_BlendTex);
   float _Blend,_KeyLow,_KeyHigh,_Spill,_EdgeShrink;
   struct A{float4 p:POSITION;float2 uv:TEXCOORD0;};
   struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
   V vert(A v){V o;o.p=TransformObjectToHClip(v.p.xyz);o.uv=v.uv;return o;}
   half4 Key(half3 c)
   {
    half m=max(c.r,c.b);
    half d=c.g-m;
    half a=1-smoothstep(_KeyLow,_KeyHigh,d);
    a=pow(saturate(a),_EdgeShrink);
    c.g=lerp(c.g,min(c.g,m+.02h),_Spill);
    return half4(c,a);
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
