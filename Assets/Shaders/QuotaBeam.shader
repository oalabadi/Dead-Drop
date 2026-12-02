// Tall glowing beam: additive, no fog (seen from far away), fades out towards the top.
Shader "DeadDrop/QuotaBeam"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.6, 0.15, 1)
        _Intensity ("Intensity", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 view : TEXCOORD2; };
            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.uv = i.uv;
                o.n = TransformObjectToWorldNormal(i.n);
                o.view = GetWorldSpaceViewDir(w);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                // brighter in the middle of the beam, soft at its edges
                half rim = saturate(abs(dot(normalize(i.n), normalize(i.view))));
                half fade = saturate(1 - i.uv.y) * saturate(i.uv.y * 20);
                half pulse = 0.85 + 0.15 * sin(_Time.y * 2.5);
                return _Color * (_Intensity * rim * rim * fade * pulse);
            }
            ENDHLSL
        }
    }
}
