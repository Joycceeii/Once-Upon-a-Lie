// Unlit texture (photo look, like URP/Unlit) that still receives the main light's realtime shadow.
// Used for the WuzhuangGarden ground and walls so the ginseng tree can cast the one shadow in the courtyard.
Shader "Garden/UnlitShadowReceiver"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _ShadowStrength ("Shadow Strength", Range(0, 1)) = 0.55
        _ShadowTint ("Shadow Tint", Color) = (0.62, 0.68, 0.82, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        // 2026-12-08: a hole in the paving where the felled tree's pit sinks below the floor (xz centre, radius, yaw)
        _Hole ("Hole (x, z, size, 0)", Vector) = (0, 0, 0, 0)
        _HoleTex ("Hole mask (R, world xz square)", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float4 _ShadowTint;
            float _ShadowStrength;
            float _Cutoff;
            float4 _Hole;
        CBUFFER_END
        // the hole follows the pit model's own rim: Props3DSetup bakes a mask (R = 1 inside the rim) over a world-space square
        // of side _Hole.z centred on (_Hole.x, _Hole.y); only materials with _HOLE compile the clip
        TEXTURE2D(_HoleTex); SAMPLER(sampler_HoleTex);
        void ClipHole(float3 ws)
        {
        #if defined(_HOLE)
            float2 uv = (ws.xz - _Hole.xy) / _Hole.z + 0.5;
            if (all(uv > 0) && all(uv < 1)) clip(0.5 - SAMPLE_TEXTURE2D_LOD(_HoleTex, sampler_HoleTex, uv, 0).r);
        #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardUnlitShadow"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma multi_compile_instancing
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma shader_feature_local _HOLE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); 
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                ClipHole(i.positionWS);
                float4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float att = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.positionWS));
                // sunlit = the photo colour; in the tree shadow = darker and slightly cool
                float3 inShadow = lerp(float3(1, 1, 1), _ShadowTint.rgb * 0.8, saturate(_ShadowStrength * 1.4));   // ~60-70 % brightness, slightly cool
                float3 shade = lerp(inShadow, float3(1, 1, 1), att);
                return float4(c.rgb * shade, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vertD
            #pragma multi_compile_instancing
            #pragma fragment fragD
            #pragma shader_feature_local _HOLE
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 ws : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vertD(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.ws = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.ws); return o; }
            half fragD(V i) : SV_Target { ClipHole(i.ws); return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}

