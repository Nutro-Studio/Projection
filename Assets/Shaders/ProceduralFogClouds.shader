Shader "Projection/ProceduralFogClouds"
{
    Properties
    {
        _CloudNoiseTex ("Cloud Noise (Tileable)", 2D) = "gray" {}
        _CloudLightColor ("Cloud Lit Color", Color) = (0.95, 0.96, 0.99, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.56, 0.65, 0.78, 1)
        _NoiseScale ("Cloud Scale", Float) = 0.032
        _WindSpeed ("Wind Speed", Vector) = (0.014, 0.006, 0, 0)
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

            TEXTURE2D(_CloudNoiseTex);
            SAMPLER(sampler_CloudNoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _CloudLightColor;
                half4 _CloudShadowColor;
                float _NoiseScale;
                float4 _WindSpeed;
                float _Density;
            CBUFFER_END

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
                float2 drift = _Time.y * _WindSpeed.xy;
                float2 uv = IN.worldXY * _NoiseScale + drift;

                half4 warpSample = SAMPLE_TEXTURE2D(_CloudNoiseTex, sampler_CloudNoiseTex, uv * 0.65 + drift * 0.35);
                float2 warp = (warpSample.ba - 0.5) * 0.28;

                half4 cloudSample = SAMPLE_TEXTURE2D(_CloudNoiseTex, sampler_CloudNoiseTex, uv + warp);
                half4 litSample = SAMPLE_TEXTURE2D(_CloudNoiseTex, sampler_CloudNoiseTex, uv + warp + float2(-0.024, 0.024));

                float height = saturate((cloudSample.r * 0.68 + cloudSample.g * 0.32) * _Density);
                float litHeight = saturate((litSample.r * 0.68 + litSample.g * 0.32) * _Density);

                float slope = saturate((height - litHeight) * 2.6 + 0.52);
                float shadeFactor = saturate(height * 0.55 + slope * 0.45);

                half3 cloudRgb = lerp(_CloudShadowColor.rgb, _CloudLightColor.rgb, (half)shadeFactor);

                float puffEdge = smoothstep(0.12, 0.88, (float)IN.edgeFade + (height - 0.48) * 0.75);
                float outerThickness = lerp(0.86, 0.98, smoothstep(0.25, 0.85, height));
                half alpha = (half)(puffEdge * outerThickness);

                return half4(cloudRgb, alpha);
            }
            ENDHLSL
        }
    }
}
