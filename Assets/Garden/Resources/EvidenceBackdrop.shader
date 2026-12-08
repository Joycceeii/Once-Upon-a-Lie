// Backdrop of the evidence close-up (2026-12-07, Duwen: the crushed lantern looked stuck in the fallen tree's crown).
//  _Mode 0 "panel": a soft-edged dark rounded panel behind the close-up model and its card. Drawn with ZTest Always and
//         ZWrite On, so it paints over (and resets the depth of) any leaves, branches or trunk that stand between the eye
//         and the close-up; the model and card are drawn after it and can never be cut into by scene geometry.
//  _Mode 1 "dim": a head-locked quad, ZTest Always / ZWrite Off, that darkens the whole view, more toward the edges
//         (a vignette in screen space), so the garden recedes while a piece is held.
// Loaded with Resources.Load (in a Resources folder so builds keep it). Stereo-instancing safe.
Shader "Garden/EvidenceBackdrop"
{
    Properties
    {
        _Color ("Colour (alpha = strength)", Color) = (0.05, 0.04, 0.035, 0.7)
        _Mode ("0 panel, 1 dim", Float) = 0
        _Size ("Panel size (m, xy), corner radius (z), soft edge (w)", Vector) = (1, 0.6, 0.06, 0.08)
        _Vignette ("Dim: centre alpha (x), edge alpha (y)", Vector) = (0.42, 0.78, 0, 0)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
        _ZWrite ("ZWrite", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Pass
        {
            Name "Backdrop"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite] ZTest [_ZTest] Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float _Mode; float4 _Size; float4 _Vignette; float _ZTest; float _ZWrite;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 sp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = i.uv;
                o.sp = ComputeScreenPos(o.pos);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half a;
                if (_Mode < 0.5)
                {
                    // signed distance to a rounded rectangle, soft edge of _Size.w metres inside the quad
                    float2 p = (i.uv - 0.5) * _Size.xy;
                    float2 h = _Size.xy * 0.5 - _Size.w - _Size.z;
                    float2 q = abs(p) - h;
                    float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - _Size.z;
                    a = _Color.a * (1 - smoothstep(0, _Size.w, d));
                    clip(a - 0.01);   // no depth written where the panel is invisible
                }
                else
                {
                    float2 s = i.sp.xy / max(i.sp.w, 1e-5) - 0.5;
                    s.x *= 1.4;
                    a = lerp(_Vignette.x, _Vignette.y, smoothstep(0.2, 0.75, length(s)));
                }
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
