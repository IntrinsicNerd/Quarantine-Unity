// Full-screen cockpit dashboard, drawn last by the player camera (no game data in this file; the texture is built at runtime
// from CAB.IMG by CockpitOverlay). The mesh is a quad with vertices at (±1, ±1): they are used directly as clip-space
// positions, so the dash always covers the screen whatever the camera's projection. _Box.x is the dash's half-width in
// NDC (pillarbox: (4/3)/aspect; stretch: 1). Outside the box the sides are filled with _Fill.
Shader "Quarantine/CockpitOverlay"
{
    Properties
    {
        _MainTex ("Dash (alpha 0 = windscreen)", 2D) = "black" {}
        _Fill ("Pillarbox fill", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" "RenderType" = "Overlay" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Fill;
                float4 _Box; // set per frame by CockpitOverlay on its runtime material
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 ndc : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                // Match the flip baked into Unity's projection when rendering into a texture (_ProjectionParams.x = -1).
                o.positionCS = float4(i.positionOS.x, i.positionOS.y * _ProjectionParams.x, 0.5, 1);
                o.ndc = i.positionOS.xy;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = (i.ndc / _Box.xy + 1) * 0.5;
                if (uv.x < 0 || uv.x > 1) return _Fill;
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                clip(c.a - 0.5);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }
    }
}
