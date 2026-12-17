// Gelée de sorcière : flaque vert pâle, transparente, non éclairée (n'émet aucune lumière vers la scène).
// Elle luit faiblement d'elle-même avec une pulsation lente ; sa visibilité monte quand la caméra
// s'approche (pleine sous _NearDistance, plancher _FarVisibility au-delà de _FarDistance).
// Prévue pour un plan/quad aux UV 0..1 : bord circulaire irrégulier calculé depuis les UV.
Shader "Harmont/Anomalies/WitchJelly"
{
    Properties
    {
        [HDR] _BaseColor ("Couleur", Color) = (0.62, 0.85, 0.5, 0.55)
        _CoreColor ("Couleur des veines", Color) = (0.82, 1.0, 0.7, 1)
        _GlowIntensity ("Lueur propre", Range(0, 2)) = 0.35
        _PulsePeriod ("Période de pulsation (s)", Range(0.5, 12)) = 4.5
        _PulseAmount ("Amplitude de pulsation", Range(0, 1)) = 0.45
        _NearDistance ("Distance pleine visibilité (m)", Float) = 3
        _FarDistance ("Distance de visibilité minimale (m)", Float) = 7
        _FarVisibility ("Visibilité au loin", Range(0, 1)) = 0.12
        _NoiseScale ("Échelle des veines (1/m)", Float) = 2.2
        _NoiseSpeed ("Dérive des veines (m/s)", Float) = 0.04
        _EdgeSoftness ("Douceur du bord", Range(0.01, 0.5)) = 0.18
        _EdgeWobble ("Irrégularité du bord", Range(0, 0.3)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WitchJellyForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CoreColor;
                half _GlowIntensity;
                float _PulsePeriod;
                half _PulseAmount;
                float _NearDistance;
                float _FarDistance;
                half _FarVisibility;
                float _NoiseScale;
                float _NoiseSpeed;
                half _EdgeSoftness;
                half _EdgeWobble;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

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
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                UNITY_UNROLL
                for (int k = 0; k < 3; k++)
                {
                    v += amp * ValueNoise(p);
                    p = p * 2.03 + 17.1;
                    amp *= 0.5;
                }
                return v;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float t = _Time.y;

                // Veines lentes, en espace monde pour ne pas dépendre de l'échelle de la flaque.
                float2 p = input.positionWS.xz * _NoiseScale;
                float2 drift = float2(t, -0.7 * t) * _NoiseSpeed * _NoiseScale;
                float n = Fbm(p + drift);
                float veins = smoothstep(0.45, 0.75, Fbm(p * 1.7 - drift + n));

                // Bord circulaire irrégulier.
                float2 c = input.uv * 2.0 - 1.0;
                float angle = atan2(c.y, c.x);
                float wobble = (ValueNoise(float2(angle * 2.5, t * 0.05)) - 0.5) * 2.0 * _EdgeWobble;
                float radius = length(c) + wobble;
                half mask = 1.0 - smoothstep(1.0 - _EdgeSoftness - _EdgeWobble, 1.0 - _EdgeWobble, radius);
                clip(mask - 0.001);

                // Pulsation lente, déphasée selon la position pour une onde qui traverse la flaque.
                float phase = TWO_PI * t / max(_PulsePeriod, 0.01) - n * 2.0;
                half pulse = 1.0 + 0.5 * _PulseAmount * sin(phase);

                // Perceptible surtout de près.
                float dist = distance(GetCameraPositionWS(), input.positionWS);
                half proximity = 1.0 - smoothstep(_NearDistance, max(_FarDistance, _NearDistance + 0.01), dist);
                half visibility = lerp(_FarVisibility, 1.0, proximity);

                half3 color = lerp(_BaseColor.rgb, _CoreColor.rgb, veins * 0.6);
                color *= _GlowIntensity * pulse * (0.6 + 0.4 * n) * visibility;

                half alpha = _BaseColor.a * mask * visibility * (0.75 + 0.25 * pulse) * (0.7 + 0.3 * veins);

                color = MixFog(color, input.fogFactor);
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
