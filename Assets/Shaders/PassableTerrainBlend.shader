Shader "Projection/PassableTerrainBlend"
{
    Properties
    {
        _Color ("Tint", Color) = (0.78, 0.82, 0.74, 1)
        _TextureScale ("Texture Scale", Float) = 0.22
        _CoreRadius ("Province Core Radius", Float) = 2.2
        _BlendFalloff ("Blend Falloff", Float) = 5.5
        _NoiseStrength ("Border Noise", Float) = 1.4
        _ProvinceCount ("Province Count", Int) = 0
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
            };

            TEXTURE2D_ARRAY(_TerrainTexArray);
            SAMPLER(sampler_TerrainTexArray);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _TextureScale;
                float _CoreRadius;
                float _BlendFalloff;
                float _NoiseStrength;
                int _ProvinceCount;
                float4 _BakeBounds; // xy = minXY, zw = sizeXY
                float _UseBakeUv;
            CBUFFER_END

            float4 _ProvincePositions[21];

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

            float BorderFbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.55;
                float2 shift = float2(19.3, 41.7);
                for (int k = 0; k < 3; k++)
                {
                    v += amp * (ValueNoise(p) - 0.5);
                    p = p * 2.15 + shift;
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.worldXY = _UseBakeUv > 0.5
                    ? (_BakeBounds.xy + IN.uv * _BakeBounds.zw)
                    : TransformObjectToWorld(IN.positionOS.xyz).xy;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                if (_ProvinceCount <= 0)
                {
                    return _Color;
                }

                float2 uv = IN.worldXY * _TextureScale;
                float falloff = max(0.5, _BlendFalloff);

                // Low-frequency domain warp so province terrain regions bend into sweeping curves instead of straight Voronoi edges
                float2 macroWarp = float2(
                    BorderFbm(IN.worldXY * 0.075 + float2(7.1, 13.7)),
                    BorderFbm(IN.worldXY * 0.075 + float2(43.2, 19.4))
                ) * 5.0;
                float2 warpedXY = IN.worldXY + macroWarp;

                // Multi-octave fBm perturbation so province blend borders form natural bays and peninsulas
                float borderNoise = (BorderFbm(IN.worldXY * 0.22) * 1.4 + BorderFbm(IN.worldXY * 0.65)) * _NoiseStrength;

                float weights[21];
                float totalWeight = 0.0;

                [unroll]
                for (int i = 0; i < 21; i++)
                {
                    if (i >= _ProvinceCount)
                    {
                        weights[i] = 0.0;
                        continue;
                    }

                    float2 delta = warpedXY - _ProvincePositions[i].xy;
                    float dist = length(delta);
                    float perProvinceWave = (ValueNoise(warpedXY * 0.85 + float2(i * 3.1, i * 1.7)) - 0.5) * _NoiseStrength;
                    float shifted = max(0.0, dist - _CoreRadius + (borderNoise * 0.55 + perProvinceWave * 0.65));
                    float w = exp(-(shifted * shifted) / falloff);
                    weights[i] = w;
                    totalWeight += w;
                }

                half3 blendedRgb = half3(0, 0, 0);
                float invTotal = totalWeight > 1e-5 ? (1.0 / totalWeight) : 0.0;

                [unroll]
                for (int j = 0; j < 21; j++)
                {
                    if (j >= _ProvinceCount) break;

                    float w = weights[j] * invTotal;
                    if (w > 0.004)
                    {
                        half4 texCol = SAMPLE_TEXTURE2D_ARRAY(_TerrainTexArray, sampler_TerrainTexArray, uv, j);
                        blendedRgb += texCol.rgb * (half)w;
                    }
                }

                return half4(blendedRgb * _Color.rgb, _Color.a);
            }
            ENDHLSL
        }
    }
}
