// Display filter "CRT" (step 10b): slight barrel curvature, 200 scanlines (the DOS line count, so dash pixels sit on them)
// and an aperture-grille phosphor mask. Full-screen pass drawn by RetroFeature after post-processing.
Shader "Quarantine/RetroCRT"
{
    Properties
    {
        _Curvature ("Curvature", Range(0, 0.2)) = 0.045
        _Lines ("Scanlines", Float) = 200
        _ScanStrength ("Scanline strength", Range(0, 1)) = 0.35
        _MaskStrength ("Phosphor mask strength", Range(0, 1)) = 0.25
        _Boost ("Brightness compensation", Range(1, 2)) = 1.25
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "RetroCRT"
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _Curvature, _Lines, _ScanStrength, _MaskStrength, _Boost;

            half4 Frag(Varyings i) : SV_Target
            {
                float2 c = i.texcoord * 2 - 1;
                c *= 1 + _Curvature * dot(c, c);          // barrel
                c /= 1 + _Curvature * 2;                  // keep the corners on screen
                float2 uv = c * 0.5 + 0.5;
                half3 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                // Scanlines: a soft dark gap between each of the 200 lines, brighter pixels bloom across it.
                float s = sin(uv.y * _Lines * PI);
                float lum = dot(col, half3(0.3, 0.59, 0.11));
                col *= lerp(1, s * s, _ScanStrength * (1 - 0.5 * lum));
                // Aperture grille: R, G, B stripes one screen pixel wide.
                int m = (int)fmod(i.positionCS.x, 3);
                half3 mask = m == 0 ? half3(1, 0, 0) : m == 1 ? half3(0, 1, 0) : half3(0, 0, 1);
                col *= lerp(1, mask * 2 + 0.25, _MaskStrength * 0.5);
                col *= _Boost;
                // Rounded tube edge.
                float2 e = smoothstep(1.0, 0.985, abs(c));
                col *= e.x * e.y;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
