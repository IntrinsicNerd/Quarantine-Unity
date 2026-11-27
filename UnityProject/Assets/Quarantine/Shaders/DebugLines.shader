// Vertex-coloured unlit lines for debug overlays (lane graph). No game data.
// Step 23: blend / depth / cull are properties (defaults = the old fixed state), so the guidance ribbon and arrow reuse it.
Shader "Quarantine/DebugLines"
{
    Properties
    {
        [HideInInspector] _SrcBlend ("Src blend", Float) = 1     // One
        [HideInInspector] _DstBlend ("Dst blend", Float) = 0     // Zero
        [HideInInspector] _ZTest ("ZTest", Float) = 4            // LessEqual
        [HideInInspector] _Cull ("Cull", Float) = 0              // Off
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off ZTest [_ZTest] Cull [_Cull]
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
