// One soft puff of mist (for the drifting ground mist particles). Round, soft-edged, faint.
// It catches light from the nearest lamps, headlights and flashlights (GroundMist feeds them in
// every frame), so their beams show up in the mist.
// Fades out where it cuts into the ground/walls and when the camera walks through it.
Shader "DeadDrop/MistPuff"
{
    Properties
    {
        _Color ("Color", Color) = (0.6, 0.65, 0.75, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.12
        _LightGain ("How much lamps light it up", Float) = 0.06
        _SoftDistance ("Soft fade near surfaces (m)", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Opacity;
                half _LightGain;
                float _SoftDistance;
            CBUFFER_END

            #define MIST_LIGHTS 12
            // xyz position, w range
            float4 _MistLightPos[MIST_LIGHTS];
            // rgb color * intensity
            float4 _MistLightColor[MIST_LIGHTS];
            // xyz spot direction, w cos(outer half angle) (-2 for point lights)
            float4 _MistLightDir[MIST_LIGHTS];
            float _MistLightCount;
            float3 _MistAmbient;

            struct A { float4 pos : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct V
            {
                float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0;
                float fog : TEXCOORD1; float4 screen : TEXCOORD2; float eye : TEXCOORD3; float3 world : TEXCOORD4;
            };
            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.color = i.color;
                o.uv = i.uv * 2 - 1;
                o.fog = ComputeFogFactor(o.pos.z);
                o.screen = ComputeScreenPos(o.pos);
                o.eye = -TransformWorldToView(w).z;
                o.world = w;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half r = saturate(1 - length(i.uv));
                half a = r * r * (3 - 2 * r);
                float2 suv = i.screen.xy / i.screen.w;
                // soft where it cuts into the ground / walls
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                a *= saturate((sceneEye - i.eye) / _SoftDistance);
                // gone when you walk through it
                a *= saturate((i.eye - 2.0) / 7.0);

                float3 extra = 0;
                int count = (int)_MistLightCount;
                for (int k = 0; k < MIST_LIGHTS; k++)
                {
                    if (k >= count) break;
                    float3 d = i.world - _MistLightPos[k].xyz;
                    float dist2 = dot(d, d);
                    float range = _MistLightPos[k].w;
                    float fade = saturate(1 - dist2 / (range * range));
                    float atten = fade * fade / (1 + dist2);
                    float cosA = dot(d * rsqrt(max(dist2, 1e-4)), _MistLightDir[k].xyz);
                    float cone = _MistLightDir[k].w < -1 ? 1 : smoothstep(_MistLightDir[k].w, _MistLightDir[k].w + 0.12, cosA);
                    extra += _MistLightColor[k].rgb * (atten * cone);
                }
                extra = min(extra * _LightGain, 20);
                extra = extra / (1 + extra);   // soft cap so it never blows out
                half3 col = _Color.rgb * i.color.rgb * _MistAmbient + extra;
                col = MixFog(col, i.fog);
                return half4(col, a * _Opacity * i.color.a * (1 + max(extra.r, max(extra.g, extra.b)) * 2));
            }
            ENDHLSL
        }
    }
}
