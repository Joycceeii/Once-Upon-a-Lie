// Painted-look lighting for the 3D garden models (pavilion, bridges, pond stones, lotus) so they sit with the hand-painted
// cards: soft wrapped light that goes from a warm lit colour to a cool blue-violet shadow colour (the cards are painted
// with "warm sun from the right, cool violet shadows"), the sun's realtime shadow folded into the same ramp, and a faint
// world-space brush mottling so flat faces don't read as plastic. One light, no specular, no extra textures: VR-cheap.
Shader "Garden/PainterlyLit"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _LitColor ("Lit colour", Color) = (1.08, 0.98, 0.86, 1)
        _ShadeColor ("Shade colour", Color) = (0.50, 0.52, 0.68, 1)
        _Wrap ("Light wrap", Range(0, 1)) = 0.35
        _Soft ("Terminator softness", Range(0.01, 1)) = 0.45
        _Brush ("Brush mottling", Range(0, 0.3)) = 0.08
        _SunTint ("How much of the sun colour to take", Range(0, 1)) = 0.3
        _Cull ("Cull", Float) = 2
        _Cutoff ("Alpha cutoff (0 = opaque)", Range(0, 1)) = 0   // look pass 4: projected-painting rockery / willow strands
        // optional painted highlight for metal (0 = off, the garden models leave it off): a soft sun glint and a warm rim,
        // masked by _GlintMask.r (the evidence props' metal map: gold 1, leaf 0)
        _GlintMask ("Highlight mask (R)", 2D) = "white" {}
        _Glint ("Highlight strength", Range(0, 1)) = 0
        _GlintPow ("Highlight tightness", Range(2, 64)) = 16
        _GlintColor ("Highlight colour", Color) = (1, 0.95, 0.8, 1)
        _Rim ("Rim light", Range(0, 1)) = 0
        // optional wind sway (look pass 9, willow strands; 0 = off): hanging geometry swings more the further it hangs below _WindTop
        _Wind ("Wind: amplitude (m), speed, hang length (m), top height (m)", Vector) = (0, 1.3, 2.5, 4)
        _WindDir ("Wind direction (xz)", Vector) = (1, 0, 0.4, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_GlintMask); SAMPLER(sampler_GlintMask);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _LitColor, _ShadeColor;
            half _Wrap, _Soft, _Brush, _Cull, _SunTint, _Cutoff;
            half4 _GlintColor; half _Glint, _GlintPow, _Rim;
            float4 _Wind, _WindDir;
        CBUFFER_END
        float3 Sway(float3 ws)
        {
            if (_Wind.x <= 0) return ws;
            float k = saturate((_Wind.w - ws.y) / _Wind.z); k *= k;
            float ph = _Time.y * _Wind.y + ws.x * 0.7 + ws.z * 0.5;
            float g = sin(ph) * 0.7 + sin(ph * 2.3 + ws.y * 1.7) * 0.3;          // a slow swing with a quicker flutter on top
            float3 d = normalize(float3(_WindDir.x, 0, _WindDir.z));
            return ws + (d * (g + 0.35) + float3(-d.z, 0, d.x) * 0.3 * sin(ph * 1.6 + ws.y)) * _Wind.x * k;
        }
        ENDHLSL

        Pass
        {
            Name "PainterlyForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wpos : TEXCOORD1; float3 wn : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wpos = Sway(TransformObjectToWorld(i.pos.xyz)); o.pos = TransformWorldToHClip(o.wpos);
                o.wn = TransformObjectToWorldNormal(i.n); o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            float hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float vnoise(float3 x)
            {
                float3 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                if (_Cutoff > 0) clip(tex.a - _Cutoff);
                half3 alb = tex.rgb * _BaseColor.rgb;
                float3 n = normalize(i.wn) * (front ? 1 : -1);
                Light L = GetMainLight(TransformWorldToShadowCoord(i.wpos));
                float ndl = (dot(n, L.direction) + _Wrap) / (1 + _Wrap);
                float lit = smoothstep(0, _Soft, ndl) * lerp(1, L.shadowAttenuation, 0.85);
                // sky-facing surfaces pick up a little more of the warm sky in shade
                half3 shade = _ShadeColor.rgb * (0.85 + 0.25 * saturate(n.y));
                // only part of the (very gold) sun colour: the painted cards carry warmth in their paint, not a full orange cast
                half3 sun = lerp(half3(1, 1, 1), L.color / max(max(L.color.r, L.color.g), 1e-3), _SunTint);
                half3 c = alb * lerp(shade, _LitColor.rgb * sun, lit);
                // brush mottling: stretched low-frequency noise in world space (strokes run roughly horizontal)
                float3 bp = i.wpos * float3(3.0, 9.0, 3.0);
                float b = vnoise(bp) * 0.65 + vnoise(bp * 2.7 + 11.3) * 0.35;
                c *= 1 + (b - 0.5) * 2 * _Brush;
                if (_Glint + _Rim > 0)   // painted metal: a soft sun glint (stepped, like a brush highlight) and a warm rim
                {
                    half mask = SAMPLE_TEXTURE2D(_GlintMask, sampler_GlintMask, i.uv).r;
                    float3 v = normalize(GetWorldSpaceViewDir(i.wpos));
                    float h = pow(saturate(dot(n, normalize(L.direction + v))), _GlintPow);
                    h = smoothstep(0.25, 0.6, h) * lerp(0.35, 1, lit);
                    float rim = pow(1 - saturate(dot(n, v)), 3);
                    c += mask * (_GlintColor.rgb * h * _Glint + alb * rim * _Rim);
                }
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertS
            #pragma fragment fragS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertS(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                float3 ws = Sway(TransformObjectToWorld(i.pos.xyz)); float3 nw = TransformObjectToWorldNormal(i.n);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, nw, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.pos = cs; return o;
            }
            half4 fragS(V i) : SV_Target { if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertD
            #pragma fragment fragD
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vertD(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.pos = TransformWorldToHClip(Sway(TransformObjectToWorld(i.pos.xyz))); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); return o; }
            half fragD(V i) : SV_Target { if (_Cutoff > 0) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff); return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
