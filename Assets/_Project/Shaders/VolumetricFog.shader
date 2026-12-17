// Brouillard volumétrique plein écran (VolumetricFogFeature) : pour chaque pixel, la position
// monde est reconstruite depuis la profondeur de la scène ; un rayon est marché de la caméra
// jusqu'à elle (bornée par _FogParams.y, le ciel étant placé à cette distance) en _FogParams.z pas,
// décalés par un bruit de gradient entrelacé.
// Densité : _FogParams.x, décroissant exponentiellement au-dessus de _HeightParams.x
// (taux _HeightParams.y), modulée par un bruit de valeur 3D animé (_NoiseParams, _NoiseWind).
// Éclairage de chaque pas : ambiant (_FogColor) + lumière principale (ombres en cascades)
// + lumières additionnelles en Forward+ (boucle de clusters : lampadaires, lampe torche,
// ombres et cookies), pondérées par la phase de Henyey-Greenstein (_LightParams.y)
// et multipliées par _LightParams.x (principale) et _LightParams.z (additionnelles).
// Hors Forward+, un blit n'a pas de données de lumières par objet : seule la principale éclaire.
Shader "Hidden/Harmont/VolumetricFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        ZTest Always
        ZWrite Off
        Cull Off
        Blend Off

        Pass
        {
            Name "VolumetricFog"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            // Ombres dures (pas de _SHADOWS_SOFT) : elles sont échantillonnées à chaque pas.
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _LIGHT_FALLOFF_QUADRATIC

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            half4 _FogColor;
            float4 _FogParams;    // x : densité (1/m), y : distance max (m), z : nombre de pas
            float4 _HeightParams; // x : hauteur de base (m), y : décroissance (1/m)
            float4 _NoiseParams;  // x : échelle (1/m), y : intensité (0..1)
            float4 _NoiseWind;    // xyz : vitesse de défilement du bruit (m/s)
            float4 _LightParams;  // x : intensité principale, y : anisotropie g, z : intensité additionnelles

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash13(i);
                float n100 = Hash13(i + float3(1, 0, 0));
                float n010 = Hash13(i + float3(0, 1, 0));
                float n110 = Hash13(i + float3(1, 1, 0));
                float n001 = Hash13(i + float3(0, 0, 1));
                float n101 = Hash13(i + float3(1, 0, 1));
                float n011 = Hash13(i + float3(0, 1, 1));
                float n111 = Hash13(i + float3(1, 1, 1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            float FogDensity(float3 positionWS)
            {
                float height = max(positionWS.y - _HeightParams.x, 0.0);
                float density = _FogParams.x * exp(-height * _HeightParams.y);

                // Deux octaves, moyenne ~0,5 : 2n garde la densité moyenne.
                float3 p = positionWS * _NoiseParams.x - _NoiseWind.xyz * _Time.y;
                float n = ValueNoise(p) * 0.65 + ValueNoise(p * 2.13 + 17.0) * 0.35;
                return density * lerp(1.0, 2.0 * n, _NoiseParams.y);
            }

            // Henyey-Greenstein, normalisée pour valoir 1 en diffusion isotrope (g = 0).
            float Phase(float cosTheta, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
            }

            // Lumière reçue en positionWS et diffusée vers la caméra (dir : caméra → point).
            float3 InScatteredLight(float3 positionWS, float3 dir, float2 screenUV)
            {
                float g = _LightParams.y;
                half4 shadowMask = half4(1, 1, 1, 1);

                // Le blit n'a pas de unity_LightData : distanceAttenuation de la principale ignorée.
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS), positionWS, shadowMask, true, false);
                float3 light = _LightParams.x * mainLight.color * mainLight.shadowAttenuation
                    * Phase(dot(dir, mainLight.direction), g);

                #if defined(_ADDITIONAL_LIGHTS) && USE_CLUSTER_LIGHT_LOOP
                    // InputData : requis par LIGHT_LOOP_BEGIN (positionWS, UV écran).
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalizedScreenSpaceUV = screenUV;

                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light l = GetAdditionalLight(lightIndex, positionWS, shadowMask, true);
                        light += _LightParams.z * l.color * (l.distanceAttenuation * l.shadowAttenuation) * Phase(dot(dir, l.direction), g);
                    }

                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light l = GetAdditionalLight(lightIndex, positionWS, shadowMask, true);
                        light += _LightParams.z * l.color * (l.distanceAttenuation * l.shadowAttenuation) * Phase(dot(dir, l.direction), g);
                    LIGHT_LOOP_END
                #endif

                return light;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool isSky = rawDepth <= 0.0;
                #else
                    bool isSky = rawDepth >= 1.0;
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
                #endif

                float3 worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
                float3 toPixel = worldPos - _WorldSpaceCameraPos;
                float sceneDistance = length(toPixel);
                float3 dir = toPixel / max(sceneDistance, 1e-5);
                float rayLength = isSky ? _FogParams.y : min(sceneDistance, _FogParams.y);

                int steps = max((int)_FogParams.z, 1);
                float stepLength = rayLength / steps;
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

                float transmittance = 1.0;
                float3 inScattered = 0.0;
                for (int i = 0; i < steps; i++)
                {
                    float3 samplePos = _WorldSpaceCameraPos + dir * ((i + jitter) * stepLength);
                    float density = FogDensity(samplePos);
                    if (density <= 1e-6)
                        continue;

                    float stepTransmittance = exp(-density * stepLength);
                    float3 luminance = _FogColor.rgb + InScatteredLight(samplePos, dir, screenUV);
                    inScattered += transmittance * (1.0 - stepTransmittance) * luminance;
                    transmittance *= stepTransmittance;
                }

                return half4(scene.rgb * transmittance + inScattered, scene.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
