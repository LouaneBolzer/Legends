Shader "Custom/BrokenGlassURP"
{
    Properties
    {
        _BaseColor ("Dusty Glass Tint", Color) = (0.14, 0.15, 0.14, 1)
        _GlassTex ("Glass Cracks & Grime (R=Dust, G=Cracks, B=ShatterHole)", 2D) = "gray" {}
        _WorldScale ("World Pattern Scale", Float) = 0.45
        _Smoothness ("Dusty Smoothness", Range(0.0, 1.0)) = 0.28
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Back
        ZWrite On

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_GlassTex);
            SAMPLER(sampler_GlassTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _GlassTex_ST;
                float _WorldScale;
                half _Smoothness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                output.fogFactor = (half)ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 n = normalize(input.normalWS);
                float3 absN = abs(n);
                float2 uv = (absN.x > absN.z) ? input.positionWS.zy : input.positionWS.xy;

                half3 g = SAMPLE_TEXTURE2D(_GlassTex, sampler_GlassTex, uv * _WorldScale).rgb;
                half dust = g.r;      // dusty grime
                half crack = g.g;     // bright pale crack lines (1 = crack)
                half brokenHole = g.b; // pitch black shattered interior void (1 = broken hole)

                half3 albedo = lerp(_BaseColor.rgb * 0.55h, _BaseColor.rgb * 1.35h, dust);
                // Bright moonlight-catching fracture edges
                albedo = lerp(albedo, half3(0.45h, 0.48h, 0.52h), crack * 0.80h);
                // Pitch-black shattered openings
                albedo = lerp(albedo, half3(0.005h, 0.006h, 0.008h), brokenHole);

                InputData lightingInput = (InputData)0;
                lightingInput.positionWS = input.positionWS;
                lightingInput.normalWS = n;
                lightingInput.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    lightingInput.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                lightingInput.bakedGI = SampleSH(n);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0h;
                surfaceData.smoothness = _Smoothness * (1.0h - dust * 0.7h) * (1.0h - brokenHole);
                surfaceData.occlusion = 1.0h - brokenHole * 0.8h;

                half4 color = UniversalFragmentPBR(lightingInput, surfaceData);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
