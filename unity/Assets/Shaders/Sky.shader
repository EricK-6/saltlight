// Storm sky dome with cloud, lightning glow and the dawn sun.
Shader "Saltlight/Sky"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Salt.hlsl"

            float3 _FlashDir, _Zenith, _CloudDark, _CloudLit, _SunDir, _SunColor;

            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.dir = ToSea(vertex.xyz);
                o.pos = TransformWorldToHClip(_WorldSpaceCameraPos + vertex.xyz);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float3 col = lerp(_SaltFogColor, _Zenith, smoothstep(0.0, 0.5, h));
                float2 cp = d.xz / (max(h, 0.0) + 0.09) * 0.75 + _SaltTime * float2(0.012, -0.03);
                float c = Fbm(cp);
                float c2 = Fbm(cp * 2.1 + float2(13.0, 7.0) - _SaltTime * 0.02);
                float cover = smoothstep(0.32, 0.72, c * 0.75 + c2 * 0.35) * (1.0 - 0.45 * _SaltDawn);
                float3 cloud = lerp(_CloudDark, _CloudLit, smoothstep(0.35, 0.85, c2) * 0.8 + 0.2 * c);
                float fl = _SaltFlash * (0.2 + 3.0 * SafePow(max(dot(d, _FlashDir), 0.0), 10.0));
                cloud += float3(0.55, 0.6, 0.8) * fl * (0.35 + cover * 0.65) * (0.6 + c2);
                float sd = max(dot(d, _SunDir), 0.0);
                col += _SunColor * (SafePow(sd, 900.0) * 40.0 + SafePow(sd, 24.0) * 1.2 + SafePow(sd, 4.0) * 0.35) * _SaltDawn;
                cloud += _SunColor * SafePow(sd, 6.0) * _SaltDawn * 1.4;
                col = lerp(col, cloud, cover * smoothstep(-0.02, 0.15, h) * 0.97);
                col += float3(0.35, 0.4, 0.55) * _SaltFlash * 0.08;
                col = lerp(col, _SaltFogColor, 1.0 - smoothstep(-0.01, 0.09, h));
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
