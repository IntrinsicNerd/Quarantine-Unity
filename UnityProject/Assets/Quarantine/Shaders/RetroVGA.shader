// Display filter "VGA" (step 10b): the frame point-sampled on a 320x200 grid (at 4:3; wider screens get more columns of the
// same 1.2:1 pixel, centred so the grid matches the pillarboxed dash) and quantized to the active district's 256-colour
// palette (a 64^3 nearest-colour LUT built from the game data at runtime by PostFx). Full-screen pass drawn by RetroFeature.
Shader "Quarantine/RetroVGA"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "RetroVGA"
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE3D(_QuarantinePalette);   // 64^3 nearest-colour LUT built by PostFx.BuildPaletteLut
            float _QuarantinePaletteCount;    // 0 = no palette: pixelate only

            half4 Frag(Varyings i) : SV_Target
            {
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 grid = float2(200 * aspect * 1.2, 200);
                float2 uv = (floor((i.texcoord - 0.5) * grid) + 0.5) / grid + 0.5;
                float3 col = saturate(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).rgb);
                if (_QuarantinePaletteCount > 0)
                    col = SAMPLE_TEXTURE3D_LOD(_QuarantinePalette, sampler_PointClamp, col * (63.0 / 64.0) + 0.5 / 64.0, 0).rgb;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
