Shader "Custom/GhostDancerURP"
{
    Properties
    {
        [MainTexture] _BaseMap("Video Texture", 2D) = "black" {}
        // Quest/Android : video H.264 "empilee" (couleur en haut, alpha en niveaux de gris en bas)
        [Toggle(_PACKED_ALPHA)] _PackedAlpha("Packed Alpha (color top / alpha bottom)", Float) = 0
        // Zone du mesh (UV) occupee par l'image : xy = offset, zw = taille. (0,0,1,1) = tout le mesh.
        _ContentRect("Content Rect (offset xy, size zw)", Vector) = (0, 0, 1, 1)
        [MainColor] _GhostTint("Spectral Tint", Color) = (0.62, 0.90, 1.0, 1.0)
        _RimColor("Aura / Rim Color", Color) = (0.72, 0.96, 1.0, 1.0)
        _GhostOpacity("Ghost Opacity", Range(0.05, 1.0)) = 0.65
        _Desaturate("Desaturate", Range(0.0, 1.0)) = 0.55
        _Brightness("Brightness", Range(0.5, 3.0)) = 1.25
        _RimIntensity("Rim Glow Intensity", Range(0.0, 4.0)) = 1.25
        _HaloOpacity("Outer Aura Opacity", Range(0.0, 1.0)) = 0.22
        _AuraSpread("Aura Spread (Texels)", Range(0.5, 12.0)) = 5.0
        _BottomFade("Feet Mist Fade", Range(0.0, 1.0)) = 0.45
        _BottomFadeRange("Feet Mist Fade Range (UV)", Vector) = (0.22, 0.31, 0, 0)
        _WaveAmplitude("Ethereal Wave Amplitude", Range(0.0, 0.01)) = 0.0018
        _WaveFrequency("Ethereal Wave Frequency", Range(1.0, 40.0)) = 18.0
        _WaveSpeed("Ethereal Wave Speed", Range(0.0, 10.0)) = 2.0
        _FlickerAmount("Shimmer Amount", Range(0.0, 0.4)) = 0.08
        _FlickerSpeed("Shimmer Speed", Range(0.0, 10.0)) = 2.2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "GhostDancerUnlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _PACKED_ALPHA

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float  fogFactor   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            float4 _BaseMap_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _ContentRect;
                float4 _BottomFadeRange;
                half4  _GhostTint;
                half4  _RimColor;
                half   _GhostOpacity;
                half   _Desaturate;
                half   _Brightness;
                half   _RimIntensity;
                half   _HaloOpacity;
                half   _AuraSpread;
                half   _BottomFade;
                float  _WaveAmplitude;
                float  _WaveFrequency;
                float  _WaveSpeed;
                half   _FlickerAmount;
                float  _FlickerSpeed;
            CBUFFER_END

            // En mode packed : moitie haute (v 0.5..1) = couleur, moitie basse (v 0..0.5) = alpha.
            // 'uv' est toujours exprime dans l'espace logique 0..1 de l'image du danseur.
            half4 SampleColor(float2 uv)
            {
            #if defined(_PACKED_ALPHA)
                float halfTexelY = _BaseMap_TexelSize.y * 0.5;
                float2 cuv = float2(uv.x, clamp(0.5 + saturate(uv.y) * 0.5, 0.5 + halfTexelY, 1.0 - halfTexelY));
                return half4(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, cuv).rgb, 1.0h);
            #else
                return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            #endif
            }

            half SampleAlpha(float2 uv)
            {
            #if defined(_PACKED_ALPHA)
                float halfTexelY = _BaseMap_TexelSize.y * 0.5;
                float2 auv = float2(uv.x, clamp(saturate(uv.y) * 0.5, halfTexelY, 0.5 - halfTexelY));
                return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, auv).g;
            #else
                return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
            #endif
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = posInputs.positionCS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                // Gentle ethereal mist ripple along X
                uv.x += sin(uv.y * _WaveFrequency - _Time.y * _WaveSpeed) * _WaveAmplitude;

                // Mesh UV -> UV de l'image (equivalent du letterbox fait auparavant par la RenderTexture)
                uv = (uv - _ContentRect.xy) / max(_ContentRect.zw, 1e-4);
                half insideRect = (half)(all(uv >= 0.0) && all(uv <= 1.0));

                half4 tex = SampleColor(uv);
                tex.a = SampleAlpha(uv);

                // 4 diagonal neighbor taps (inner + outer ring) for soft misty aura on mobile VR
                float2 texel = _BaseMap_TexelSize.xy;
            #if defined(_PACKED_ALPHA)
                texel.y *= 2.0; // chaque moitie n'occupe que la moitie de la hauteur de la texture
            #endif
                float2 off1 = texel * (_AuraSpread * 0.45);
                float2 off2 = texel * _AuraSpread;
                half a1 = SampleAlpha(uv + float2( off1.x,  off1.y));
                half a2 = SampleAlpha(uv + float2(-off1.x,  off1.y));
            #if defined(SHADER_API_MOBILE)
                half avgAlpha = (a1 + a2) * 0.5h;
                half minAlpha = min(a1, a2);
            #else
                half a3 = SampleAlpha(uv + float2( off2.x, -off2.y));
                half a4 = SampleAlpha(uv + float2(-off2.x, -off2.y));
                half a5 = SampleAlpha(uv + float2( off2.x,  off2.y));
                half a6 = SampleAlpha(uv + float2(-off2.x,  off2.y));

                half avgAlpha = (a1 + a2 + a3 + a4 + a5 + a6) / 6.0h;
                half minAlpha = min(min(a1, a2), min(a3, a4));

            #endif

                half innerEdge = saturate((tex.a - minAlpha) * 0.85h);
                half outerHalo = saturate(avgAlpha - tex.a);
                outerHalo = smoothstep(0.02h, 0.75h, outerHalo);

                // Partial desaturation + cool spectral tint
                half lum = dot(tex.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                half3 desaturated = lerp(tex.rgb, lum.xxx, _Desaturate);
                half3 spectralCol = desaturated * _GhostTint.rgb * _Brightness;

                // Add luminous silhouette rim
                half3 rimGlow = _RimColor.rgb * _RimIntensity;
                half3 bodyCol = spectralCol + rimGlow * innerEdge;
                half3 haloCol = rimGlow * 0.75h;
                half3 finalRGB = lerp(haloCol, bodyCol, saturate(tex.a * 1.5h));

                // Subtle vertical shimmer and a soft mist fade near the feet.
                half pulse = 1.0h - _FlickerAmount * (0.5h + 0.5h * sin(_Time.y * _FlickerSpeed + input.uv.y * 8.0h));
                half footMask = smoothstep(_BottomFadeRange.x, _BottomFadeRange.y, input.uv.y);
                half bottomMask = lerp(1.0h, footMask, _BottomFade);

                half bodyAlpha = tex.a * _GhostOpacity;
                half haloAlpha = outerHalo * _HaloOpacity;
                half finalAlpha = max(bodyAlpha, haloAlpha) * bottomMask * pulse * insideRect;

                finalRGB = MixFog(finalRGB, input.fogFactor);
                return half4(finalRGB, saturate(finalAlpha));
            }
            ENDHLSL
        }
    }
}
