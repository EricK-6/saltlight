#ifndef SALT_INCLUDED
#define SALT_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

// Set once per frame by SeaState.cs and shared by every shader in the game.
float _SaltTime;
float _SaltFlash;
float _SaltDawn;
float _SaltStorm;
float3 _SaltFogColor;
float _SaltFogDensity;

// The rules use north = -z; Unity's forward is +z. The sea is mirrored here and nowhere else in the shaders.
float3 ToSea(float3 p) { return float3(p.x, p.y, -p.z); }
float3 FromSea(float3 p) { return float3(p.x, p.y, -p.z); }

float Hash12(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float Hash13(float3 p3)
{
    p3 = frac(p3 * 0.1031);
    p3 += dot(p3, p3.zyx + 31.32);
    return frac((p3.x + p3.y) * p3.z);
}

float Noise2(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash12(i), Hash12(i + float2(1, 0)), u.x),
                lerp(Hash12(i + float2(0, 1)), Hash12(i + float2(1, 1)), u.x), u.y);
}

float Noise3(float3 p)
{
    float3 i = floor(p), f = frac(p);
    float3 u = f * f * (3.0 - 2.0 * f);
    float a = lerp(lerp(Hash13(i), Hash13(i + float3(1, 0, 0)), u.x), lerp(Hash13(i + float3(0, 1, 0)), Hash13(i + float3(1, 1, 0)), u.x), u.y);
    float b = lerp(lerp(Hash13(i + float3(0, 0, 1)), Hash13(i + float3(1, 0, 1)), u.x), lerp(Hash13(i + float3(0, 1, 1)), Hash13(i + float3(1, 1, 1)), u.x), u.y);
    return lerp(a, b, u.z);
}

float Fbm(float2 p)
{
    float s = 0.0, a = 0.5;
    for (int i = 0; i < 5; i++)
    {
        s += a * Noise2(p);
        p = p * 2.03 + float2(17.1, 9.2);
        a *= 0.5;
    }
    return s;
}

float FogClear(float dist) { return exp(-_SaltFogDensity * _SaltFogDensity * dist * dist); }
float3 ApplyFog(float3 col, float dist) { return lerp(_SaltFogColor, col, FogClear(dist)); }

// pow() of a value that may be exactly 0 is undefined on some GPUs
float SafePow(float x, float e) { return pow(max(x, 1e-6), e); }
#endif
