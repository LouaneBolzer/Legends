Shader "Scene/Doorway Mist"
{
    Properties
    {
        _MistColor ("Moonlit Mist Color", Color) = (0.176, 0.150, 0.198, 1)
        _Density ("Density", Range(0, 2)) = 1
        _NoiseTex ("Mist Noise (R=Banks, G=Wisps)", 2D) = "gray" {}
        _LayerScale ("Layer Density Compensation", Range(0.5, 5.0)) = 2.6
    }
    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Name "DoorwayMistURP"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _MistColor;
                float4 _NoiseTex_ST;
                half _Density;
                half _LayerScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 worldWS    : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                o.worldWS = posInputs.positionWS;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 p = i.worldWS.xz;
                float h = i.worldWS.y;

                // Animated world-space flow using tileable noise texture (zero ALU noise loops for Quest 3S)
                float2 drift = _Time.y * float2(0.13, -0.075);
                float2 flow = p - drift + h * float2(0.87, -0.48);

                half2 n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flow * 0.022 + 0.17).rg;
                half2 n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, flow * float2(0.055, 0.082) - drift * 0.04 + 0.43).rg;

                half bank = n1.r;
                half billows = n2.r;
                half wisps = n2.g;
                half cloud = bank * 0.55h + billows * 0.31h + wisps * 0.14h;
                half density = smoothstep(0.12h, 0.76h, cloud);

                // The doorway is at (6.1, -6.1). Keep a clearer lane leading out from the entrance.
                float2 fromDoor = p - float2(6.1, -6.1);
                float along = dot(fromDoor, float2(0.707107, -0.707107));
                float across = abs(dot(fromDoor, float2(0.707107, 0.707107)));
                float laneWidth = 1.45 + 0.27 * (n1.g - 0.5);
                float lane = (1.0 - smoothstep(laneWidth * 0.58, laneWidth + 1.18, across))
                    * smoothstep(-1.15, 0.14, along)
                    * (1.0 - smoothstep(23.0, 39.0, along));
                float laneDensity = lerp(1.0, 0.085, lane);

                // Ease the mist out inside the building shell, along the west road, and at the outer perimeter.
                float shell = max(max(-p.x - 12.0, p.x - 8.0), max(-p.y - 8.0, p.y - 9.0));
                shell = max(shell, (p.x - p.y - 12.2) * 0.707107);
                float outside = lerp(0.13, 1.0, smoothstep(-0.75, 0.55, shell));
                float roadClear = smoothstep(-24.0, -22.5, p.x) * (1.0 - smoothstep(-17.0, -15.5, p.x));
                float roadDensity = lerp(1.0, 0.28, roadClear);
                float extent = 1.0 - smoothstep(35.0, 46.0, length(p - float2(1.0, -3.0)) + 2.4 * (bank - 0.5));
                float height = exp(-max(0.0, h) * 0.67) * (1.0 - smoothstep(1.60, 2.31, h));

                float viewDistance = distance(GetCameraPositionWS(), i.worldWS);
                float nearFade = smoothstep(0.17, 1.25, viewDistance);

                half alpha = (_Density * _LayerScale * (0.055h + 0.27h * density))
                    * (half)(height * extent * laneDensity * roadDensity * outside * nearFade);

                half3 col = _MistColor.rgb * lerp(0.73h, 1.13h, cloud);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
