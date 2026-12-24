// Storm sea: Gerstner swell on the GPU, lit by the beam, lanterns and flares by hand.
Shader "Saltlight/Ocean"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Salt.hlsl"

            #define MAX_LANTERNS 14
            #define MAX_FLARES 4
            #define MAX_REEFS 24

            float4 _WaveA[4]; // dir.x, dir.z, k, amplitude
            float4 _WaveB[4]; // steepness, omega
            float _CrestMax, _RainAmount, _LampPower;
            float3 _Lamp;
            float4 _Beams[2]; // x, z, radius, intensity
            float4 _BeamColors[2];
            float4 _Lanterns[MAX_LANTERNS]; // x, z, intensity, radius
            float4 _Flares[MAX_FLARES]; // x, y, z, intensity
            float4 _Reefs[MAX_REEFS]; // x, z, radius
            int _ReefCount;
            float2 _Island;
            float3 _SkyLow, _SkyHigh, _SunDir, _SunColor, _Deep, _LanternColor, _FlareColor;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 sea : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float crest : TEXCOORD2;
            };

            Varyings Vert(float4 vertex : POSITION)
            {
                float3 p = ToSea(vertex.xyz);
                float camDist = distance(ToSea(_WorldSpaceCameraPos).xz, p.xz);
                float3 disp = 0.0;
                float3 n = float3(0, 1, 0);
                float crest = 0.0;
                for (int i = 0; i < 4; i++)
                {
                    float4 a = _WaveA[i];
                    float2 b = _WaveB[i].xy;
                    float wl = 6.2831853 / a.z;
                    float amp = a.w * _SaltStorm * (1.0 - smoothstep(wl * 14.0, wl * 26.0, camDist));
                    float ph = a.z * dot(a.xy, p.xz) - b.y * _SaltTime;
                    float s, c;
                    sincos(ph, s, c);
                    disp.xz += b.x * amp * a.xy * c;
                    disp.y += amp * s;
                    float slope = a.z * amp;
                    n.xz -= a.xy * slope * c;
                    n.y -= b.x * slope * s;
                    crest += b.x * slope * s;
                }
                Varyings o;
                o.sea = p + disp;
                o.normal = n;
                o.crest = crest / max(_SaltStorm, 0.01);
                o.pos = TransformWorldToHClip(FromSea(o.sea));
                return o;
            }

            float2 RainRipple(float2 p, float t)
            {
                float2 cell = floor(p);
                float ph = frac(t * 0.9 + Hash12(cell));
                float2 c = (float2(Hash12(cell + 11.7), Hash12(cell + 3.1)) - 0.5) * 0.5;
                float2 d = frac(p) - 0.5 - c;
                float r = length(d);
                float ring = sin((r - ph * 0.45) * 55.0) * (1.0 - smoothstep(0.0, 0.08, abs(r - ph * 0.45))) * (1.0 - ph);
                return r > 0.0001 ? d / r * ring : 0.0;
            }

            // lacy foam: dense against rock (near = 1), breaking into streaks further out
            float Lace(float near, float lace) { return near * smoothstep(0.62 - 0.42 * near, 0.78 - 0.42 * near, lace); }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 sea = i.sea;
                float3 toCam = ToSea(_WorldSpaceCameraPos) - sea;
                float dist = length(toCam);
                float3 V = toCam / dist;
                float3 N = normalize(i.normal);

                float close = 1.0 - smoothstep(25.0, 120.0, dist);
                float2 q = sea.xz * 0.5;
                float n1 = Noise2(q + _SaltTime * float2(0.31, 0.17));
                float n2 = Noise2(q * 2.3 - _SaltTime * float2(0.52, -0.37));
                float2 rr = RainRipple(sea.xz * 2.2, _SaltTime) * _RainAmount * (1.0 - smoothstep(20.0, 70.0, dist));
                N = normalize(N + float3((n1 - 0.5) * 0.45 + rr.x * 0.3, 0.0, (n2 - 0.5) * 0.45 + rr.y * 0.3) * close);

                float fres = 0.02 + 0.98 * SafePow(1.0 - saturate(dot(N, V)), 5.0);
                float3 R = reflect(-V, N);
                R.y = abs(R.y);
                float3 sky = lerp(_SkyLow, _SkyHigh, saturate(R.y * 1.8)) + _SaltFlash * float3(0.32, 0.36, 0.5);
                float sunR = max(dot(R, _SunDir), 0.0);
                sky += _SunColor * (SafePow(sunR, 220.0) * 8.0 + SafePow(sunR, 7.0) * 0.4) * _SaltDawn;

                float3 light = 0.0, spec = 0.0;
                float3 Ll = normalize(_Lamp - sea);
                float specLamp = SafePow(max(dot(N, normalize(Ll + V)), 0.0), 80.0);
                for (int b = 0; b < 2; b++)
                {
                    float4 beam = _Beams[b];
                    if (beam.w < 0.001) continue;
                    float bd = length(sea.xz - beam.xy) / beam.z;
                    float pool = (1.0 - smoothstep(0.6, 1.0, bd)) * beam.w;
                    float spill = exp(-bd * bd * 0.6) * beam.w * 0.22;
                    light += _BeamColors[b].rgb * (pool + spill);
                    spec += _BeamColors[b].rgb * specLamp * (pool * 3.5 + spill * 1.5);
                }
                // the lamp mirrored in the swell: a shimmering column of glints
                spec += _BeamColors[0].rgb * SafePow(max(dot(R, Ll), 0.0), 900.0) * 0.7 * _LampPower;
                // the lamp room's own glow on the swell around the rock
                float2 dl = sea.xz - _Lamp.xz;
                float halo = exp(-dot(dl, dl) / 380.0) * _LampPower;
                light += _BeamColors[0].rgb * halo * 0.22;
                spec += _BeamColors[0].rgb * specLamp * halo * 0.3;

                for (int l = 0; l < MAX_LANTERNS; l++)
                {
                    float4 lan = _Lanterns[l];
                    if (lan.z < 0.001) continue;
                    float2 d = sea.xz - lan.xy;
                    float k = exp(-dot(d, d) / (lan.w * lan.w));
                    light += _LanternColor * lan.z * k * 0.55;
                    float3 Lp = normalize(float3(lan.x, 1.2, lan.y) - sea);
                    spec += _LanternColor * lan.z * SafePow(max(dot(N, normalize(Lp + V)), 0.0), 60.0) * k * 2.0;
                }
                for (int f = 0; f < MAX_FLARES; f++)
                {
                    float4 fl = _Flares[f];
                    if (fl.w < 0.001) continue;
                    float3 d = fl.xyz - sea;
                    float att = fl.w / (1.0 + dot(d, d) * 0.018);
                    light += _FlareColor * att * 0.35;
                    spec += _FlareColor * att * SafePow(max(dot(N, normalize(normalize(d) + V)), 0.0), 50.0) * 2.5;
                }

                // crests catch more of the overcast, troughs fall into shadow: the swell reads at night
                float hgt = clamp(i.crest / _CrestMax, -1.0, 1.0);
                float3 water = _Deep * (0.45 + 0.35 * hgt + 0.9 * max(hgt, 0.0)) + light * float3(0.2, 0.16, 0.1) + _SaltFlash * float3(0.006, 0.012, 0.02);
                float3 col = lerp(water, sky, fres) + spec;

                float2 fp = sea.xz + _SaltTime * float2(0.35, -0.15);
                float lace = Noise2(fp * 1.7) * 0.6 + Noise2(fp * 4.3 + 7.1) * 0.4;
                float foam = smoothstep(0.55, 0.95, i.crest / _CrestMax) * smoothstep(0.45, 0.62, lace);
                foam += Lace(1.0 - smoothstep(-1.0, 3.2, (length(sea.xz / _Island) - 1.0) * 8.0), lace);
                for (int r = 0; r < MAX_REEFS; r++)
                {
                    if (r >= _ReefCount) break;
                    float4 reef = _Reefs[r];
                    foam += Lace(1.0 - smoothstep(-0.4, 1.9, length(sea.xz - reef.xy) - reef.z * 0.8), lace);
                }
                // foam keeps a little of the overcast even at night, so whitecaps and reef rings read
                float3 foamCol = float3(0.06, 0.07, 0.085) + light * 0.75 + _SaltFlash * 0.35 + _SaltDawn * float3(0.45, 0.36, 0.33);
                col = lerp(col, foamCol, saturate(foam) * 0.8);

                return half4(ApplyFog(col, dist), 1.0);
            }
            ENDHLSL
        }
    }
}
