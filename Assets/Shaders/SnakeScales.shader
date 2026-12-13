// Procedural snake skin for a torus "snake body" (SM_SnakeRing).
// - Overlapping shingle scales (head-side scale lies on top of the tail-side one)
// - Per-scale tint variation, soft albino patches, dark grimy gaps
// - Height-derived normals, gap occlusion, glossy scales
// - Object-space lateral undulation (integer wave count keeps the ring seamless)
// - Screen-space dithered fade (_Fade) for appear/disappear without transparency sorting
Shader "Custom/SnakeScales"
{
    Properties
    {
        [Header(Colors)]
        _BaseColor ("Scale Color", Color) = (0.93, 0.91, 0.86, 1)
        _TintColor ("Scale Tint Variation", Color) = (0.82, 0.78, 0.66, 1)
        _GapColor ("Gap Color", Color) = (0.42, 0.40, 0.36, 1)
        _PatchColor ("Patch Color", Color) = (0.86, 0.79, 0.60, 1)
        _PatchStrength ("Patch Strength", Range(0, 1)) = 0.45
        _PatchFrequency ("Patch Count Along Ring (integer)", Float) = 18

        [Header(Scales)]
        _ScalesAlong ("Scales Along Ring (even integer)", Float) = 290
        _ScalesAround ("Scales Around Body (integer)", Float) = 30
        _ScaleWidth ("Scale Width", Range(0.3, 1)) = 0.56
        _ScaleLength ("Scale Length", Range(0.5, 3)) = 2.2
        _ScaleRoundness ("Tail Edge Roundness", Range(1, 3)) = 1.25
        _GapWidth ("Gap Width", Range(0.01, 0.4)) = 0.06
        [ToggleUI] _SwapUV ("Swap UV Axes", Float) = 0
        [ToggleUI] _FlipDirection ("Flip Scale Direction", Float) = 0

        [Header(Surface)]
        _NormalStrength ("Normal Strength", Range(0, 4)) = 0.6
        _ScaleSmoothness ("Scale Smoothness", Range(0, 1)) = 0.62
        _GapSmoothness ("Gap Smoothness", Range(0, 1)) = 0.12
        _GapOcclusion ("Gap Occlusion", Range(0, 1)) = 0.65

        [Header(Crawl)]
        _CrawlSpeed ("Crawl Speed (rings per second, sign = direction)", Float) = 0.02

        [Header(Undulation)]
        _WaveAmplitude ("Wave Amplitude (object units)", Float) = 0.03
        _WaveCount ("Waves Per Ring (integer)", Float) = 7
        _WaveSpeed ("Wave Speed (0 = body slides through static bends)", Float) = 0

        [Header(Fade)]
        _Fade ("Fade (dithered)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "AlphaTest"
        }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _TintColor;
            half4 _GapColor;
            half4 _PatchColor;
            float _PatchStrength;
            float _PatchFrequency;
            float _ScalesAlong;
            float _ScalesAround;
            float _ScaleWidth;
            float _ScaleLength;
            float _ScaleRoundness;
            float _GapWidth;
            float _SwapUV;
            float _FlipDirection;
            float _NormalStrength;
            float _ScaleSmoothness;
            float _GapSmoothness;
            float _GapOcclusion;
            float _CrawlSpeed;
            float _WaveAmplitude;
            float _WaveCount;
            float _WaveSpeed;
            float _Fade;
        CBUFFER_END

        static const float TWO_PI_CONST = 6.28318530718;
        static const float FULLY_VISIBLE_THRESHOLD = 0.999;
        static const float NORMAL_SAMPLE_OFFSET = 0.035; // in scale units

        // Lateral (radial, in the ring plane) body undulation. Integer wave count keeps it seamless.
        float3 ApplyUndulation(float3 positionOS)
        {
            float ringAngle = atan2(positionOS.z, positionOS.x);
            float2 radialDirection = normalize(positionOS.xz + float2(1e-5, 0));
            float offset = _WaveAmplitude * sin(ringAngle * round(_WaveCount) + _Time.y * _WaveSpeed);
            positionOS.xz += radialDirection * offset;
            return positionOS;
        }

        // Screen-space dither so the opaque body can fade in/out without sorting issues.
        void ApplyDitherFade(float4 positionCS)
        {
            if (_Fade >= FULLY_VISIBLE_THRESHOLD) return;
            float2 pixel = floor(positionCS.xy);
            float threshold = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
            clip(_Fade - threshold - 0.001);
        }
        ENDHLSL

        // ─────────────────────────────────────────────────────────────────────
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 positionWS  : TEXCOORD2;
                float  fogFactor   : TEXCOORD3;
                float3 tangentWS   : TEXCOORD4;
                float3 bitangentWS : TEXCOORD5;
            };

            static const float FRONT_ROUNDNESS = 2.2;
            static const float DOME_BEVEL = 0.45;

            struct ScaleSample
            {
                float  height;   // 0 in gaps, ~1 at scale crown
                float  coverage; // 0 in gaps, 1 inside a scale (soft edge)
                float2 cellId;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Periodic value noise (period = lattice size) for seamless large patches.
            float PeriodicValueNoise(float2 p, float2 period)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(fmod(i,                  period));
                float b = Hash21(fmod(i + float2(1, 0),   period));
                float c = Hash21(fmod(i + float2(0, 1),   period));
                float d = Hash21(fmod(i + float2(1, 1),   period));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Fraction of the ring the body has slid forward. frac keeps precision; integer scale counts keep it seamless.
            float CrawlOffset()
            {
                return frac(_Time.y * _CrawlSpeed);
            }

            // Converts mesh UV into scale space: x = along the body (towards head), y = around the body.
            // The skin scrolls towards the head instead of rotating the mesh.
            float2 UVToScaleSpace(float2 uv)
            {
                float2 axes = _SwapUV > 0.5 ? uv.yx : uv.xy;
                float direction = _FlipDirection > 0.5 ? -1.0 : 1.0;
                axes.x -= CrawlOffset() * direction;
                return float2(axes.x * round(_ScalesAlong) * direction, axes.y * round(_ScalesAround));
            }

            // Staggered shingle scales. Columns are iterated tail -> head so head-side scales win (lie on top).
            ScaleSample EvaluateScales(float2 scaleSpace)
            {
                ScaleSample result;
                result.height = 0;
                result.coverage = 0;
                result.cellId = float2(0, 0);

                float halfLength = _ScaleLength * 0.5;
                float baseColumn = floor(scaleSpace.x);

                [unroll]
                for (int columnOffset = -1; columnOffset <= 2; columnOffset++)
                {
                    float column = baseColumn + columnOffset;
                    float stagger = 0.5 * abs(fmod(column, 2.0));
                    float centerRow = round(scaleSpace.y - stagger);

                    [unroll]
                    for (int rowOffset = -1; rowOffset <= 1; rowOffset++)
                    {
                        // Scale root sits near the column line, the free edge extends towards the tail (-x).
                        float2 center = float2(column - halfLength + 0.25, centerRow + rowOffset + stagger);
                        float2 delta = scaleSpace - center;
                        float2 normalizedDelta = abs(delta) / float2(halfLength, _ScaleWidth);
                        // Rounded front (hidden under the previous scale), pointed free edge towards the tail.
                        float roundness = delta.x > 0.0 ? FRONT_ROUNDNESS : _ScaleRoundness;
                        float shape = pow(pow(normalizedDelta.x, roundness) + pow(normalizedDelta.y, roundness),
                                          1.0 / roundness);

                        if (shape < 1.0)
                        {
                            float inside = 1.0 - shape;
                            float dome = smoothstep(0.0, DOME_BEVEL, inside);
                            // Free (tail-side) edge is lifted -> visible step onto the scale underneath.
                            float tilt = 0.55 + 0.45 * saturate(0.5 - delta.x / _ScaleLength);
                            float keel = 0.12 * saturate(1.0 - abs(delta.y) / (_ScaleWidth * 0.18)) * inside;

                            result.height = dome * tilt + keel;
                            result.coverage = smoothstep(0.0, _GapWidth, inside);
                            result.cellId = float2(column, centerRow + rowOffset);
                        }
                    }
                }
                return result;
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float3 positionOS = ApplyUndulation(input.positionOS.xyz);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(positionOS);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionHCS = positionInputs.positionCS;
                output.positionWS  = positionInputs.positionWS;
                output.normalWS    = normalInputs.normalWS;
                output.tangentWS   = normalInputs.tangentWS;
                output.bitangentWS = normalInputs.bitangentWS;
                output.uv          = input.uv;
                output.fogFactor   = ComputeFogFactor(positionInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                ApplyDitherFade(input.positionHCS);

                // ── Scales + height-based normal (finite differences in UV space) ──
                float cellsPerU = _SwapUV > 0.5 ? round(_ScalesAround) : round(_ScalesAlong);
                float cellsPerV = _SwapUV > 0.5 ? round(_ScalesAlong)  : round(_ScalesAround);
                float2 offsetU = float2(NORMAL_SAMPLE_OFFSET / cellsPerU, 0);
                float2 offsetV = float2(0, NORMAL_SAMPLE_OFFSET / cellsPerV);

                ScaleSample center = EvaluateScales(UVToScaleSpace(input.uv));
                float heightU = EvaluateScales(UVToScaleSpace(input.uv + offsetU)).height;
                float heightV = EvaluateScales(UVToScaleSpace(input.uv + offsetV)).height;

                float gradientU = (heightU - center.height) / NORMAL_SAMPLE_OFFSET;
                float gradientV = (heightV - center.height) / NORMAL_SAMPLE_OFFSET;
                float3 normalTS = normalize(float3(-gradientU * _NormalStrength * 0.15,
                                                   -gradientV * _NormalStrength * 0.15, 1.0));

                float3x3 tangentToWorld = float3x3(input.tangentWS, input.bitangentWS, input.normalWS);
                float3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));

                // ── Albedo ──
                float along = round(_ScalesAlong);
                float2 wrappedCell = float2(fmod(center.cellId.x + along * 8.0, along), center.cellId.y);
                float scaleRandom = Hash21(wrappedCell);

                half3 scaleColor = lerp(_BaseColor.rgb, _TintColor.rgb, scaleRandom * 0.55);
                scaleColor *= lerp(0.94, 1.04, Hash21(wrappedCell + 17.0));

                float2 ringUV = _SwapUV > 0.5 ? input.uv.yx : input.uv.xy;
                ringUV.x = frac(ringUV.x - CrawlOffset() * (_FlipDirection > 0.5 ? -1.0 : 1.0));
                float patchPeriod = max(1.0, round(_PatchFrequency));
                float patchNoise = PeriodicValueNoise(float2(ringUV.x * patchPeriod, ringUV.y * 3.0), float2(patchPeriod, 3.0));
                patchNoise = smoothstep(0.45, 0.8, patchNoise);
                scaleColor = lerp(scaleColor, _PatchColor.rgb, patchNoise * _PatchStrength);

                // Slightly darker towards the edges of each scale, brighter crown.
                scaleColor *= lerp(0.85, 1.0, saturate(center.height));

                half3 albedo = lerp(_GapColor.rgb, scaleColor, center.coverage);
                float smoothness = lerp(_GapSmoothness, _ScaleSmoothness, center.coverage);
                float occlusion = lerp(1.0 - _GapOcclusion, 1.0, saturate(center.coverage * 0.6 + center.height * 0.4));

                // ── Lighting ──
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif
                inputData.fogCoord = input.fogFactor;
                inputData.vertexLighting = half3(0, 0, 0);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = 0;
                surface.specular = half3(0, 0, 0);
                surface.smoothness = smoothness;
                surface.occlusion = occlusion;
                surface.alpha = 1;

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        // ─────────────────────────────────────────────────────────────────────
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings   { float4 positionHCS : SV_POSITION; };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(ApplyUndulation(input.positionOS.xyz));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionHCS = positionCS;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                ApplyDitherFade(input.positionHCS);
                return 0;
            }
            ENDHLSL
        }

        // ─────────────────────────────────────────────────────────────────────
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings   { float4 positionHCS : SV_POSITION; };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(ApplyUndulation(input.positionOS.xyz));
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                ApplyDitherFade(input.positionHCS);
                return input.positionHCS.z;
            }
            ENDHLSL
        }

        // ─────────────────────────────────────────────────────────────────────
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings   { float4 positionHCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings DepthNormalsVert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(ApplyUndulation(input.positionOS.xyz));
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DepthNormalsFrag(Varyings input) : SV_Target
            {
                ApplyDitherFade(input.positionHCS);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
