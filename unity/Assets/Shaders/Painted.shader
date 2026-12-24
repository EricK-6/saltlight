// Everything solid: rock, tower, ships, bone. Lit by the game's own lights with the same
// physically based terms as the original (Lambert + GGX, light over PI), so the two versions match.
Shader "Saltlight/Painted"
{
    Properties
    {
        _Tint ("Tint (linear)", Vector) = (1, 1, 1, 1)
        _Glow ("Emission (linear)", Vector) = (0, 0, 0, 0)
        _Roughness ("Roughness", Range(0.05, 1)) = 0.8
        _Opacity ("Opacity", Range(0, 1)) = 1
        [Toggle] _Unlit ("Unlit", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 0
        [Toggle] _ZWrite ("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], Zero One
            ZWrite [_ZWrite] Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Salt.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _Glow;
            float _Roughness, _Opacity, _Unlit, _Cull, _SrcBlend, _DstBlend, _ZWrite;
            CBUFFER_END

            #define POINTS 4
            float4 _KeyDir, _KeyColor, _BoltDir, _BoltColor, _HemiSky, _HemiGround;
            float4 _PointPos[POINTS]; // xyz, cutoff distance (0 = none)
            float4 _PointColor[POINTS]; // rgb, decay
            float4 _SpotPos;
            float4 _SpotDir[2]; // toward the lamp, cos(outer)
            float4 _SpotColor[2]; // rgb, cos(inner)

            struct Attributes { float3 pos : POSITION; float3 normal : NORMAL; float3 color : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 color : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.pos);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.color = v.color;
                o.pos = TransformWorldToHClip(o.world);
                return o;
            }

            struct Surface { float3 albedo, N, V; float alpha; };

            float3 Shine(Surface s, float3 L, float3 radiance)
            {
                float nl = saturate(dot(s.N, L));
                if (nl <= 0.0) return 0.0;
                float3 H = normalize(L + s.V);
                float nh = saturate(dot(s.N, H)), nv = saturate(dot(s.N, s.V)), vh = saturate(dot(s.V, H));
                float a2 = s.alpha * s.alpha;
                float d = nh * nh * (a2 - 1.0) + 1.0;
                float D = a2 / (PI * d * d);
                float vis = 0.5 / max(nl * sqrt(a2 + (1.0 - a2) * nv * nv) + nv * sqrt(a2 + (1.0 - a2) * nl * nl), 1e-6);
                float F = 0.04 + 0.96 * exp2((-5.55473 * vh - 6.98316) * vh);
                return radiance * nl * (s.albedo / PI + F * vis * D);
            }

            float Falloff(float d, float cutoff, float decay)
            {
                float k = 1.0 / max(pow(d, decay), 0.01);
                if (cutoff <= 0.0) return k;
                float r = d / cutoff;
                float window = saturate(1.0 - r * r * r * r);
                return k * window * window;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 albedo = i.color * _Tint.rgb;
                float depth = -TransformWorldToView(i.world).z;
                if (_Unlit > 0.5) return half4(ApplyFog(albedo, depth), _Opacity);

                Surface s;
                s.albedo = albedo;
                s.N = normalize(i.normal) * (front || _Cull > 0.5 ? 1.0 : -1.0);
                s.V = normalize(_WorldSpaceCameraPos - i.world);
                s.alpha = _Roughness * _Roughness;

                float3 col = lerp(_HemiGround.rgb, _HemiSky.rgb, s.N.y * 0.5 + 0.5) * albedo / PI;
                col += Shine(s, _KeyDir.xyz, _KeyColor.rgb);
                col += Shine(s, _BoltDir.xyz, _BoltColor.rgb);
                for (int p = 0; p < POINTS; p++)
                {
                    float3 d = _PointPos[p].xyz - i.world;
                    float len = max(length(d), 1e-4);
                    col += Shine(s, d / len, _PointColor[p].rgb * Falloff(len, _PointPos[p].w, _PointColor[p].w));
                }
                float3 toLamp = normalize(_SpotPos.xyz - i.world);
                for (int b = 0; b < 2; b++)
                {
                    float cone = smoothstep(_SpotDir[b].w, _SpotColor[b].w, dot(toLamp, _SpotDir[b].xyz));
                    col += Shine(s, toLamp, _SpotColor[b].rgb * cone);
                }
                return half4(ApplyFog(col + _Glow.rgb, depth), _Opacity);
            }
            ENDHLSL
        }
    }
}
