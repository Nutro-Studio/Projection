Shader "Projection/PlayerRealmBorders"
{
    Properties
    {
        _CoreRadius ("Province Core Radius", Float) = 2.2
        _NoiseStrength ("Border Noise", Float) = 1.4
        _SolidWidth ("Solid Border Width", Float) = 0.22
        _GradientWidth ("Gradient Width", Float) = 1.15
        _GradientAlpha ("Gradient Max Alpha", Range(0, 1)) = 0.52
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

        Blend Off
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

            TEXTURE2D(_ShoreSdfTex);
            SAMPLER(sampler_ShoreSdfTex);

            CBUFFER_START(UnityPerMaterial)
                float _CoreRadius;
                float _NoiseStrength;
                float _SolidWidth;
                float _GradientWidth;
                float _GradientAlpha;
                int _ProvinceCount;
                float4 _SdfBounds; // xy = minXY, zw = 1 / sizeXY
                float4 _BakeBounds; // xy = minXY, zw = sizeXY
                float _UseBakeUv;
            CBUFFER_END

            float4 _ProvincePositions[21];
            float _ProvinceOwners[21];
            float4 _PlayerBorderColors[10];
            float4 _PlayerFillColors[10];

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
                    return half4(0, 0, 0, 0);
                }

                float2 sdfUv = (IN.worldXY - _SdfBounds.xy) * _SdfBounds.zw;
                float2 shoreSdf = SAMPLE_TEXTURE2D(_ShoreSdfTex, sampler_ShoreSdfTex, sdfUv).rg;
                float activeShoreDist = shoreSdf.r;
                float landMaskDist = shoreSdf.g;

                // Keep borders strictly on passable land (never inside lakes or outer ocean)
                if (landMaskDist < 0.0)
                {
                    return half4(0, 0, 0, 0);
                }

                // Match PassableTerrainBlend domain warp so realm borders bend along the exact same sweeping curves
                float2 macroWarp = float2(
                    BorderFbm(IN.worldXY * 0.075 + float2(7.1, 13.7)),
                    BorderFbm(IN.worldXY * 0.075 + float2(43.2, 19.4))
                ) * 5.0;
                float2 warpedXY = IN.worldXY + macroWarp;

                float borderNoise = (BorderFbm(IN.worldXY * 0.22) * 1.4 + BorderFbm(IN.worldXY * 0.65)) * _NoiseStrength;
                float d[21];
                int bestIdx = 0;
                float dBest = 1e9;

                [unroll]
                for (int i = 0; i < 21; i++)
                {
                    if (i >= _ProvinceCount)
                    {
                        d[i] = 1e9;
                        continue;
                    }

                    float dist = length(warpedXY - _ProvincePositions[i].xy);
                    float perProvinceWave = (ValueNoise(warpedXY * 0.85 + float2(i * 3.1, i * 1.7)) - 0.5) * _NoiseStrength;
                    float metric = max(0.0, dist - _CoreRadius + (borderNoise * 0.55 + perProvinceWave * 0.65));
                    d[i] = metric;

                    if (metric < dBest)
                    {
                        dBest = metric;
                        bestIdx = i;
                    }
                }

                int owner = (int)round(_ProvinceOwners[bestIdx]);
                if (owner <= 0)
                {
                    return half4(0, 0, 0, 0);
                }

                // Distance to nearest foreign (or neutral) province territory
                float dForeign = 1e9;
                [unroll]
                for (int j = 0; j < 21; j++)
                {
                    if (j >= _ProvinceCount) break;
                    int otherOwner = (int)round(_ProvinceOwners[j]);
                    if (otherOwner != owner && d[j] < dForeign)
                    {
                        dForeign = d[j];
                    }
                }

                float distToForeign = 0.5 * (dForeign - dBest);
                float distToEdge = min(distToForeign, activeShoreDist);

                float totalReach = _SolidWidth + _GradientWidth;
                if (distToEdge > totalReach + 0.05)
                {
                    return half4(0, 0, 0, 0);
                }

                int colorIdx = clamp(owner, 1, 9);
                half3 solidCol = (half3)_PlayerBorderColors[colorIdx].rgb;
                half3 gradCol = (half3)_PlayerFillColors[colorIdx].rgb;

                // Anti-aliased solid border line on the outer edge of the player's realm
                float solidMask = smoothstep(_SolidWidth + 0.035, _SolidWidth - 0.025, distToEdge);

                // Complementary color gradient fading inward from the solid line
                float gradT = saturate((distToEdge - _SolidWidth) / max(0.05, _GradientWidth));
                float gradAlpha = pow(1.0 - gradT, 1.6) * _GradientAlpha;

                half3 outRgb = lerp(gradCol, solidCol, (half)solidMask);
                half outAlpha = (half)max(solidMask, gradAlpha);

                return half4(outRgb, outAlpha);
            }
            ENDHLSL
        }
    }
}
