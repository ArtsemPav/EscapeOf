Shader "Custom/PortalSoulTunnel"
{
    // Inside of an open cone (PortalHazeMesh): a dark void receding into a pale light,
    // with slow luminous rings ("Ascent of the Blessed" tunnel), drifting veils and faint
    // soul streaks pulled toward the light. Premultiplied alpha: darkens the room behind
    // (void) and emits light on top. UV: x wraps around the axis, y = depth (0 mouth, 1 throat).
    Properties
    {
        [Header(Light At The End)]
        [HDR] _EndColor     ("End Light Color",        Color) = (3.2, 3.4, 3.8, 1)
        _EndStart           ("End Light Start (depth)", Range(0, 1)) = 0.55
        _EndPower           ("End Light Falloff",      Range(0.5, 8)) = 3.0

        [Header(Rings)]
        [HDR] _RingColor    ("Ring Color",             Color) = (0.55, 0.65, 0.85, 1)
        _RingCount          ("Ring Count",             Float) = 9
        _RingSharpness      ("Ring Sharpness",         Range(1, 32)) = 7
        _RingSpeed          ("Ring Drift Speed",       Float) = 0.035
        _RingDepthCurve     ("Ring Depth Curve",       Range(0.2, 2)) = 0.55
        _RingBreakup        ("Ring Breakup",           Range(0, 1)) = 0.65

        [Header(Veils)]
        [HDR] _VeilColor    ("Veil Color",             Color) = (0.16, 0.19, 0.26, 1)
        _VeilScale          ("Veil Scale",             Float) = 2.6
        _VeilSpeed          ("Veil Flow Speed",        Float) = 0.06
        _VeilSwirl          ("Veil Swirl (rev/sec)",   Float) = 0.012

        [Header(Souls)]
        [HDR] _SoulColor    ("Soul Color",             Color) = (0.85, 0.95, 1.2, 1)
        _SoulLanes          ("Soul Lanes",             Float) = 28
        _SoulAmount         ("Soul Amount",            Range(0, 1)) = 0.45
        _SoulSpeed          ("Soul Speed",             Float) = 0.07
        _SoulLength         ("Soul Trail Length",      Range(0.02, 0.6)) = 0.22
        _SoulWidth          ("Soul Width",             Range(0.02, 0.5)) = 0.16

        [Header(Void)]
        _VoidColor          ("Void Color",             Color) = (0.006, 0.007, 0.012, 1)
        _VoidDensity        ("Void Density",           Range(0, 1)) = 0.92
        _MouthFade          ("Mouth Fade",             Range(0.01, 0.5)) = 0.14
        _Breathing          ("Breathing Amount",       Range(0, 0.5)) = 0.1
        _BreathingRate      ("Breathing Rate (Hz)",    Float) = 0.12

        [Header(Distortion)]
        _TwistAmount        ("Spiral Twist (turns)",   Range(0, 2)) = 0.45
        _TwistSway          ("Twist Sway",             Range(0, 1)) = 0.25
        _WarpStrength       ("Space Warp Strength",    Range(0, 0.3)) = 0.09
        _WarpScale          ("Space Warp Scale",       Float) = 2.2
        _WarpSpeed          ("Space Warp Speed",       Float) = 0.12
        _WaveAmount         ("Depth Wave Amount",      Range(0, 0.15)) = 0.035
        _WaveFrequency      ("Depth Wave Frequency",   Float) = 5
        _WaveSpeed          ("Depth Wave Speed",       Float) = 0.35
        _Chromatic          ("Chromatic Split",        Range(0, 0.05)) = 0.012

        [Header(Global)]
        _Reveal             ("Reveal (throat to mouth)", Range(0, 1)) = 1.0
        _Opacity            ("Global Opacity",         Range(0, 1)) = 1.0
        _TimeOffset         ("Time Offset",            Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType"      = "Transparent"
            "RenderPipeline"  = "UniversalPipeline"
            "Queue"           = "Transparent+18"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PortalSoulTunnel"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define TAU 6.28318530718

            CBUFFER_START(UnityPerMaterial)
                half4 _EndColor;
                float _EndStart;
                float _EndPower;
                half4 _RingColor;
                float _RingCount;
                float _RingSharpness;
                float _RingSpeed;
                float _RingDepthCurve;
                float _RingBreakup;
                half4 _VeilColor;
                float _VeilScale;
                float _VeilSpeed;
                float _VeilSwirl;
                half4 _SoulColor;
                float _SoulLanes;
                float _SoulAmount;
                float _SoulSpeed;
                float _SoulLength;
                float _SoulWidth;
                half4 _VoidColor;
                float _VoidDensity;
                float _MouthFade;
                float _Breathing;
                float _BreathingRate;
                float _TwistAmount;
                float _TwistSway;
                float _WarpStrength;
                float _WarpScale;
                float _WarpSpeed;
                float _WaveAmount;
                float _WaveFrequency;
                float _WaveSpeed;
                float _Chromatic;
                float _Reveal;
                float _Opacity;
                float _TimeOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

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
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbm(float2 p)
            {
                float value = 0.0;
                float amplitude = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    value += amplitude * gradientNoise(p);
                    p *= 2.03;
                    amplitude *= 0.5;
                }
                return value * 0.5 + 0.5;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            // Faint elongated streaks travelling from the mouth toward the throat.
            float SoulStreaks(float2 uv, float t)
            {
                float lanePos = uv.x * _SoulLanes;
                float lane = floor(lanePos);
                float local = frac(lanePos);

                float seed = hash11(lane + 17.0);
                float present = step(seed, _SoulAmount);
                float seedB = hash11(lane * 3.7 + 5.0);

                // Head position along depth, each lane with its own speed and phase
                float head = frac(t * _SoulSpeed * (0.6 + 0.8 * seedB) + seed * 7.13);
                float behind = (head - uv.y) / _SoulLength;
                float trail = saturate(1.0 - behind) * step(0.0, behind);
                trail *= trail;
                float headGlow = exp(-behind * behind * 60.0) * step(-0.05, behind);

                // Gentle lateral sway so streaks read as drifting figures, not rails
                float sway = sin(uv.y * 9.0 + t * 0.7 + seed * TAU) * 0.18;
                float lateral = (local - 0.5 - sway) / _SoulWidth;
                float body = exp(-lateral * lateral * 2.0);

                // Souls dissolve into the light near the throat
                float dissolve = 1.0 - smoothstep(0.72, 0.97, uv.y);
                // Slow flicker per lane: souls fade in and out like apparitions
                float flicker = 0.55 + 0.45 * sin(t * (0.4 + seedB * 0.6) + seed * TAU);
                return (trail * 0.6 + headGlow * 0.45) * body * present * dissolve * flicker;
            }

            // Ring intensity at a (distorted) depth/angle — evaluated per color channel for chromatic split.
            float RingAt(float depth, float2 ringCircle, float t)
            {
                float ringDepth = pow(saturate(depth), _RingDepthCurve);
                float ringPhase = ringDepth * _RingCount - t * _RingSpeed * _RingCount;
                float ringWave = 0.5 + 0.5 * cos(ringPhase * TAU);
                float ring = pow(ringWave, _RingSharpness);
                float breakup = fbm(ringCircle * 2.2 + float2(floor(ringPhase + 0.5) * 3.1, t * 0.02));
                return ring * lerp(1.0, smoothstep(0.3, 0.75, breakup), _RingBreakup);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y + _TimeOffset;
                float depth = IN.uv.y;               // undistorted: used for masks (mouth, void, reveal)
                float angle = IN.uv.x * TAU;

                // ===== Space distortion (stronger toward the throat) =====
                float distortWeight = 0.3 + 0.7 * depth;

                // Spiral twist that slowly sways back and forth — the tunnel wrings like a vortex
                float twist = pow(depth, 1.5) * _TwistAmount * TAU * (1.0 + _TwistSway * sin(t * 0.21));
                float warpedAngle = angle + twist;

                // Domain warp: heat-haze shimmer of the whole space (seamless circle domain)
                float2 warpCircle = float2(cos(angle), sin(angle)) * _WarpScale;
                float2 warpFlow = float2(depth * 3.0 - t * _WarpSpeed, t * _WarpSpeed * 0.6);
                float warpA = fbm(warpCircle + warpFlow) - 0.5;
                float warpB = fbm(warpCircle * 1.3 + warpFlow.yx + float2(5.2, 1.3)) - 0.5;
                warpedAngle += warpA * _WarpStrength * TAU * distortWeight;
                float warpedDepth = depth + warpB * _WarpStrength * distortWeight;

                // Waves of distortion travelling into the depth
                warpedDepth += sin(depth * _WaveFrequency * TAU - t * _WaveSpeed * TAU) * _WaveAmount * depth;
                warpedDepth = saturate(warpedDepth);

                float2 ringCircle = float2(cos(warpedAngle), sin(warpedAngle));

                // --- Rings with chromatic split ---
                float chroma = _Chromatic * distortWeight;
                half3 ringRGB = half3(
                    RingAt(warpedDepth - chroma, ringCircle, t),
                    RingAt(warpedDepth, ringCircle, t),
                    RingAt(warpedDepth + chroma, ringCircle, t));
                float ringBrightness = lerp(0.12, 1.0, smoothstep(0.05, 0.9, warpedDepth));

                // --- Veils: slow smoky clouds swirling and flowing inward ---
                float veilAngle = warpedAngle + t * _VeilSwirl * TAU;
                float2 veilCircle = float2(cos(veilAngle), sin(veilAngle));
                float veil = fbm(veilCircle * _VeilScale + float2(warpedDepth * 3.0 - t * _VeilSpeed * 3.0, warpedDepth * 1.3));
                float veilMask = smoothstep(0.35, 0.85, veil);

                // --- Souls (follow the distorted space) ---
                float souls = SoulStreaks(float2(frac(warpedAngle / TAU), warpedDepth), t);

                // --- Light at the end of the tunnel (wobbles with the warp) ---
                float endGlow = pow(saturate((warpedDepth - _EndStart) / max(1.0 - _EndStart, 0.001)), _EndPower);

                float breathing = 1.0 + _Breathing * sin(t * _BreathingRate * TAU);
                float mouth = smoothstep(0.0, _MouthFade, depth);

                half3 emission = _VeilColor.rgb * veilMask * (0.25 + 0.75 * warpedDepth)
                               + _RingColor.rgb * ringRGB * ringBrightness * (0.6 + 0.4 * veil)
                               + _SoulColor.rgb * souls
                               + _EndColor.rgb * endGlow;
                emission *= breathing * mouth;

                // Void: opaque-ish darkness that hides the room behind the portal
                float voidAlpha = _VoidDensity * mouth * (0.85 + 0.15 * veil);

                // Reveal unfolds from the throat (depth 1) out to the mouth (depth 0)
                float revealEdge = lerp(1.05, -0.15, _Reveal);
                float revealMask = smoothstep(revealEdge, revealEdge + 0.15, depth);
                float fade = revealMask * _Opacity;

                half3 color = (emission + _VoidColor.rgb * voidAlpha) * fade;
                return half4(color, saturate(voidAlpha * fade));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
