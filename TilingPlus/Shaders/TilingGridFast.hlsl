#define D2D_INPUT_COUNT 1
#define D2D_INPUT0_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#define D2D_ENTRY main

#include "d2d1effecthelpers.hlsli"

cbuffer Constants : register(b0)
{
    float2 u_SourceOrigin;
    float2 u_SourceSize;
    float2 u_GridCount;
    float2 u_GridPitch;
    float2 u_OriginOffset;
    float  u_BaseScale;
    float  u_StaggerOffset;
    float  u_GridPattern;
    float  u_StepScale;
    float  u_StepRotRad;
    float  u_StepOpacity;
    float  u_WaveAmplitude;
    float  u_WaveFrequency;
    float  u_WavePhaseRad;
    float  u_StepHueShift;
    float  u_RandomSeed;
    float  u_JitterRotRad;
    float  u_JitterScale;
    float  u_JitterOpacity;
    float  u_RandomFlipX;
    float  u_SearchRadius;
    float2 u_Padding;
};

static const float TAU = 6.28318530718f;

float Hash01(float seed, float index, float channel)
{
    uint s = (uint)(int)round(seed);
    uint i = (uint)(int)round(index);
    uint c = (uint)(int)round(channel);
    uint h = s * 747796405u ^ i * 2891336453u ^ c * 277803737u;
    h = (h ^ (h >> 16)) * 0x85ebca6bu;
    h = (h ^ (h >> 13)) * 0xc2b2ae35u;
    h ^= h >> 16;
    return (float)(h >> 8) * (1.0f / 16777216.0f);
}

float3 RotateHue(float3 rgb, float hueTurns)
{
    float a = hueTurns * TAU;
    float c = cos(a);
    float s = sin(a);
    float3 k = float3(0.57735027f, 0.57735027f, 0.57735027f);
    return rgb * c + cross(k, rgb) * s + k * dot(k, rgb) * (1.0f - c);
}

D2D_PS_ENTRY(main)
{
    float2 scenePos = D2DGetScenePosition().xy;

    int nx = (int)max(1.0f, u_GridCount.x);
    int ny = (int)max(1.0f, u_GridCount.y);
    int total = nx * ny;

    float px = abs(u_GridPitch.x) > 0.001f ? u_GridPitch.x : 1.0f;
    float py = abs(u_GridPitch.y) > 0.001f ? u_GridPitch.y : 1.0f;

    int centerIx = (int)round(scenePos.x / px + u_OriginOffset.x);
    int centerIy = (int)round(scenePos.y / py + u_OriginOffset.y);
    int radius = (int)clamp(u_SearchRadius, 1.0f, 2.0f);
    int pattern = (int)round(u_GridPattern);

    float4 accum = float4(0.0f, 0.0f, 0.0f, 0.0f);

    [unroll]
    for (int dy = -2; dy <= 2; dy++)
    {
        [unroll]
        for (int dx = -2; dx <= 2; dx++)
        {
            int ix = centerIx + dx;
            int iy = centerIy + dy;

            bool inBounds = abs(dx) <= radius && abs(dy) <= radius
                && ix >= 0 && ix < nx && iy >= 0 && iy < ny;
            bool skip = pattern == 3 && (((ix + iy) & 1) == 1);

            int idx = max(0, iy * nx + ix);
            float fIdx = (float)idx;
            float tNorm = total > 1 ? fIdx / (float)(total - 1) : 0.0f;

            float cellX = ((float)ix - u_OriginOffset.x) * u_GridPitch.x;
            float cellY = ((float)iy - u_OriginOffset.y) * u_GridPitch.y;

            if (pattern == 1 && ((iy & 1) == 1))
                cellX += u_GridPitch.x * (0.5f + u_StaggerOffset);
            else if (pattern == 2 && ((ix & 1) == 1))
                cellY += u_GridPitch.y * (0.5f + u_StaggerOffset);
            else if (pattern == 0 && abs(u_StaggerOffset) > 0.0001f && ((iy & 1) == 1))
                cellX += u_GridPitch.x * u_StaggerOffset;

            if (abs(u_WaveAmplitude) > 0.0001f)
                cellY += sin(tNorm * u_WaveFrequency * TAU + u_WavePhaseRad) * u_WaveAmplitude;

            float rRot = Hash01(u_RandomSeed, fIdx, 1.0f) * 2.0f - 1.0f;
            float rScale = Hash01(u_RandomSeed, fIdx, 2.0f) * 2.0f - 1.0f;
            float rOpa = Hash01(u_RandomSeed, fIdx, 3.0f);
            float rFlip = Hash01(u_RandomSeed, fIdx, 4.0f);

            float scale = u_BaseScale * (1.0f + u_StepScale * fIdx) * (1.0f + rScale * u_JitterScale);
            float opacity = clamp((1.0f + u_StepOpacity * fIdx) * (1.0f - rOpa * u_JitterOpacity), 0.0f, 1.0f);
            bool valid = inBounds && !skip && scale > 0.0005f && opacity > 0.0005f;

            float safeScale = max(scale, 0.0005f);
            float rotRad = u_StepRotRad * fIdx + rRot * u_JitterRotRad;
            float2 delta = scenePos - float2(cellX, cellY);

            float c = cos(-rotRad);
            float s = sin(-rotRad);
            float2 localPos = float2(delta.x * c - delta.y * s, delta.x * s + delta.y * c);
            float flipSign = (u_RandomFlipX > 0.5f && rFlip >= 0.5f) ? -1.0f : 1.0f;
            localPos.x /= safeScale * flipSign;
            localPos.y /= safeScale;

            float2 uv = (localPos - u_SourceOrigin) / max(u_SourceSize, float2(1.0f, 1.0f));
            bool inUv = valid && uv.x >= 0.0f && uv.x <= 1.0f && uv.y >= 0.0f && uv.y <= 1.0f;

            float4 col = inUv ? D2DSampleInput(0, saturate(uv)) : float4(0.0f, 0.0f, 0.0f, 0.0f);

            if (inUv && col.a > 0.0001f && abs(u_StepHueShift) > 0.0001f)
            {
                float3 unpremul = col.rgb / max(col.a, 0.0001f);
                col.rgb = saturate(RotateHue(unpremul, frac(u_StepHueShift * fIdx))) * col.a;
            }

            col *= opacity;
            accum = col + accum * (1.0f - col.a);
        }
    }

    return accum;
}
