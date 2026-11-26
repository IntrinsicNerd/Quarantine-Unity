// Step 10b "Enhanced" lighting shared by District.shader and Vehicle.shader. Only compiled into the QUARANTINE_ENHANCED variants,
// so the Original variants stay the exact pre-10b code. Globals are set by Runtime/Enhanced/Lighting.cs (no game data here).
#ifndef QUARANTINE_ENHANCED_LIGHTING_INCLUDED
#define QUARANTINE_ENHANCED_LIGHTING_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

float4 _QAmbient;          // rgb ambient (time of day)
float4 _QMaterial;         // x emissive intensity (0 = off), y normal strength (0 = off), z smoothness default, w smoothness floors (both 0 = roughness off)
float4 _QWet;              // x wetness 0..1 (rain): darker albedo, glossier up-facing surfaces
float4 _QEnhFogColor;      // rgb
float4 _QEnhFogParams;     // x density (1/m), y height falloff (1/m), z base height (m), w on (0/1)

// Lambert (or half-Lambert for camera-facing sprites) + Blinn-Phong from the main light and every additional light (Forward+
// clusters when enabled, else the per-object list). albedo already carries the baked per-face shade.
half3 QuarantineLit(half3 albedo, float3 ws, float3 N, float4 positionCS, half smoothness, bool sprite)
{
    float3 V = normalize(GetWorldSpaceViewDir(ws));
    half wet = _QWet.x * saturate(N.y * 2 - 1); // only up-facing surfaces get wet
    albedo *= lerp(1, 0.75, wet);
    smoothness = lerp(smoothness, 0.85, wet);
    half specPow = exp2(10 * smoothness + 1);

    half3 diffuse = _QAmbient.rgb;
    half3 spec = 0;

    Light main = GetMainLight(TransformWorldToShadowCoord(ws));
    half ndl = dot(N, main.direction);
    ndl = sprite ? saturate(ndl * 0.5 + 0.5) : saturate(ndl);
    half atten = main.shadowAttenuation * main.distanceAttenuation;
    diffuse += main.color * (ndl * atten);
    spec += main.color * (pow(saturate(dot(N, normalize(main.direction + V))), specPow) * smoothness * ndl * atten);

#if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = ws;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light l = GetAdditionalLight(lightIndex, ws, half4(1, 1, 1, 1));
        half nl = dot(N, l.direction);
        nl = sprite ? saturate(nl * 0.5 + 0.5) : saturate(nl);
        // Cap 1/d² at ~1.4 m: street lights sit inside their own lamp sprite, which otherwise burns to white.
        half a = min(l.distanceAttenuation, 0.5h) * l.shadowAttenuation;
        diffuse += l.color * (nl * a);
        spec += l.color * (pow(saturate(dot(N, normalize(l.direction + V))), specPow) * smoothness * nl * a);
    LIGHT_LOOP_END
#endif
    return albedo * diffuse + spec;
}

// Exponential distance fog thinned with height above the street (separate from the Original QUARANTINE_FOG).
half3 QuarantineEnhancedFog(half3 rgb, float3 ws, float viewDepth)
{
    float h = max(0, ws.y - _QEnhFogParams.z);
    float f = 1 - exp(-_QEnhFogParams.x * viewDepth * exp(-_QEnhFogParams.y * h));
    return lerp(rgb, _QEnhFogColor.rgb, saturate(f) * _QEnhFogParams.w);
}

// Camera-facing horizontal normal for billboard sprites.
float3 QuarantineSpriteNormal(float3 ws)
{
    float3 n = GetCameraPositionWS() - ws;
    n.y = 0;
    return dot(n, n) > 1e-6 ? normalize(n) : float3(0, 0, 1);
}

#endif
