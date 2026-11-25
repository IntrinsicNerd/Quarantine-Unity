// Vertex-coloured unlit lines for debug overlays (lane graph). No game data.
Shader "Quarantine/DebugLines"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float3 p : POSITION; half4 c : COLOR; };
            struct V { float4 p : SV_POSITION; half4 c : COLOR; };
            V vert(A i) { V o; o.p = TransformObjectToHClip(i.p); o.c = i.c; return o; }
            half4 frag(V i) : SV_Target { return i.c; }
            ENDHLSL
        }
    }
}
