Shader "Legends/Theater Baked Color"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Toggle] _UseMaterialColor ("Use Base Color Instead of Vertex Colors", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _UseMaterialColor;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float3 roomPosition : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = TransformObjectToHClip(v.position.xyz);
                o.eyeDepth = o.position.w;
                o.color = v.color;
                o.roomPosition = v.position.xyz;
                if (_UseMaterialColor > 0.5)
                {
                    // Keep the wear continuous across the separate door panels and hardware.
                    o.color = _BaseColor;
                    o.roomPosition = TransformObjectToWorld(v.position.xyz);
                }
                return o;
            }

            float CellNoise(float2 cell)
            {
                float3 seed = frac(cell.xyx * float3(0.1031, 0.1137, 0.1379));
                seed += dot(seed, seed.yzx + 19.19);
                return frac((seed.x + seed.y) * seed.z);
            }

            float SurfaceNoise(float2 uv)
            {
                float2 cell = floor(uv);
                float2 blend = frac(uv);
                blend = blend * blend * (3.0 - 2.0 * blend);
                return lerp(
                    lerp(CellNoise(cell), CellNoise(cell + float2(1, 0)), blend.x),
                    lerp(CellNoise(cell + float2(0, 1)), CellNoise(cell + float2(1, 1)), blend.x),
                    blend.y);
            }

            // Integral of a layer whose density fades linearly from the floor to its top.
            float MistIntegral(float height, float layerHeight)
            {
                float fade = clamp(height, 0.0, layerHeight);
                return min(height, 0.0) + fade * (1.0 - 0.5 * fade / layerHeight);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 p = i.roomPosition;
                float2 surface = float2(p.x + p.z * 0.58, p.y + p.z * 0.36);
                float bands = SurfaceNoise(surface * 0.64);
                float stain = SurfaceNoise(surface * float2(2.5, 1.65) + bands * 1.4);
                float damp = saturate((1.0 - p.y) * 0.16 + (abs(p.x) - 8.7) * 0.45);
                damp = max(damp, saturate((p.y - 7.2) * 0.18));
                float sideWall = smoothstep(8.6, 9.7, abs(p.x));
                float wallPosition = lerp(p.x, p.z, sideWall);
                float runoff = SurfaceNoise(float2(wallPosition * 1.8 + bands * 0.22, p.y * 0.25));
                float leak = smoothstep(0.39, 0.82, runoff + bands * 0.31)
                    * smoothstep(1.7, 5.2, p.y)
                    * max(sideWall, smoothstep(11.25, 12.35, abs(p.z)));
                float mold = smoothstep(0.39, 0.86,
                    stain * 0.48 + bands * 0.32 + damp * 0.43 + leak * 0.24);
                half luminance = dot(i.color.rgb, half3(0.2126, 0.7152, 0.0722));
                half3 aged = lerp(i.color.rgb, luminance.xxx, 0.24);
                aged *= lerp(0.47, 0.99, bands * 0.54 + stain * 0.46);
                aged = lerp(aged, aged * half3(0.23, 0.40, 0.21), mold * 0.88);
                aged *= lerp(1.0, 0.52, leak);

                // Weak stage spill and light along the side aisles.
                float stage = smoothstep(4.0, 9.0, p.z)
                    * (1.0 - smoothstep(3.0, 8.0, p.y))
                    * (1.0 - smoothstep(4.0, 9.0, abs(p.x)));
                float aisleEdge = abs(abs(p.x) - 8.7);
                float aisle = (1.0 - smoothstep(0.0, 1.0, aisleEdge))
                    * (1.0 - smoothstep(0.4, 2.0, p.y))
                    * (1.0 - smoothstep(3.4, 5.2, p.z));
                float corner = smoothstep(5.5, 9.8, abs(p.x)) * (1.0 - aisle * 0.65);
                float centerAisleMist = (1.0 - smoothstep(0.52, 0.94, abs(p.x)))
                    * (1.0 - smoothstep(1.25, 1.42, p.y))
                    * (1.0 - smoothstep(4.0, 5.5, p.z));
                half3 night = aged * (half3(0.071, 0.091, 0.154) * lerp(1.0, 0.53, corner)
                    + stage * half3(0.131, 0.103, 0.086)
                    + aisle * half3(0.17, 0.14, 0.09));

                // A room-wide haze plus a soft layer that follows the floor and stage.
                float floorHeight = min(1.26, 0.08 + max(0.0, 3.8 - p.z) * 0.092);
                float stageDeck = smoothstep(5.85, 6.15, p.z);
                floorHeight = lerp(floorHeight, 0.75, stageDeck);
                const float layerHeight = 1.25;
                float eyeHeight = GetCameraPositionWS().y - floorHeight;
                float surfaceHeight = p.y - floorHeight;
                float lower = min(eyeHeight, surfaceHeight);
                float upper = max(eyeHeight, surfaceHeight);
                float span = upper - lower;
                float lowMist = (MistIntegral(upper, layerHeight) - MistIntegral(lower, layerHeight))
                    / max(span, 0.001);
                if (span < 0.001)
                    lowMist = saturate(1.0 - lower / layerHeight);
                float viewDepth = max(i.eyeDepth - 0.25, 0.0);
                float lowMistDensity = 0.063 + centerAisleMist * 0.034;
                float mist = 1.0 - exp2(-viewDepth * (0.020 + lowMist * lowMistDensity));
                half3 mistColor = half3(0.016, 0.014, 0.032);
                return half4(lerp(night, mistColor, mist), i.color.a);
            }
            ENDHLSL
        }
    }
}
