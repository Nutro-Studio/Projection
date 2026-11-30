Shader "Projection/ProceduralFogClouds"
{
    Properties
    {
        _CloudLightColor ("Cloud Lit Color", Color) = (0.95, 0.96, 0.99, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.56, 0.65, 0.78, 1)
        _NoiseScale ("Cloud Scale", Float) = 0.14
        _WindSpeed ("Wind Speed", Vector) = (0.22, 0.10, 0, 0)
        _Density ("Cloud Density", Range(0.5, 1.5)) = 1.05
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 worldXY : TEXCOORD0;
                half edgeFade : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CloudLightColor;
                half4 _CloudShadowColor;
                float _NoiseScale;
                float4 _WindSpeed;
                float _Density;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float value = 0.0;
                float amp = 0.5;
                float2 shift = float2(37.2, 19.7);

                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    value += amp * ValueNoise(p);
                    p = p * 2.03 + shift;
                    amp *= 0.5;
                }

                return value;
            }

            float SampleCloudHeight(float2 worldPos)
            {
                float2 drift = _Time.y * _WindSpeed.xy;
                float2 p = worldPos * _NoiseScale + drift;

                float warpX = Fbm(p * 0.75 + float2(5.2, 1.3));
                float warpY = Fbm(p * 0.75 + float2(9.1, 4.7));
                float baseCloud = Fbm(p + float2(warpX, warpY) * 1.35);
                float detailPuffs = Fbm(p * 2.1 - drift * 0.6 + float2(warpY, warpX));

                return saturate((baseCloud * 0.68 + detailPuffs * 0.32) * _Density);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.worldXY = TransformObjectToWorld(IN.positionOS.xyz).xy;
                OUT.edgeFade = IN.color.a;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float height = SampleCloudHeight(IN.worldXY);

                // Directional lighting from top-left for billowy Civ V cloud volume
                float litSample = SampleCloudHeight(IN.worldXY + float2(-0.65, 0.65));
                float slope = saturate((height - litSample) * 2.4 + 0.52);
                float shadeFactor = saturate(height * 0.55 + slope * 0.45);

                half3 cloudRgb = lerp(_CloudShadowColor.rgb, _CloudLightColor.rgb, (half)shadeFactor);

                // Billowy dissolve along the coastal padding boundary
                float puffEdge = smoothstep(0.12, 0.88, (float)IN.edgeFade + (height - 0.48) * 0.75);
                float outerThickness = lerp(0.86, 0.98, smoothstep(0.25, 0.85, height));
                half alpha = (half)(puffEdge * outerThickness);

                return half4(cloudRgb, alpha);
            }
            ENDHLSL
        }
    }
}
