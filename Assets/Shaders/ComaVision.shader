// Full-screen "coma" vision: swimming image, double vision, radial smear,
// closing eyelids and a white revival flash.
// Driven by ComaFlashbackEvent through ComaVisionPass; never used by scene materials.
Shader "Hidden/EscapeOf/ComaVision"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "ComaVision"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            #define SMEAR_SAMPLES 8

            float _ComaTime;
            float _ComaIntensity;
            float _ComaBeat;
            float _ComaSwim;
            float _ComaDoubleVision;
            float _ComaEyeOpen;
            float _ComaWhite;

            half3 SampleScene(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 screenUv = input.texcoord;
                float2 centered = screenUv - 0.5;
                float t = _ComaTime;

                // The world swims: two slow waves per axis, never quite repeating
                float2 wave;
                wave.x = sin(screenUv.y * 7.0 + t * 1.9) * 0.012 + sin(screenUv.y * 16.0 - t * 2.7) * 0.004;
                wave.y = sin(screenUv.x * 5.5 + t * 1.6) * 0.010 + sin(screenUv.x * 13.0 + t * 2.3) * 0.003;
                wave *= _ComaSwim * _ComaIntensity;

                // Slight permanent push-in hides the borders the waves would expose
                float zoom = 1.0 - _ComaIntensity * (0.05 + 0.04 * _ComaBeat);
                float2 p = centered * zoom + wave;

                // The eyes lose convergence: two images drift apart
                float2 ghost = float2(cos(t * 0.9), 0.45 * sin(t * 1.3))
                             * _ComaDoubleVision * _ComaIntensity * (0.6 + 0.8 * _ComaBeat);

                float smear = _ComaIntensity * (0.05 + 0.10 * _ComaBeat);
                half3 color = 0;
                for (int i = 0; i < SMEAR_SAMPLES; i++)
                {
                    float2 q = p * (1.0 - smear * (i / (float)SMEAR_SAMPLES)) + 0.5;
                    color += SampleScene(q + ghost) * 0.55 + SampleScene(q - ghost) * 0.45;
                }
                color /= SMEAR_SAMPLES;

                // Curved eyelids closing from the top and the bottom
                float lidEdge = lerp(-0.1, 0.98, _ComaEyeOpen) - centered.x * centered.x * 0.6;
                float lids = smoothstep(lidEdge - 0.18, lidEdge, abs(centered.y));
                color *= 1.0 - lids;

                color = lerp(color, half3(0.93, 0.97, 1.0), _ComaWhite);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
