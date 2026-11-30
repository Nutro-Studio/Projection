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
            CBUFFER_END

            float4 _ProvincePositions[21];

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.worldXY = TransformObjectToWorld(IN.positionOS.xyz).xy;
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

                // Subtle organic perturbation so province borders blend like natural terrain
                float organic = (sin(IN.worldXY.x * 0.85 + IN.worldXY.y * 0.45)
                               + cos(IN.worldXY.y * 0.95 - IN.worldXY.x * 0.35)) * _NoiseStrength;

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

                    float2 delta = IN.worldXY - _ProvincePositions[i].xy;
                    float dist = length(delta);
                    float shifted = max(0.0, dist - _CoreRadius + organic * sin(i * 1.73) * 0.25);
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
