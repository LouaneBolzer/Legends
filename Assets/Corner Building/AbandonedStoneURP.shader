Shader "Custom/AbandonedStoneURP"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.70, 0.63, 0.54, 1)
        _DecayTex ("Decay Map (R=Cracks, G=Drips, B=Moss)", 2D) = "gray" {}
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.10
        _WorldScale ("World Pattern Scale", Float) = 0.22
        _CrackStrength ("Cracks & Grime Strength", Range(0.0, 1.0)) = 0.65
        _DripStrength ("Rain Drip Streaks", Range(0.0, 1.0)) = 0.72
        _MossStrength ("Base Moss Strength", Range(0.0, 1.0)) = 0.78
        _MossHeight ("Moss Climb Height", Float) = 2.6
        _MossColor ("Moss / Damp Tint", Color) = (0.13, 0.19, 0.11, 1)
        _GrimeColor ("Soot / Stain Tint", Color) = (0.14, 0.13, 0.12, 1)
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
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DecayTex);
            SAMPLER(sampler_DecayTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _MossColor;
                half4 _GrimeColor;
                float4 _DecayTex_ST;
                half _Smoothness;
                float _WorldScale;
                half _CrackStrength;
                half _DripStrength;
                half _MossStrength;
                float _MossHeight;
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
                half3  vertexLight : TEXCOORD3;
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

                #ifdef _ADDITIONAL_LIGHTS_VERTEX
                    output.vertexLight = VertexLighting(posInputs.positionWS, output.normalWS);
                #endif

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 n = normalize(input.normalWS);
                float3 absN = abs(n);

                // Dominant-axis planar UV (zero stretching on scaled Unity Cubes, 1 tap for cracks + 1 tap for vertical drips!)
                float2 wallUV;
                if (absN.y > 0.65)
                    wallUV = input.positionWS.xz;
                else if (absN.x > absN.z)
                    wallUV = input.positionWS.zy;
                else
                    wallUV = input.positionWS.xy;

                half3 decay = SAMPLE_TEXTURE2D(_DecayTex, sampler_DecayTex, wallUV * _WorldScale).rgb;
                // Organic rain/soot drip streaks broken up by irregular patches (avoids uniform pinstripes!)
                float2 dripUV = float2((wallUV.x + input.positionWS.x * 0.35 + input.positionWS.z * 0.35) * (_WorldScale * 0.85), input.positionWS.y * 0.055 + decay.r * 0.12);
                half3 dripSample = SAMPLE_TEXTURE2D(_DecayTex, sampler_DecayTex, dripUV).rgb;

                half cracks = decay.r;      // 0 = deep crack/exposed dark concrete, 1 = clean
                half drips = dripSample.g;  // 0 = irregular dark rain stain, 1 = clean
                half mossNoise = decay.b;   // patchy moss mask

                half3 albedo = _BaseColor.rgb;

                // Aged peeling plaster patches & cracks
                half stainMask = saturate((1.0h - cracks) * _CrackStrength);
                albedo = lerp(albedo, _GrimeColor.rgb, stainMask * 0.82h);

                // Irregular rain/soot streaks modulated by wall blotches
                half dripMask = saturate((1.0h - drips) * _DripStrength) * lerp(0.45h, 1.0h, 1.0h - cracks) * (1.0h - step(0.75h, (half)absN.y));
                albedo = lerp(albedo, _GrimeColor.rgb * 0.78h, dripMask * 0.72h);

                // Dampness & creeping moss near ground level (y = 0.._MossHeight) + pooled on horizontal ledges
                half heightFade = 1.0h - saturate((half)(input.positionWS.y / max(_MossHeight, 0.1)));
                half ledgeMoss = saturate((half)absN.y) * 0.45h;
                half mossMask = saturate((heightFade * 0.85h + ledgeMoss) * mossNoise * _MossStrength * 1.6h);
                albedo = lerp(albedo, _MossColor.rgb, mossMask);

                // Lightweight URP Forward Lighting (MainLight + AdditionalLights for Entrance Streetlights)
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
                surfaceData.smoothness = _Smoothness * cracks;
                surfaceData.occlusion = lerp(0.55h, 1.0h, cracks * drips);

                half4 color = UniversalFragmentPBR(lightingInput, surfaceData);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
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
