Shader "Scene/Perimeter Fog"
{
    Properties
    {
        _FogCenter ("Circle Center (X, Z)", Vector) = (3, -4, 0, 0)
        _Radius ("Clear Radius", Range(12, 45)) = 27
        _FogColor ("Fog Color", Color) = (0.195, 0.168, 0.226, 1)
        _NoiseTex ("Mist Noise (R=Banks, G=Wisps)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-20"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Cull Front
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "PerimeterFogURP"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _FogCenter;
                half4 _FogColor;
                float4 _NoiseTex_ST;
                float _Radius;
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

                const float domeBase = 1.0;
                const float domeHeight = 25.0;

                float3 origin = GetCameraPositionWS();
                float3 toBox = i.worldWS - origin;
                float boxDist = length(toBox);
                float3 ray = toBox / max(boxDist, 1e-4);

                // Stop at first opaque surface (ground/building) using URP stereo-safe depth
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float depth = SampleSceneDepth(screenUV);
                float viewCosine = max(0.015, -TransformWorldToViewDir(ray).z);
                float depthDistance = LinearEyeDepth(depth, _ZBufferParams) / viewCosine;
                float marchLength = min(min(boxDist, depthDistance), 72.0);

                // Moon window & subtle halo (preserved from original look)
                float3 moonDirection = normalize(float3(-0.301, 0.545, 0.783));
                float moonFacing = saturate(dot(ray, moonDirection));
                float moonHalo = pow(moonFacing, 26.0);
                float moonWindow = smoothstep(0.947, 0.988, moonFacing) * smoothstep(0.10, 0.36, ray.y);

                // 2 lightweight tileable noise taps (replaces 28-step raymarch loop for Quest 3S)
                float2 drift = _Time.y * float2(0.13, -0.075);
                float3 midPos = origin + ray * (marchLength * 0.55);
                float3 endPos = origin + ray * marchLength;

                float2 uvMid = (midPos.xz - drift + midPos.y * float2(0.87, -0.48)) * 0.025;
                float2 uvEnd = (endPos.xz - drift * 0.7 + endPos.y * float2(0.35, -0.25)) * 0.018;
                half2 nMid = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvMid).rg;
                half2 nEnd = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uvEnd).rg;

                half banks = lerp(nMid.r, nEnd.r, 0.55h);
                half wisps = lerp(nMid.g, nEnd.g, 0.5h);

                // 1. Analytical exponential ground height-fog integral (exact closed form of exp(-0.44 * y))
                float y0 = max(origin.y, 0.0);
                float k = 0.44;
                float ky = k * ray.y * marchLength;
                float heightIntegral;
                if (abs(ky) < 1e-3)
                {
                    heightIntegral = marchLength * exp(-k * y0);
                }
                else
                {
                    heightIntegral = exp(-k * y0) * (1.0 - exp(-ky)) / (k * ray.y);
                }
                heightIntegral = clamp(heightIntegral, 0.0, marchLength);

                // Clear the doorway lane along the ground
                float2 fromDoor = midPos.xz - float2(6.1, -6.1);
                float along = dot(fromDoor, float2(0.707107, -0.707107));
                float across = abs(dot(fromDoor, float2(0.707107, 0.707107)));
                float lane = (1.0 - smoothstep(0.75, 2.75, across + (wisps - 0.5) * 0.40))
                    * smoothstep(-0.7, 0.4, along)
                    * (1.0 - smoothstep(23.0, 33.0, along))
                    * (1.0 - smoothstep(1.0, 4.1, midPos.y));

                float groundDensity = lerp(0.032, 0.15, smoothstep(0.18, 0.82, banks * 0.70 + wisps * 0.30));
                float groundOpticalDepth = heightIntegral * groundDensity * lerp(1.0, 0.13, lane);

                // 2. Analytical perimeter ring / dome skirt beyond _Radius around _FogCenter
                float2 oXZ = origin.xz - _FogCenter.xy;
                float2 rXZ = ray.xz;
                float rr = dot(rXZ, rXZ);
                float rEnter = _Radius * 0.82;
                float tEnter = marchLength;

                if (length(oXZ) >= rEnter)
                {
                    tEnter = 0.0;
                }
                else if (rr > 1e-5)
                {
                    // Solve |oXZ + t * rXZ|^2 = rEnter^2 for forward intersection
                    float b = dot(oXZ, rXZ);
                    float c = dot(oXZ, oXZ) - rEnter * rEnter;
                    float disc = b * b - rr * c;
                    if (disc > 0.0)
                    {
                        tEnter = min(marchLength, max(0.0, (-b + sqrt(disc)) / rr));
                    }
                }

                float outsideLen = max(0.0, marchLength - tEnter);
                float endRadius = length(endPos.xz - _FogCenter.xy) / _Radius;
                float endHeight = max(0.0, endPos.y - domeBase) / domeHeight;

                float skirtMask = smoothstep(0.80, 1.08, endRadius + (banks - 0.5) * 0.14)
                    * (1.0 - smoothstep(2.0, 10.5 + 3.0 * banks, endPos.y));
                float canopyMask = smoothstep(0.78, 1.02, length(float2(endRadius, endHeight)))
                    * lerp(0.12, 0.025, smoothstep(0.13, 0.60, endHeight));

                float perimeterOpticalDepth = outsideLen * (skirtMask * (0.14 + 0.14 * banks + 0.07 * wisps) + canopyMask * lerp(0.7, 1.35, banks));
                float thinHazeOpticalDepth = marchLength * (0.003 + 0.009 * wisps * banks);

                float totalOpticalDepth = (groundOpticalDepth + perimeterOpticalDepth + thinHazeOpticalDepth) * lerp(1.0, 0.17, moonWindow);
                float alpha = saturate(1.0 - exp(-totalOpticalDepth));

                half3 tint = _FogColor.rgb * (0.74h + 0.43h * banks + 0.12h * wisps)
                    + (half3)(moonHalo * float3(0.0060, 0.0044, 0.0080));

                return half4(tint * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
