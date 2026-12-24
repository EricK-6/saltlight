// The film look: threshold, five-level gaussian bloom, ACES tone map, then a grade
// (vignette, grain, hurt pulse, slight aberration) applied in display space.
Shader "Hidden/Saltlight/Post"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

    TEXTURE2D(_Source);
    TEXTURE2D(_Bloom0);
    TEXTURE2D(_Bloom1);
    TEXTURE2D(_Bloom2);
    TEXTURE2D(_Bloom3);
    TEXTURE2D(_Bloom4);
    SAMPLER(sampler_LinearClamp);

    struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o;
        o.pos = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }

    float3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Source, sampler_LinearClamp, uv, 0).rgb; }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "Bright"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float3 c = clamp(Tap(i.uv), 0.0, 65504.0);
                return half4(c * smoothstep(0.92, 0.93, dot(c, float3(0.2126, 0.7152, 0.0722))), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 _Blur; // texel step, kernel radius
            half4 Frag(Varyings i) : SV_Target
            {
                int radius = (int)_Blur.z;
                float sigma = _Blur.z / 3.0;
                float3 sum = Tap(i.uv) * (0.39894 / sigma);
                for (int k = 1; k < 22; k++)
                {
                    if (k >= radius) break;
                    float w = 0.39894 * exp(-0.5 * k * k / (sigma * sigma)) / sigma;
                    sum += (Tap(i.uv + _Blur.xy * k) + Tap(i.uv - _Blur.xy * k)) * w;
                }
                return half4(sum, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Grade"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float _BloomStrength, _Hurt, _Grain, _GradeTime;

            float3 Aces(float3 c)
            {
                const float3x3 inMat = { 0.59719, 0.35458, 0.04823, 0.07600, 0.90834, 0.01566, 0.02840, 0.13383, 0.83777 };
                const float3x3 outMat = { 1.60475, -0.53108, -0.07367, -0.10208, 1.10813, -0.00605, -0.00327, -0.07276, 1.07602 };
                float3 v = mul(inMat, c * (1.05 / 0.6));
                v = (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.4329510) + 0.238081);
                return saturate(mul(outMat, v));
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            #define BLOOM(t, uv) SAMPLE_TEXTURE2D_LOD(t, sampler_LinearClamp, uv, 0).rgb

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                float2 c = uv - 0.5;
                float2 off = c * dot(c, c) * 0.012;
                // weights are mix(f, 1.2 - f, 0.6) for f = 1, 0.8, 0.6, 0.4, 0.2: a wide, soft glow
                float3 bloom = (BLOOM(_Bloom0, uv) * 0.52 + BLOOM(_Bloom1, uv) * 0.56 + BLOOM(_Bloom2, uv) * 0.6 + BLOOM(_Bloom3, uv) * 0.64 + BLOOM(_Bloom4, uv) * 0.68) * 3.0 * _BloomStrength; // three.js triples its bloom too
                float3 col = float3(
                    LinearToSRGB(Aces(Tap(uv + off) + bloom)).r,
                    LinearToSRGB(Aces(Tap(uv) + bloom)).g,
                    LinearToSRGB(Aces(Tap(uv - off) + bloom)).b);
                float vig = 1.0 - smoothstep(0.2, 0.95, length(c * float2(1.0, 0.85)));
                col *= lerp(0.5, 1.0, vig);
                col = lerp(col, col * float3(1.5, 0.35, 0.28) + float3(0.05, 0.0, 0.0), _Hurt * (1.0 - vig) * 1.3);
                col += (Hash(uv * float2(1931.0, 1173.0) + frac(_GradeTime * 7.31) * 113.0) - 0.5) * _Grain;
                return half4(SRGBToLinear(saturate(col)), 1.0);
            }
            ENDHLSL
        }
    }
}
