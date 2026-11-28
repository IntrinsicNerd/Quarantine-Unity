// Directional billboard sprites (traffic, pedestrians). Unlit in Original; lit in Enhanced (step 10b, EnhancedLighting.hlsl); alpha-clipped, point-sampled from a Texture2DArray
// built at runtime (no game data in this file). Per renderer (MaterialPropertyBlock, see DirectionalBillboard):
//   _MainArr = the bank, _Layer = array layer, _Flip = 1 mirrors U, _Size = quad size in metres (x, y).
// The mesh is a bottom-centred unit quad; it turns to the camera around the vertical axis like the District billboards.
Shader "Quarantine/Vehicle"
{
    Properties
    {
        _MainArr ("Texture array", 2DArray) = "" {}
        _Layer ("Layer", Float) = 0
        _Flip ("Flip X", Float) = 0
        _Size ("Size (m)", Vector) = (4, 2, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            AlphaToMask [_QuarantineAlphaToMask]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma multi_compile _ QUARANTINE_FOG
            #pragma multi_compile _ QUARANTINE_DEPTHSHADE
            #pragma multi_compile _ QUARANTINE_ENHANCED
            // Lighting keywords: only read by the QUARANTINE_ENHANCED code (step 10b; sprites take no shadows, just light).
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if QUARANTINE_ENHANCED
            #include "EnhancedLighting.hlsl"
            #endif

            TEXTURE2D_ARRAY(_MainArr);
            SAMPLER(sampler_MainArr);
            float _QuarantineAlphaToMask; // see District.shader: smooth cut-out edges under MSAA
            SamplerState q_linear_clamp_sampler;
            CBUFFER_START(UnityPerMaterial)
                float4 _MainArr_ST;
                float _Layer;
                float _Flip;
                float4 _Size;
            CBUFFER_END
            float4 _QuarantineFogColor;
            float4 _QuarantineFogParams;
            float4 _QuarantineShadeColor;   // step 20 depth shading, as District.shader
            float _QuarantineShadeBands[64];
            float _QuarantineShadeScale;    // bands per metre: 64/110 = DOS (band 63 at 108 m), smaller reaches further

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float viewDepth : TEXCOORD1;
            #if QUARANTINE_ENHANCED
                float3 positionWS : TEXCOORD2;
            #endif
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 pivot = TransformObjectToWorld(float3(0, 0, 0));
                float2 r = UNITY_MATRIX_V[0].xz;
                r = dot(r, r) > 1e-8 ? normalize(r) : float2(1, 0);
                float3 ws = pivot + float3(r.x, 0, r.y) * (i.positionOS.x * _Size.x) + float3(0, i.positionOS.y * _Size.y, 0);
                o.positionCS = TransformWorldToHClip(ws);
                o.viewDepth = -TransformWorldToView(ws).z;
                o.uv = float2(_Flip > 0.5 ? 1 - i.uv.x : i.uv.x, i.uv.y);
            #if QUARANTINE_ENHANCED
                o.positionWS = ws;
            #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D_ARRAY(_MainArr, sampler_MainArr, i.uv, _Layer);
                clip(c.a - 0.5);
                half cover = 1;
                if (_QuarantineAlphaToMask > 0.5)
                {
                    half a = SAMPLE_TEXTURE2D_ARRAY(_MainArr, q_linear_clamp_sampler, i.uv, _Layer).a;
                    cover = saturate((a - 0.5) / max(fwidth(a), 1e-4));
                }
                half3 rgb = c.rgb;
            #if QUARANTINE_ENHANCED
                // Painted sprites: half-Lambert towards the camera, a little self-light so cars don't vanish at night.
                rgb = QuarantineLit(rgb, i.positionWS, QuarantineSpriteNormal(i.positionWS), i.positionCS, 0, true) + rgb * 0.08;
                rgb = QuarantineEnhancedFog(rgb, i.positionWS, i.viewDepth);
            #endif
            #if defined(QUARANTINE_DEPTHSHADE) && !defined(QUARANTINE_ENHANCED)
                rgb = lerp(rgb, _QuarantineShadeColor.rgb, _QuarantineShadeBands[min(63, (int)(i.viewDepth * _QuarantineShadeScale))]);
            #endif
            #if QUARANTINE_FOG
                rgb = lerp(rgb, _QuarantineFogColor.rgb, saturate((i.viewDepth - _QuarantineFogParams.x) / max(1e-3, _QuarantineFogParams.y - _QuarantineFogParams.x)));
            #endif
                return half4(rgb, cover); // alpha only drives AlphaToMask; the pass doesn't blend
            }
            ENDHLSL
        }
    }
}
