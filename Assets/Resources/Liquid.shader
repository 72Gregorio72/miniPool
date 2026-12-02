// Stylized water and lava (LevelBuilder.Liquids.cs): unlit, colors from how deep the scene is behind the surface (camera depth
// texture). Water: turquoise shallow -> blue deep, see-through, white foam where it meets anything (shore, walls, balls) and
// wavy light lines; lava: orange with slow hot swirls and a bright glowing rim where it meets anything. uv1.x = how deep the
// liquid is there (uv1.y = 1: a falling sheet): the bottom under it is not a shore (else a thin flow would be all foam). Transparent queue: the depth texture
// holds the opaque scene without the liquid.
// shortcut: the patterns drift the same way everywhere, not along each cell's current (per-cell offsets left seams); use a
// flow map blended across cells if the current must show.
// URP forward, PC and phone: one depth sample and up to 5 value noises per pixel, no texture, no keywords (one variant);
// _Lava is a per-material uniform, so its branch is the same for every pixel of a draw.
Shader "MiniPool/Liquid"
{
    Properties
    {
        [Toggle] _Lava ("Lava", Float) = 0
        _Shallow ("Shallow", Color) = (0.35, 0.9, 0.85, 1)
        _Deep ("Deep", Color) = (0.08, 0.42, 0.75, 1)
        _Foam ("Foam / glow", Color) = (1, 1, 1, 1)
        _AlphaShallow ("Alpha shallow", Range(0, 1)) = 0.45
        _AlphaDeep ("Alpha deep", Range(0, 1)) = 0.9
        _DepthMax ("Depth for the deep color", Float) = 0.7
        _FoamWidth ("Foam / glow width", Float) = 0.1
        _Scale ("Pattern scale", Float) = 2.5
        _Speed ("Pattern speed", Float) = 1
        [Enum(Off, 0, On, 1)] _ZWrite ("ZWrite", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite [_ZWrite]
        Cull Off // seen from under the surface too (OrbitCamera.Underwater)

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Shallow, _Deep, _Foam;
            float _Lava, _AlphaShallow, _AlphaDeep, _DepthMax, _FoamWidth, _Scale, _Speed, _ZWrite;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 depth : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 depth : TEXCOORD1; float4 screen : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screen = ComputeScreenPos(o.positionCS);
                o.depth = v.depth;
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p) // value noise, 0..1
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.screen.xy / i.screen.w;
                float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float self = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float diff = max(scene - self, 0); // how far behind the surface the scene is, along the view ray
                float t = _Time.y * _Speed;
                // uv1.y = 1 on a falling sheet (a stream pouring into a pocket): the pattern stretched along it and running down
                float2 q = i.positionWS.xz * _Scale + i.depth.y * float2(0, i.positionWS.y * 4 + _Time.y * lerp(1.5, 0.5, _Lava));
                // the depth difference the liquid's own bottom gives along this view ray: less than that = something sticks up
                float3 ray = normalize(i.positionWS - _WorldSpaceCameraPos);
                float bottom = i.depth.x / max(-ray.y, 0.05) * dot(ray, -UNITY_MATRIX_V[2].xyz);
                float shore = step(diff, bottom - 0.03); // 1 on walls, balls, shores; 0 on the bare bottom

                if (_Lava > 0.5)
                {
                    float n = Noise(q * 0.6 + float2(t * 0.05, -t * 0.04)) * 0.7 + Noise(q * 1.7 - t * 0.08) * 0.3;
                    half3 lava = lerp(_Deep.rgb, _Shallow.rgb, smoothstep(0.35, 0.75, n));
                    float glow = (1 - smoothstep(_FoamWidth * 0.4, _FoamWidth, diff)) * shore; // bright rim where it meets anything
                    return half4(lerp(lava, _Foam.rgb, glow), 1);
                }

                float k = saturate(diff / _DepthMax);
                half3 col = lerp(_Shallow.rgb, _Deep.rgb, k);
                float a = lerp(_AlphaShallow, _AlphaDeep, k);
                // wavy light lines: where two drifting noises cross
                float lines = 1 - smoothstep(0, 0.05, abs(Noise(q + float2(t * 0.2, -t * 0.13)) - Noise(q * 1.6 - float2(t * 0.11, t * 0.17))));
                col = lerp(col, _Foam.rgb, lines * 0.3);
                // foam: a ragged band at the shore, and a broken second line a bit further out
                float w = _FoamWidth * (0.7 + 0.6 * Noise(q * 2.2 + t * 0.4));
                float foam = (1 - smoothstep(w * 0.75, w, diff)) * shore;
                float band = (smoothstep(w * 1.6, w * 1.75, diff) - smoothstep(w * 2.0, w * 2.15, diff)) * step(0.45, Noise(q * 1.3 - t * 0.3)) * shore;
                float f = max(foam, band * 0.8);
                return half4(lerp(col, _Foam.rgb, f), max(a, f));
            }
            ENDHLSL
        }
    }
}
