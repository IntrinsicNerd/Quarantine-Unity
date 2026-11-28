// Step 20 sky panorama: the upper 320x100 of the district's *SKY.IMG in the gameplay palette, behind the city.
// Horizontal: as DOS draw_district_sky (0x3932C; DECOMP_LOG "follow-up 8-11"): screen-space, the 320-pixel image spans one 320-pixel DOS
// screen (eye 256 from it) and scrolls by the camera's heading, repeating every 90 degrees (4 times per turn). The scroll sign is Likely.
// shortcut: DOS scrolls in 4-pixel steps (one per 1.125 degrees); we scroll smoothly.
// Vertical: the DOS projection, which has no pitch: the panorama's bottom row sits on the horizon and its top row at slope 100/256 (the top
// of the 200-line view, eye 256 units from the screen); above that the top row repeats, below the horizon the bottom row.
// _UseTex 0 = a flat colour (SCITY: panorama flag 0, DOS fills with the palette entry nearest the depth-shade colour).
Shader "Quarantine/SkyPanorama"
{
    Properties
    {
        _MainTex ("Panorama (320x100, rows bottom-up)", 2D) = "black" {}
        _Flat ("Flat sky", Color) = (0, 0, 0, 1)
        _UseTex ("Use panorama", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Skybox" }
        Pass
        {
            ZWrite Off
            Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Flat;
                float _UseTex;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.dir = ws - _WorldSpaceCameraPos;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_UseTex < 0.5) return half4(_Flat.rgb, 1);
                float3 d = normalize(i.dir);
                float3 right = UNITY_MATRIX_V[0].xyz, fwd = -UNITY_MATRIX_V[2].xyz;
                float yaw = atan2(fwd.x, fwd.z);                        // camera heading clockwise from north
                float px = dot(d, right) / max(dot(d, fwd), 1e-3) * 256; // DOS screen pixels right of centre
                float u = frac(yaw * 4 / (2 * PI) + (px + 160) / 320);  // turning right reveals the image's right
                float slope = d.y / max(length(d.xz), 1e-4);
                float v = saturate(slope * (256.0 / 100.0));            // 0 = horizon, 1 = top of the DOS view
                float2 uv = float2(u, (v * 99 + 0.5) / 100);           // texel centres of rows 0..99
                return half4(SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0).rgb, 1);
            }
            ENDHLSL
        }
    }
}
