Shader "Projection/ProceduralWaterWaves"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Water Color", Color) = (0.16, 0.72, 0.80, 1)
        _CrestColor ("Wave Crest Color", Color) = (0.58, 0.92, 0.96, 1)
        _TroughColor ("Wave Trough Color", Color) = (0.08, 0.44, 0.56, 1)
        _TextureScale ("Texture Scale", Float) = 0.15
        _IsLake ("Is Lake (1=Lake, 0=Ocean)", Float) = 0
        _WaveSpeed ("Wave Speed", Float) = 1.0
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
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 worldXY : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _CrestColor;
                half4 _TroughColor;
                float _TextureScale;
                float _IsLake;
                float _WaveSpeed;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.worldXY = TransformObjectToWorld(IN.positionOS.xyz).xy;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float2 p = IN.worldXY;

                half3 baseRgb = _Color.rgb;
                float2 uvDistort = float2(0.0, 0.0);
                half3 finalRgb = baseRgb;

                if (_IsLake > 0.5)
                {
                    // Sheltered inland lakes: slow, small-scale multi-directional ripples & soft caustics
                    float r1 = sin(p.x * 2.2 + p.y * 1.4 + t * 1.15);
                    float r2 = sin(p.x * -1.7 + p.y * 2.5 - t * 0.90);
                    float shimmer = ValueNoise(p * 1.15 + float2(t * 0.25, -t * 0.18));

                    float ripple = (r1 * 0.4 + r2 * 0.4 + (shimmer - 0.5) * 0.8);
                    uvDistort = float2(r1, r2) * 0.015;

                    half4 texCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + uvDistort);
                    baseRgb *= texCol.rgb;

                    float highlight = smoothstep(0.35, 0.95, ripple);
                    float shadow = smoothstep(-0.2, -0.9, ripple);

                    finalRgb = lerp(baseRgb, _TroughColor.rgb, (half)(shadow * 0.22));
                    finalRgb = lerp(finalRgb, _CrestColor.rgb, (half)(highlight * 0.30));
                }
                else
                {
                    // Outer ocean: broad directional rolling swells + secondary cross-waves + foam crests
                    float warp = ValueNoise(p * 0.22 + float2(t * 0.15, t * 0.08)) * 2.2;
                    float swell1 = sin(dot(p, float2(0.75, 0.66)) * 0.85 + warp - t * 1.45);
                    float swell2 = sin(dot(p, float2(-0.45, 0.89)) * 1.25 - warp * 0.5 - t * 1.05);
                    float chop = ValueNoise(p * 0.85 - float2(t * 0.35, t * 0.25));

                    float waveHeight = swell1 * 0.52 + swell2 * 0.30 + (chop - 0.5) * 0.55;
                    uvDistort = float2(swell1, swell2) * 0.035;

                    half4 texCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + uvDistort);
                    baseRgb *= texCol.rgb;

                    float trough = smoothstep(0.0, -0.85, waveHeight);
                    float crest = smoothstep(0.15, 0.85, waveHeight);
                    float foam = smoothstep(0.68, 0.92, waveHeight);

                    finalRgb = lerp(baseRgb, _TroughColor.rgb, (half)(trough * 0.45));
                    finalRgb = lerp(finalRgb, _CrestColor.rgb, (half)(crest * 0.42));
                    finalRgb = lerp(finalRgb, half3(0.92, 0.98, 1.0), (half)(foam * 0.48));
                }

                return half4(finalRgb, _Color.a);
            }
            ENDHLSL
        }
    }
}
