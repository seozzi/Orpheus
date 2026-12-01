// 창밖 풍경: 등장방형(equirect) 파노라마 JPG를 방 바깥의 큰 구 안쪽에 그림. 조명 계산 없음(Quest 저비용).
Shader "OrpheusVR/Ending Window View"
{
    Properties
    {
        _MainTex ("Panorama (equirect)", 2D) = "white" {}
        _Exposure ("Exposure", Float) = 1.25
        _Tint ("Tint", Color) = (1,0.97,0.92,1)
        _Rotation ("Yaw (deg)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST, _Tint; float _Exposure, _Rotation;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 dir:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert (Attributes v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }
            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float u = atan2(d.x, d.z) / (2.0 * PI) + 0.5 + _Rotation / 360.0;
                float v = asin(clamp(d.y, -1, 1)) / PI + 0.5;
                half3 c = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, float2(u, v), 0).rgb;
                return half4(c * _Tint.rgb * _Exposure, 1);
            }
            ENDHLSL
        }
    }
}
