// Distant mountain ring around WuzhuangGarden: unlit, alpha-blended, no depth write, no shadows.
// Drawn after all opaque geometry (walls, roofs hide it through the depth test) and before the other transparents.
Shader "Garden/DistantMountains"
{
    Properties
    {
        _BaseMap ("Mountains (RGBA)", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _HazeColor ("Haze colour (aerial perspective)", Color) = (0.85,0.78,0.72,1)
        _Haze ("Haze amount", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma multi_compile_instancing
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _Tint; half4 _HazeColor; half _Haze;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.pos = TransformObjectToHClip(i.pos.xyz); o.uv = TRANSFORM_TEX(i.uv, _BaseMap); return o; }
            half4 frag(V i) : SV_Target { half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _Tint; c.rgb = lerp(c.rgb, _HazeColor.rgb, _Haze); return c; }
            ENDHLSL
        }
    }
}
