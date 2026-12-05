// Soft glow around a light bulb, as if the light is lighting up the fog around it.
// Put it on a Quad: it always faces the camera, is additive, and fades out with distance
// (slower than the fog, so lamps are still seen through it).
Shader "DeadDrop/LampHalo"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.75, 0.45, 1)
        _Intensity ("Intensity", Float) = 1
        _Size ("Size (m)", Float) = 3
        _FogKeep ("How much it ignores fog (0..1)", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+5" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                float _Size;
                half _FogKeep;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; float near : TEXCOORD2; };
            V vert(A i)
            {
                V o;
                float3 center = TransformObjectToWorld(float3(0, 0, 0));
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float2 c = i.uv - 0.5;
                float3 toCam = GetCameraPositionWS() - center;
                float dist = length(toCam);
                // pulled a bit towards the camera so it doesn't cut into the lamp head
                float3 w = center + normalize(toCam) * min(0.6, dist * 0.5) + (right * c.x + up * c.y) * _Size;
                o.pos = TransformWorldToHClip(w);
                o.uv = c * 2;
                o.fog = ComputeFogFactor(o.pos.z);
                // fade out when the camera is right inside it
                o.near = saturate((dist - 0.8) / 2.0);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half r = saturate(1 - length(i.uv));
                half glow = r * r * (0.35 + 0.65 * r * r);
                half vis = ComputeFogIntensity(i.fog);
                vis = lerp(vis, sqrt(sqrt(vis)), _FogKeep);
                return _Color * (_Intensity * glow * saturate(vis) * i.near);
            }
            ENDHLSL
        }
    }
}
