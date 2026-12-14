Shader "Custom/PortalLightRays"
{
    // Volumetric-looking light shafts spilling out of the portal mouth into the room.
    // Rendered on an open cone (PortalHazeMesh) whose narrow end sits at the mouth.
    // UV: x wraps around the axis, y = distance from the mouth (0) to the far end (1).
    // Additive; soft-faded against scene depth, near the camera and along the length.
    Properties
    {
        [Header(Rays)]
        [HDR] _Color        ("Ray Color",              Color) = (0.55, 0.65, 0.9, 1)
        _Intensity          ("Intensity",              Range(0, 4)) = 0.6
        _RayScale           ("Ray Frequency",          Float) = 7
        _RaySharpness       ("Ray Sharpness",          Range(0.5, 8)) = 2.6
        _RayDrift           ("Ray Shimmer Speed",      Float) = 0.04
        _RayRotate          ("Ray Rotation (rev/sec)", Float) = 0.004
        _FineRays           ("Fine Rays Amount",       Range(0, 1)) = 0.45

        [Header(Shape Fades)]
        _HeadFade           ("Head Fade (at mouth)",   Range(0.001, 0.5)) = 0.06
        _TailFalloff        ("Tail Falloff",           Range(0.2, 6)) = 1.6
        _EdgeAmount         ("Grazing Edge Boost",     Range(0, 1)) = 0.55
        _EdgePower          ("Grazing Edge Power",     Range(0.5, 6)) = 1.5

        [Header(Soft Fades)]
        _DepthFade          ("Scene Depth Fade (m)",   Range(0.01, 3)) = 0.8
        _NearFadeStart      ("Camera Fade Start (m)",  Float) = 0.6
        _NearFadeEnd        ("Camera Fade End (m)",    Float) = 2.5

        [Header(Global)]
        _Reveal             ("Reveal",                 Range(0, 1)) = 1.0
        _Opacity            ("Global Opacity",         Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"      = "Transparent"
            "RenderPipeline"  = "UniversalPipeline"
            "Queue"           = "Transparent+25"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PortalLightRays"
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            #define TAU 6.28318530718
            // Guards against 0/0 and pow(negative) — both yield NaN, which Bloom
            // amplifies into a flickering full-screen flash.
            #define NAN_GUARD_EPSILON 0.0001
            #define MAX_RAY_STRENGTH 8.0

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _RayScale;
                float _RaySharpness;
                float _RayDrift;
                float _RayRotate;
                float _FineRays;
                float _HeadFade;
                float _TailFalloff;
                float _EdgeAmount;
                float _EdgePower;
                float _DepthFade;
                float _NearFadeStart;
                float _NearFadeEnd;
                float _Reveal;
                float _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float4 screenPos  : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float2 hash2(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return -1.0 + 2.0 * frac(sin(p) * 43758.5453123);
            }

            float gradientNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = dot(hash2(i), f);
                float b = dot(hash2(i + float2(1, 0)), f - float2(1, 0));
                float c = dot(hash2(i + float2(0, 1)), f - float2(0, 1));
                float d = dot(hash2(i + float2(1, 1)), f - float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y) * 0.5 + 0.5;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = vpi.positionCS;
                OUT.positionWS = vpi.positionWS;
                OUT.screenPos = vpi.positionNDC;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float along = IN.uv.y;
                float angle = IN.uv.x * TAU + t * _RayRotate * TAU;
                float2 circle = float2(cos(angle), sin(angle));

                // Broad shafts: noise sampled on a circle (seamless), shimmering slowly over time.
                // Sampling depends only weakly on 'along' so streaks stay straight and radial.
                float broad = gradientNoise(circle * _RayScale + float2(t * _RayDrift, along * 0.35));
                float fine  = gradientNoise(circle * _RayScale * 3.3 + float2(-t * _RayDrift * 1.7, 11.0 + along * 0.6));
                // Gradient noise can slightly overshoot [0,1]; pow(negative) returns NaN
                float rays = pow(saturate(broad), _RaySharpness) * 1.6
                           + pow(saturate(fine), _RaySharpness * 1.5) * _FineRays;

                // Length: soft start at the mouth, long falloff into the room
                float head = smoothstep(0.0, max(_HeadFade, NAN_GUARD_EPSILON), along);
                float tail = pow(saturate(1.0 - along), _TailFalloff);

                // Silhouette boost: grazing views read as a dense volume of light
                float3 toCamera = GetCameraPositionWS() - IN.positionWS;
                float3 viewDir = toCamera * rsqrt(max(dot(toCamera, toCamera), NAN_GUARD_EPSILON));
                float3 normalWS = IN.normalWS * rsqrt(max(dot(IN.normalWS, IN.normalWS), NAN_GUARD_EPSILON));
                float ndotv = saturate(abs(dot(normalWS, viewDir)));
                float edge = lerp(1.0, pow(saturate(1.0 - ndotv), _EdgePower) * 1.6, _EdgeAmount);

                // Soft intersection with floor/walls
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, NAN_GUARD_EPSILON);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float fragDepth = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                float depthFade = saturate((sceneDepth - fragDepth) / max(_DepthFade, NAN_GUARD_EPSILON));

                // Fade when the camera walks into the shafts
                float camDistance = distance(GetCameraPositionWS(), IN.positionWS);
                float nearFade = smoothstep(_NearFadeStart, _NearFadeEnd, camDistance);

                float reveal = smoothstep(0.55, 1.0, _Reveal);
                float strength = rays * head * tail * edge * depthFade * nearFade * reveal * _Opacity * _Intensity;
                strength = clamp(strength, 0.0, MAX_RAY_STRENGTH);
                return half4(_Color.rgb * strength, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
