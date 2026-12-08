// Soft effects for the lavish pass (2026-12-07): light shafts, pond mist, spirit motes, peach petals.
// Premultiplied blend: _Opacity 0 = additive glow, 1 = ordinary alpha blend. Vertex colour (particles) multiplies in.
// _AxisBillboard 1: a quad turns about its own (scaled) Y axis to face the eye in the vertex shader, so a sun shaft keeps
// its slant and is never seen edge-on, and nothing needs a script. Fades out near the eye (walking through a shaft in a
// headset must not fill the view) and, for flat cards, when seen edge-on. Stereo-instancing safe.
Shader "Garden/SoftFX"
{
    Properties
    {
        _BaseMap ("Sprite (RGBA)", 2D) = "white" {}
        [HDR] _Color ("Colour (HDR)", Color) = (1,1,1,1)
        _Opacity ("Opacity (0 add, 1 blend)", Range(0,1)) = 0
        _AxisBillboard ("Axis billboard", Float) = 0
        _NearFade ("Near fade start, end (m)", Vector) = (0.6, 2.0, 0, 0)
        _Scroll ("UV scroll (xy) / second", Vector) = (0,0,0,0)
        _Shimmer ("Shimmer", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _Color; half _Opacity; float _AxisBillboard; float4 _NearFade; float4 _Scroll; half _Shimmer;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; half4 col : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half4 col : COLOR; float2 uv : TEXCOORD0; float2 fade : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 wp; float edge = 1;
                if (_AxisBillboard > 0.5)
                {
                    float3 c = TransformObjectToWorld(float3(0, 0, 0));
                    float3 ax = TransformObjectToWorldDir(float3(0, 1, 0), false);   // scaled Y axis
                    float sx = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                    float3 v = normalize(_WorldSpaceCameraPos - c);
                    float3 axn = normalize(ax);
                    float3 side = cross(axn, v); float sl = length(side);
                    side = sl > 1e-3 ? side / sl : float3(1, 0, 0);
                    edge = saturate(sl * 3);                                        // looking straight down the axis: fade
                    wp = c + ax * i.pos.y + side * (i.pos.x * sx);
                }
                else
                {
                    wp = TransformObjectToWorld(i.pos.xyz);
                    float3 n = normalize(TransformObjectToWorldNormal(i.nrm));
                    edge = saturate(abs(dot(n, normalize(_WorldSpaceCameraPos - wp))) * 2.5);
                }
                o.pos = TransformWorldToHClip(wp);
                float d = distance(wp, _WorldSpaceCameraPos);
                o.fade = float2(smoothstep(_NearFade.x, _NearFade.y, d) * edge, 0);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap) + _Scroll.xy * _Time.y;
                o.col = i.col;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _Color * i.col;
                half sh = 1 - _Shimmer + _Shimmer * (0.5 + 0.5 * sin(_Time.y * 0.7 + i.uv.x * 9));
                half a = t.a * i.fade.x * sh;
                return half4(t.rgb * a, a * _Opacity);
            }
            ENDHLSL
        }
    }
}
