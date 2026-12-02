// Simple stylised dawn sky: colour bands from the horizon up, a sun disk with a glow,
// and a warmer horizon on the sun's side. The sun direction comes from SunSkyLink
// (it copies the scene's sun light into _SunDir).
Shader "DeadDrop/Dawn Skybox"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.10, 0.14, 0.32, 1)
        _MidColor ("Middle", Color) = (0.42, 0.33, 0.52, 1)
        _HorizonColor ("Horizon", Color) = (0.98, 0.55, 0.32, 1)
        _GroundColor ("Below horizon", Color) = (0.16, 0.12, 0.13, 1)
        _MidHeight ("Middle band height", Range(0.02, 0.8)) = 0.22
        _HorizonSharpness ("Horizon sharpness", Range(1, 20)) = 6
        _SunColor ("Sun", Color) = (1.0, 0.82, 0.55, 1)
        _SunSize ("Sun size", Range(0.001, 0.2)) = 0.035
        _SunGlow ("Sun glow", Range(0, 4)) = 1.4
        _SunGlowColor ("Sun glow colour", Color) = (1.0, 0.5, 0.25, 1)
        _SunSideWarmth ("Warmth on the sun side", Range(0, 2)) = 0.8
        _SunDir ("Sun direction (to the sun)", Vector) = (0.3, 0.1, 0.95, 0)
        _Exposure ("Exposure", Range(0, 3)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _TopColor, _MidColor, _HorizonColor, _GroundColor, _SunColor, _SunGlowColor, _SunDir;
            float _MidHeight, _HorizonSharpness, _SunSize, _SunGlow, _SunSideWarmth, _Exposure;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (float4 v : POSITION)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v);
                o.dir = v.xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 s = normalize(_SunDir.xyz);
                float h = d.y;

                // bands: horizon -> middle -> top
                float up = saturate(h);
                float3 col = lerp(_HorizonColor.rgb, _MidColor.rgb, saturate(pow(up / _MidHeight, 0.7)));
                col = lerp(col, _TopColor.rgb, saturate((up - _MidHeight) / (1 - _MidHeight)));

                // warmer, brighter horizon on the sun's side
                float facing = saturate(dot(normalize(float3(d.x, 0, d.z)), normalize(float3(s.x, 0, s.z))));
                float nearHorizon = exp(-up * _HorizonSharpness);
                col += _SunGlowColor.rgb * pow(facing, 3) * nearHorizon * _SunSideWarmth;

                // below the horizon fades to the ground colour
                col = lerp(col, _GroundColor.rgb, saturate(-h * 8));

                // sun glow + disk
                float sd = dot(d, s);
                float ang = acos(clamp(sd, -1, 1));
                col += _SunGlowColor.rgb * _SunGlow * exp(-ang * 9) * 0.6;
                col += _SunGlowColor.rgb * _SunGlow * exp(-ang * 30) * 0.8;
                float disk = 1 - smoothstep(_SunSize * 0.85, _SunSize, ang);
                disk *= saturate(h * 60 + 0.5);     // the horizon cuts the disk
                col = lerp(col, _SunColor.rgb * 3, disk);

                return float4(col * _Exposure, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
