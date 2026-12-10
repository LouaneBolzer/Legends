Shader "Theater/Performance Fog"
{
    Properties
    {
        _FogColor ("Fog Color", Color) = (0.105, 0.076, 0.15, 1)
        _Amount ("Fog Amount", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+500" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Cull Front
        ZTest Always
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FogColor;
                half _Amount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                return output;
            }

            float Hash(float3 cell)
            {
                cell = frac(cell * 0.1031);
                cell += dot(cell, cell.yzx + 33.33);
                return frac((cell.x + cell.y) * cell.z);
            }

            float Noise(float3 position)
            {
                float3 cell = floor(position);
                float3 t = frac(position);
                t = t * t * (3 - 2 * t);
                float nearLayer = lerp(
                    lerp(Hash(cell), Hash(cell + float3(1, 0, 0)), t.x),
                    lerp(Hash(cell + float3(0, 1, 0)), Hash(cell + float3(1, 1, 0)), t.x), t.y);
                cell.z += 1;
                float farLayer = lerp(
                    lerp(Hash(cell), Hash(cell + float3(1, 0, 0)), t.x),
                    lerp(Hash(cell + float3(0, 1, 0)), Hash(cell + float3(1, 1, 0)), t.x), t.y);
                return lerp(nearLayer, farLayer, t.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 eye = GetCameraPositionWS();
                float3 ray = normalize(input.positionWS - eye);
                float3 drift = _Time.y * float3(0.13, 0.025, -0.07);
                // Sample two depths in world space so the banks drift through the room as the player turns.
                half banks = Noise((eye + ray * 3.8 - drift) * float3(0.65, 1.15, 0.65));
                half wisps = Noise((eye + ray * 1.6 + drift * 0.6) * float3(1.3, 2.4, 1.3));
                half cloud = lerp(banks, wisps, 0.3h);
                half alpha = lerp(_Amount * lerp(0.25h, 0.9h, cloud), 1.0h, smoothstep(0.55h, 1.0h, _Amount));
                return half4(_FogColor.rgb * lerp(0.75h, 1.65h, cloud), alpha);
            }
            ENDHLSL
        }
    }
}
