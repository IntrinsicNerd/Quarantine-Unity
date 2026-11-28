// District surfaces and billboards. Samples one Texture2DArray by a per-vertex layer (no game data in this file).
// Vertex streams written by Quarantine.DistrictBuilder:
//   uv0 = image-space UV (0,0 = top-left texel, v down, 1 = one image; repeats)
//   uv1 = (layer, shade, alphaClip 0/1, billboard side offset in metres)
//   uv2 = (u scale, v scale) of the frame inside its padded layer (billboards only)
// Original (no QUARANTINE_ENHANCED): unlit, exactly the pre-10b code; mirrors src/Quarantine.Explorer/WorldRenderer.cs (shade,
// alpha test at 0.5, billboards pushed along camera right).
// Enhanced (step 10b): lit by URP's main + additional lights (Forward+ clusters) with shadows, plus _FxArr, a derived array with
// the same layers (built in memory by Runtime/Enhanced/MaterialsFx.cs): rg = luminance Sobel gradient, b = emissive mask.
Shader "Quarantine/District"
{
    Properties
    {
        _MainArr ("Texture array", 2DArray) = "" {}
        _FxArr ("Enhanced maps (rg normal gradient, b emissive)", 2DArray) = "" {}
        _FxOn ("Enhanced maps assigned", Float) = 0
        [Toggle(_BILLBOARD)] _Billboard ("Billboard (face camera around vertical axis)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D_ARRAY(_MainArr);
        SAMPLER(sampler_MainArr);
        TEXTURE2D_ARRAY(_FxArr);
        CBUFFER_START(UnityPerMaterial)
            float4 _MainArr_ST;
            float _Billboard;
            float _Cull;
            float _FxOn;
        CBUFFER_END
        float _QuarantineMipBias; // GameSettings: mipmaps off = -16 (always level 0; the arrays keep their baked mips)
        float _QuarantineAlphaToMask; // GameSettings "Smooth sprite and cut-out edges": 1 = MSAA coverage from a smoothed alpha
        SamplerState q_linear_clamp_sampler, q_linear_repeat_sampler;

        // World position with the billboard push along the camera's horizontal right (Explorer: uRight).
        // Step 20 animated walls: a wall vertex with tex.w = slot + 1 takes its layer from the district's WallAnimator (ANIM%d.DAT).
        float _QuarantineAnimLayers[32];
        float4 QuarantineAnimTex(float4 tex)
        {
        #if !_BILLBOARD
            if (tex.w > 0.5) tex.x = _QuarantineAnimLayers[min(31, (int)tex.w - 1)];
        #endif
            return tex;
        }

        float3 QuarantineWorldPos(float3 positionOS, float side)
        {
            float3 ws = TransformObjectToWorld(positionOS);
        #if _BILLBOARD
            float2 r = UNITY_MATRIX_V[0].xz;
            r = dot(r, r) > 1e-8 ? normalize(r) : float2(1, 0);
            ws.xz += r * side;
        #endif
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On
            AlphaToMask [_QuarantineAlphaToMask]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma multi_compile_local _ _BILLBOARD
            #pragma multi_compile _ QUARANTINE_FOG
            #pragma multi_compile _ QUARANTINE_DEPTHSHADE
            #pragma multi_compile _ QUARANTINE_ENHANCED
            // Lighting keywords: only read by the QUARANTINE_ENHANCED code below.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #if QUARANTINE_ENHANCED
            #include "EnhancedLighting.hlsl"
            #endif

            // Set by QuarantineRenderSettings: rgb, and (start, end) view distance in metres.
            float4 _QuarantineFogColor;
            float4 _QuarantineFogParams;
            // Step 20 DOS depth shading (GameSettings.depthShade, Original only): the district's DATA%d.DAT colour and the blend per depth band.
            float4 _QuarantineShadeColor;
            float _QuarantineShadeBands[64];
            float _QuarantineShadeScale;    // bands per metre: 64/110 = DOS (band 63 at 108 m), smaller reaches further

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 tex : TEXCOORD1;
                float2 scale : TEXCOORD2;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 tex : TEXCOORD1;
                nointerpolation float2 scale : TEXCOORD2;
                float viewDepth : TEXCOORD3;
            #if QUARANTINE_ENHANCED
                float3 positionWS : TEXCOORD4;
                float3 normalWS : TEXCOORD5;
            #endif
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = QuarantineWorldPos(i.positionOS, i.tex.w);
            #if _BILLBOARD
                o.scale = i.scale;
            #else
                o.scale = float2(1, 1);
            #endif
                o.positionCS = TransformWorldToHClip(ws);
                o.viewDepth = -TransformWorldToView(ws).z;
                o.uv = i.uv;
                o.tex = QuarantineAnimTex(i.tex);
            #if QUARANTINE_ENHANCED
                o.positionWS = ws;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            #endif
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Layers are stored bottom-up (Unity rows), with a padded frame in the top-left of its layer.
                float2 uv = float2(i.uv.x * i.scale.x, 1 - i.uv.y * i.scale.y);
                half4 c = SAMPLE_TEXTURE2D_ARRAY_BIAS(_MainArr, sampler_MainArr, uv, i.tex.x, _QuarantineMipBias);
                half cover = 1;
                if (_QuarantineAlphaToMask > 0.5) // uniform branch: derivatives stay valid
                {
                    // Smooth edges: coverage ramps from 0 at the texel edge (where filtered alpha = 0.5) to 1 one screen pixel
                    // inside, so only opaque texels draw and their colours stay point-sampled.
                #if _BILLBOARD
                    half a = SAMPLE_TEXTURE2D_ARRAY_BIAS(_MainArr, q_linear_clamp_sampler, uv, i.tex.x, _QuarantineMipBias).a;
                #else
                    half a = SAMPLE_TEXTURE2D_ARRAY_BIAS(_MainArr, q_linear_repeat_sampler, uv, i.tex.x, _QuarantineMipBias).a;
                #endif
                    cover = saturate((a - 0.5) / max(fwidth(a), 1e-4));
                }
                if (i.tex.z > 0.5) clip(c.a - 0.5); // palette index 0 is see-through
                else cover = 1;
                half shade = i.tex.y;
            #ifndef UNITY_COLORSPACE_GAMMA
                shade = SRGBToLinear(shade); // the Explorer multiplies in sRGB
            #endif
                half3 rgb = c.rgb * shade;
            #if QUARANTINE_ENHANCED
                half4 fx = _FxOn > 0.5 ? SAMPLE_TEXTURE2D_ARRAY_BIAS(_FxArr, sampler_MainArr, uv, i.tex.x, _QuarantineMipBias) : half4(0.5, 0.5, 0, 0);
              #if _BILLBOARD
                float3 N = QuarantineSpriteNormal(i.positionWS);
                bool sprite = true;
              #else
                float3 N = normalize(i.normalWS);
                bool sprite = false;
                if (_QMaterial.y > 0)
                {
                    // Cotangent frame from screen derivatives (the meshes carry no tangents); uv in array space (v up).
                    float3 dp1 = ddx(i.positionWS), dp2 = ddy(i.positionWS);
                    float2 du1 = ddx(uv), du2 = ddy(uv);
                    float3 p2 = cross(dp2, N), p1 = cross(N, dp1);
                    float3 T = p2 * du1.x + p1 * du2.x, B = p2 * du1.y + p1 * du2.y;
                    float s = rsqrt(max(1e-20, max(dot(T, T), dot(B, B))));
                    float2 g = (fx.rg * 2 - 1) * (_QMaterial.y * 4);
                    N = normalize(N - T * (s * g.x) - B * (s * g.y));
                }
              #endif
                half smooth = (_QMaterial.z + _QMaterial.w) > 0 ? (N.y > 0.7 ? _QMaterial.w : _QMaterial.z) : 0;
                rgb = QuarantineLit(rgb, i.positionWS, N, i.positionCS, smooth, sprite);
                rgb += c.rgb * (fx.b * _QMaterial.x);
                rgb = QuarantineEnhancedFog(rgb, i.positionWS, i.viewDepth);
            #endif
            #if defined(QUARANTINE_DEPTHSHADE) && !defined(QUARANTINE_ENHANCED)
                // band = min(4 * depth / 110, 63) with depth in engine units (16 per metre): SKIPIT 0x34094 remaps via Seabrook cab-view.js.
                // shortcut: a continuous blend; DOS then snaps to the nearest palette entry (needs indexed textures to match exactly).
                rgb = lerp(rgb, _QuarantineShadeColor.rgb, _QuarantineShadeBands[min(63, (int)(i.viewDepth * _QuarantineShadeScale))]);
            #endif
            #if QUARANTINE_FOG
                rgb = lerp(rgb, _QuarantineFogColor.rgb, saturate((i.viewDepth - _QuarantineFogParams.x) / max(1e-3, _QuarantineFogParams.y - _QuarantineFogParams.x)));
            #endif
                return half4(rgb, cover); // alpha only drives AlphaToMask; the pass doesn't blend
            }
            ENDHLSL
        }

        // Shadow casting (Enhanced only: the renderers cast only when Runtime/Enhanced/Lighting.cs turns it on). Billboards turn to
        // the light, so a lamp post casts its sprite's silhouette.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma multi_compile_local _ _BILLBOARD
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 tex : TEXCOORD1; float2 scale : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float4 tex : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = QuarantineWorldPos(i.positionOS, i.tex.w);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L = normalize(_LightPosition - ws);
            #else
                float3 L = _LightDirection;
            #endif
            #if _BILLBOARD
                float3 N = L;
                float2 sc = i.scale;
            #else
                float3 N = TransformObjectToWorldNormal(i.normalOS);
                float2 sc = float2(1, 1);
            #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ws, N, L)));
                o.uv = float2(i.uv.x * sc.x, 1 - i.uv.y * sc.y);
                o.tex = QuarantineAnimTex(i.tex);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (i.tex.z > 0.5) clip(SAMPLE_TEXTURE2D_ARRAY_LOD(_MainArr, sampler_MainArr, i.uv, i.tex.x, 0).a - 0.5);
                return 0;
            }
            ENDHLSL
        }

        // Depth for SSAO / depth texture users (Enhanced post). Same clip as the colour pass.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma multi_compile_local _ _BILLBOARD
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float4 tex : TEXCOORD1; float2 scale : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float4 tex : TEXCOORD1; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(QuarantineWorldPos(i.positionOS, i.tex.w));
            #if _BILLBOARD
                o.uv = float2(i.uv.x * i.scale.x, 1 - i.uv.y * i.scale.y);
            #else
                o.uv = float2(i.uv.x, 1 - i.uv.y);
            #endif
                o.tex = QuarantineAnimTex(i.tex);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                if (i.tex.z > 0.5) clip(SAMPLE_TEXTURE2D_ARRAY_BIAS(_MainArr, sampler_MainArr, i.uv, i.tex.x, _QuarantineMipBias).a - 0.5);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma multi_compile_local _ _BILLBOARD
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 tex : TEXCOORD1; float2 scale : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float4 tex : TEXCOORD1; float3 normalWS : TEXCOORD2; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = QuarantineWorldPos(i.positionOS, i.tex.w);
                o.positionCS = TransformWorldToHClip(ws);
            #if _BILLBOARD
                o.uv = float2(i.uv.x * i.scale.x, 1 - i.uv.y * i.scale.y);
                float3 n = GetCameraPositionWS() - ws; n.y = 0;
                o.normalWS = dot(n, n) > 1e-6 ? normalize(n) : float3(0, 0, 1);
            #else
                o.uv = float2(i.uv.x, 1 - i.uv.y);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            #endif
                o.tex = QuarantineAnimTex(i.tex);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                if (i.tex.z > 0.5) clip(SAMPLE_TEXTURE2D_ARRAY_BIAS(_MainArr, sampler_MainArr, i.uv, i.tex.x, _QuarantineMipBias).a - 0.5);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
