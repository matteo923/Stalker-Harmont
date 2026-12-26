// Shader opaque éclairé du projet : texture de base × couleur, émission, diffus de Lambert seul
// (aucun spéculaire), ambiance par harmoniques sphériques. Lumière principale et lumières
// additionnelles ombrées, y compris en Forward+ (boucle LIGHT_LOOP_BEGIN), cookies de lumière
// (lampe torche) et brouillard Unity. Effets rétro réglables, tous coupés net à 0 :
// accrochage des sommets à une grille écran (_SnapResolution, lignes virtuelles), textures
// affines sans correction de perspective (_AffineAmount) et couleur de sommet (_UseVertexColor).
// _MipBias s'ajoute au biais de mipmap d'URP : positif, il calme le scintillement au loin.
// L'accrochage est appliqué aussi aux passes de profondeur pour rester cohérent. Toutes les propriétés sont dans UnityPerMaterial,
// identique dans chaque passe : compatible SRP Batcher.
Shader "Harmont/RetroLit"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Couleur", Color) = (1, 1, 1, 1)
        _EmissionMap ("Texture d'émission", 2D) = "white" {}
        [HDR] _EmissionColor ("Émission", Color) = (0, 0, 0, 1)
        _SnapResolution ("Accrochage des sommets (lignes écran, 0 = désactivé)", Float) = 0
        _AffineAmount ("Texture affine", Range(0, 1)) = 0.3
        _MipBias ("Biais de mipmap (positif = plus stable au loin, plus flou)", Range(-2, 3)) = 0
        [ToggleUI] _UseVertexColor ("Couleur de sommet", Float) = 0
        // Lus par SurfaceMeshFactory à la création des sols et murs, jamais par le shader.
        _TexelsPerMeter ("Pixels par mètre des sols et murs (relancer le builder)", Float) = 128
        _MaxCellSize ("Cellule maximale des sols et murs, en mètres (relancer le builder)", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "SimpleLit"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float4 _EmissionMap_ST;
            half4 _EmissionColor;
            float _SnapResolution;
            half _AffineAmount;
            half _UseVertexColor;
            half _MipBias;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap);
        SAMPLER(sampler_EmissionMap);

        // Accroche le sommet à une grille écran de _SnapResolution lignes (colonnes selon le
        // rapport d'aspect). Sans effet si _SnapResolution <= 0 ou derrière la caméra.
        float4 SnapToScreen(float4 positionCS)
        {
            if (_SnapResolution > 0.0 && positionCS.w > 0.0)
            {
                float2 grid = float2(_SnapResolution * _ScreenParams.x / _ScreenParams.y, _SnapResolution) * 0.5;
                positionCS.xy = round(positionCS.xy / positionCS.w * grid) / grid * positionCS.w;
            }
            return positionCS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 ambient : TEXCOORD3;
                half fogFactor : TEXCOORD4;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord : TEXCOORD5;
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    half3 vertexLight : TEXCOORD6;
                #endif
                // (uv × w, w) interpolés avec perspective : leur rapport donne l'UV affine.
                float3 affineUV : TEXCOORD7;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                half3 normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));

                pos.positionCS = SnapToScreen(pos.positionCS);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.affineUV = float3(output.uv * pos.positionCS.w, pos.positionCS.w);
                output.color = lerp(half4(1, 1, 1, 1), input.color, _UseVertexColor);
                output.ambient = SampleSHVertex(normalWS);
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    output.shadowCoord = GetShadowCoord(pos);
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    output.vertexLight = VertexLighting(pos.positionWS, normalWS);
                #endif
                return output;
            }

            half3 Lambert(Light light, half3 normalWS)
            {
                half nDotL = saturate(dot(normalWS, light.direction));
                return light.color * (light.distanceAttenuation * light.shadowAttenuation * nDotL);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // À 0, l'UV corrigée en perspective est prise telle quelle, sans passer par le rapport affine.
                float2 uv = input.uv;
                if (_AffineAmount > 0.0)
                {
                    uv = lerp(input.uv, input.affineUV.xy / input.affineUV.z, _AffineAmount);
                }
                half4 albedo = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, uv, _MipBias) * _BaseColor * input.color;
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);

                // InputData : requis par LIGHT_LOOP_BEGIN en Forward+ (positionWS, UV écran).
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    inputData.shadowCoord = input.shadowCoord;
                #else
                    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif

                half4 shadowMask = half4(1, 1, 1, 1);
                uint meshRenderingLayers = GetMeshRenderingLayer();

                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask, true, false);
                half3 diffuse = input.ambient;
                if (IsMatchingLightLayer(mainLight, meshRenderingLayers))
                {
                    diffuse += Lambert(mainLight, normalWS);
                }

                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();

                    #if USE_CLUSTER_LIGHT_LOOP
                    // En Forward+, les lumières directionnelles additionnelles sont hors des clusters.
                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                        Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask, true);
                        if (IsMatchingLightLayer(light, meshRenderingLayers))
                        {
                            diffuse += Lambert(light, normalWS);
                        }
                    }
                    #endif

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask, true);
                        if (IsMatchingLightLayer(light, meshRenderingLayers))
                        {
                            diffuse += Lambert(light, normalWS);
                        }
                    LIGHT_LOOP_END
                #endif

                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    diffuse += input.vertexLight;
                #endif

                half3 emission = SAMPLE_TEXTURE2D_BIAS(_EmissionMap, sampler_EmissionMap,
                    uv * _EmissionMap_ST.xy + _EmissionMap_ST.zw, _MipBias).rgb
                    * _EmissionColor.rgb;

                half3 color = albedo.rgb * diffuse + emission;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Renseignés par URP pour la lumière qui projette l'ombre (biais de normale).
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = SnapToScreen(TransformObjectToHClip(input.positionOS.xyz));
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = SnapToScreen(TransformObjectToHClip(input.positionOS.xyz));
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            void DepthNormalsFrag(
                Varyings input
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                outNormalWS = half4(PackNormalWSToTexture(NormalizeNormalPerPixel(input.normalWS)), 0.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }

    FallBack Off
}
