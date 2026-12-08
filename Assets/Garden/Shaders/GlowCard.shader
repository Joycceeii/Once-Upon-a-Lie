// Painted card (alpha clipped, unlit) with an emissive mask: the ginseng tree's fruit glow gold above 1.0, so URP Bloom
// gives them a soft halo. A slow pulse travels up the tree. Look pass 5 (2026-12-07).
Shader "Garden/GlowCard"
{
    Properties
    {
        _BaseMap ("Card (RGBA)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _GlowMask ("Glow mask (R)", 2D) = "black" {}
        [HDR] _GlowColor ("Glow colour (HDR)", Color) = (2.2,1.6,0.7,1)
        _Pulse ("Pulse amount", Range(0,1)) = 0.25
        _PulseSpeed ("Pulse speed", Float) = 1.1
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_GlowMask); SAMPLER(sampler_GlowMask);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _BaseColor; half4 _GlowColor; half _Pulse; half _PulseSpeed; half _Cutoff;
        CBUFFER_END
        struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
        V vert(A i)
        {
            V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); return o;
        }
        ENDHLSL
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            half4 frag(V i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                clip(c.a - _Cutoff);
                half m = SAMPLE_TEXTURE2D(_GlowMask, sampler_GlowMask, i.uv).r;
                half p = 1 - _Pulse + _Pulse * (0.5 + 0.5 * sin(_Time.y * _PulseSpeed - i.uv.y * 7 + i.uv.x * 3));
                c.rgb = lerp(c.rgb, (c.rgb * 0.45 + 0.55) * _GlowColor.rgb, m * p);   // paler and brighter: reads as lit from inside, not just yellow
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragD
            #pragma multi_compile_instancing
            half4 fragD(V i) : SV_Target { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff); return 0; }
            ENDHLSL
        }
    }
}
