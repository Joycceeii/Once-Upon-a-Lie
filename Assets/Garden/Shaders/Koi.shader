// Koi in the pond (look pass 8, 2026-12-07). The pond water (StylizedWater) is opaque, so a fish is a flat painted card
// lying a hair above the surface: tinted toward the water and partly see-through so it reads as just under it, and
// hidden by lotus pads, bridges and the pavilion base (they sit higher). The body swims in the vertex shader: a
// travelling wave whose sideways swing grows from the head to the tail. KoiSwim.cs moves and steers the card and feeds
// _Swim (how hard it is swimming) and _Phase through a property block. Unlit, stereo-instancing safe.
Shader "Garden/Koi"
{
    Properties
    {
        _BaseMap ("Koi sprite (RGBA, head at top)", 2D) = "white" {}
        _Water ("Water tint", Color) = (0.33, 0.47, 0.42, 1)
        _Tint ("Tint amount", Range(0,1)) = 0.3
        _Opacity ("Opacity", Range(0,1)) = 0.82
        _Wave ("Wave: sideways (x 1 = card width), waves per body, speed", Vector) = (0.16, 1.1, 6.0, 0)
        _Swim ("Swim (set by KoiSwim)", Float) = 1
        _Phase ("Phase (set by KoiSwim)", Float) = 0
        _NearFade ("Near fade start, end (m)", Vector) = (0.3, 0.8, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _Water; half _Tint; half _Opacity; float4 _Wave; float _Swim; float _Phase; float4 _NearFade;
            CBUFFER_END
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float fade : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = i.pos.xyz;
                float tail = 1 - i.uv.y;                                     // 0 at the head, 1 at the tail fin
                float w = tail * tail * 0.85 + 0.15 * tail;                  // the head barely moves, the tail sweeps
                float ph = i.uv.y * _Wave.y * 6.2832 + _Time.y * _Wave.z * (0.5 + 0.5 * _Swim) + _Phase;
                p.x += sin(ph) * _Wave.x * w * (0.4 + 0.6 * _Swim);          // object x is the fish's side, z its length
                float3 wp = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(wp);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fade = smoothstep(_NearFade.x, _NearFade.y, distance(wp, _WorldSpaceCameraPos));
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 c = lerp(t.rgb, t.rgb * _Water.rgb * 1.6, _Tint);    // a film of green water over the fish
                half a = t.a * _Opacity * i.fade;
                return half4(c * a, a);
            }
            ENDHLSL
        }
    }
}
