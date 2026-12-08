// Painted pond water for the Jiangnan courtyard (look pass 4, 2026-12-07): one opaque pass, no grab pass, no depth
// texture, no reflection camera, so it stays VR-cheap. Two small baked maps over the pond (ArtSource/jiangnan/water_maps.py):
//   _Maps  R = depth from the bank, G = foam (rim stones, bridge piers, pavilion platform), B = lotus ripple source
//   _Refl  painted reflections of the pavilion and willow (A = strength)
// Colour: light jade at the bank -> deep teal in the middle, painted reflections wobbling with the ripples, warm sky at
// grazing angles, a soft breathing foam line, slow rings round the lotus pads, drifting highlight strokes, and the sun's
// shadow (pavilion, bridges) laid on the water in a cool tone.
Shader "Garden/StylizedWater"
{
    Properties
    {
        _Deep ("Deep colour", Color) = (0.14, 0.27, 0.29, 1)
        _Shallow ("Shallow colour", Color) = (0.36, 0.50, 0.44, 1)
        _Sky ("Sky reflection colour", Color) = (0.93, 0.84, 0.66, 1)
        _Stroke ("Highlight stroke colour", Color) = (0.97, 0.93, 0.82, 1)
        _Foam ("Foam colour", Color) = (0.90, 0.90, 0.84, 1)
        _StrokeAmount ("Stroke amount", Range(0, 1)) = 0.35
        _FoamAmount ("Foam amount", Range(0, 1)) = 0.7
        _ReflAmount ("Reflection amount", Range(0, 1)) = 0.8
        _Speed ("Drift speed", Float) = 0.25
        _Maps ("Depth/foam/ripple maps", 2D) = "black" {}
        _Refl ("Painted reflections", 2D) = "black" {}
        _MapRect ("Map rect (x0, z0, size, -)", Vector) = (0.5, -10, 6.4, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Maps); SAMPLER(sampler_Maps);
            TEXTURE2D(_Refl); SAMPLER(sampler_Refl);
            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow, _Sky, _Stroke, _Foam; half _StrokeAmount, _FoamAmount, _ReflAmount; float _Speed;
                float4 _Maps_ST, _Refl_ST, _MapRect;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wpos = TransformObjectToWorld(i.pos.xyz); o.pos = TransformWorldToHClip(o.wpos); return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 v = normalize(GetWorldSpaceViewDir(i.wpos));
                float t = _Time.y * _Speed;
                float2 p = i.wpos.xz;
                float2 muv = (p - _MapRect.xy) / _MapRect.z;
                half4 m = SAMPLE_TEXTURE2D(_Maps, sampler_Maps, muv);
                // ripple field: two slow wave sets, used to wobble the reflections and break the strokes
                float2 q = p + float2(sin(p.y * 2.3 + t * 0.7), sin(p.x * 1.9 - t * 0.5)) * 0.35;
                float2 wob = float2(sin(q.y * 9.0 + t * 2.1), sin(q.x * 7.0 - t * 1.7)) * 0.006;
                // body colour: jade at the bank, teal in the deep, gentle patches
                float patch = sin(p.x * 0.9 + t * 0.6) * sin(p.y * 1.1 - t * 0.4) * 0.5 + 0.5;
                half3 c = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(0.0, 1.0, m.r) * (0.75 + 0.25 * patch));
                // sky at grazing angles
                float f = pow(1 - saturate(v.y), 3);
                c = lerp(c, _Sky.rgb, saturate(f * 0.55));
                // painted reflections (pavilion, willow), wobbling, stronger at grazing angles
                half4 r = SAMPLE_TEXTURE2D(_Refl, sampler_Refl, muv + wob);
                c = lerp(c, r.rgb, saturate(r.a * _ReflAmount * (0.55 + 0.45 * f)));
                // lotus ripples: slow rings travelling out from the pads
                float pd = (1 - m.b) * 0.6;
                float ring = smoothstep(0.8, 1.0, sin(pd * 30.0 - _Time.y * 1.6)) * m.b * m.b * m.b;
                c = lerp(c, _Stroke.rgb, ring * 0.04);   // very faint (look pass 6): stronger rings read as contour lines on a map
                // drifting brush-stroke highlights (domain-warped so they wander instead of forming a grid)
                float w1 = sin(dot(q, float2(1.0, 0.3)) * 7.0 + t * 1.3);
                float brk = sin(dot(q, float2(-0.5, 1.0)) * 3.1 - t * 0.8) * 0.5 + 0.5;
                float band = smoothstep(0.93, 0.995, w1) * smoothstep(0.35, 0.8, brk);
                c = lerp(c, _Stroke.rgb, saturate(band) * _StrokeAmount * (0.4 + 0.6 * f));
                // foam: a soft line hugging the rim and piers, breathing slowly and broken by the ripple field
                float br = 0.5 + 0.5 * sin(q.x * 5.0 + q.y * 4.0 + _Time.y * 0.9);
                float foam = smoothstep(0.55 - 0.12 * br, 0.85, m.g) * (0.55 + 0.45 * br);
                c = lerp(c, _Foam.rgb, saturate(foam * _FoamAmount));
                // sun shadow from the pavilion and bridges, cool and a little see-through
                float sh = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.wpos));
                c *= lerp(half3(0.62, 0.68, 0.78), half3(1, 1, 1), sh);
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vertD
            #pragma fragment fragD
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vertD(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.pos = TransformObjectToHClip(i.pos.xyz); return o; }
            half fragD(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
