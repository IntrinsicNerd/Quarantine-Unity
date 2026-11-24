// District surfaces and billboards. Unlit, samples one Texture2DArray by a per-vertex layer (no game data in this file).
// Vertex streams written by Quarantine.Editor.DistrictImporter:
//   uv0 = image-space UV (0,0 = top-left texel, v down, 1 = one image; repeats)
//   uv1 = (layer, shade, alphaClip 0/1, billboard side offset in metres)
//   uv2 = (u scale, v scale) of the frame inside its padded layer (billboards only)
// Mirrors src/Quarantine.Explorer/WorldRenderer.cs (shade, alpha test at 0.5, billboards pushed along camera right).
Shader "Quarantine/District"
{
    Properties
    {
        _MainArr ("Texture array", 2DArray) = "" {}
        [Toggle(_BILLBOARD)] _Billboard ("Billboard (face camera around vertical axis)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma shader_feature_local _BILLBOARD
            #pragma multi_compile _ QUARANTINE_FOG
            #pragma multi_compile _ QUARANTINE_ENHANCED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_ARRAY(_MainArr);
            SAMPLER(sampler_MainArr);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainArr_ST;
                float _Billboard;
                float _Cull;
            CBUFFER_END
            // Set by QuarantineRenderSettings: rgb, and (start, end) view distance in metres.
            float4 _QuarantineFogColor;
            float4 _QuarantineFogParams;
            // GameSettings: mipmaps off = -16 (always level 0; the arrays keep their baked mips).
            float _QuarantineMipBias;

            struct Attributes
            {
                float3 positionOS : POSITION;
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
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS);
            #if _BILLBOARD
                // Camera right in world space is row 0 of the view matrix; keep it horizontal (Explorer: uRight).
                float2 r = UNITY_MATRIX_V[0].xz;
                r = dot(r, r) > 1e-8 ? normalize(r) : float2(1, 0);
                ws.xz += r * i.tex.w;
                o.scale = i.scale;
            #else
                o.scale = float2(1, 1);
            #endif
                o.positionCS = TransformWorldToHClip(ws);
                o.viewDepth = -TransformWorldToView(ws).z;
                o.uv = i.uv;
                o.tex = i.tex;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Layers are stored bottom-up (Unity rows), with a padded frame in the top-left of its layer.
                float2 uv = float2(i.uv.x * i.scale.x, 1 - i.uv.y * i.scale.y);
                half4 c = SAMPLE_TEXTURE2D_ARRAY_BIAS(_MainArr, sampler_MainArr, uv, i.tex.x, _QuarantineMipBias);
                if (i.tex.z > 0.5) clip(c.a - 0.5); // palette index 0 is see-through
                half shade = i.tex.y;
            #ifndef UNITY_COLORSPACE_GAMMA
                shade = SRGBToLinear(shade); // the Explorer multiplies in sRGB
            #endif
                half3 rgb = c.rgb * shade;
            #if QUARANTINE_ENHANCED
                // Placeholder "Enhanced" look: cool ambient tint and a gentle distance falloff (the shader stays unlit).
                rgb *= half3(0.92, 0.95, 1.1) * lerp(1.15, 0.6, saturate(i.viewDepth / 600.0));
            #endif
            #if QUARANTINE_FOG
                rgb = lerp(rgb, _QuarantineFogColor.rgb, saturate((i.viewDepth - _QuarantineFogParams.x) / max(1e-3, _QuarantineFogParams.y - _QuarantineFogParams.x)));
            #endif
                return half4(rgb, 1);
            }
            ENDHLSL
        }
    }
}
