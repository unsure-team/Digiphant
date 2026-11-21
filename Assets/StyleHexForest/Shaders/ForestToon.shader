Shader "NPR Explorer/Forest Toon"
{
    // Three-band NPR shader for the StyleHex forest, matched to the elephant's banding.
    // Foliage uses an object-height colour gradient (from the UE material parameters),
    // an opacity mask for alpha clipping, two-sided rendering and an up-biased normal
    // so leaf cards shade as soft masses rather than speckles.
    Properties
    {
        [MainTexture] _BaseMap ("Color Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _TextureStrength ("Texture Mix", Range(0, 1)) = 1
        _TextureMipBias ("Texture Softening", Range(0, 4)) = 0.75
        _WorldTiling ("World XZ Tiling (0 = mesh UV)", Float) = 0
        _MacroMap ("Macro Variation", 2D) = "gray" {}
        _MacroTiling ("Macro Tiling", Float) = 0.02
        _MacroStrength ("Macro Strength", Range(0, 1)) = 0
        _GradientStrength ("Height Gradient Strength", Range(0, 1)) = 0
        _GradientBottom ("Gradient Bottom Color", Color) = (0.08, 0.24, 0.08, 1)
        _GradientTop ("Gradient Top Color", Color) = (0.17, 0.43, 0.07, 1)
        _GradientMinY ("Gradient Min Object Y", Float) = 0
        _GradientMaxY ("Gradient Max Object Y", Float) = 1
        [Normal] _BumpMap ("Normal Map (UE, green flipped on import)", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        _NormalDetailInfluence ("Normal Detail In Light Bands", Range(0, 1)) = 0.35
        _OcclusionMap ("Occlusion (ORM, R)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 0
        _ClipMap ("Opacity Mask", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.333
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _NormalUpBias ("Normal Up Bias", Range(0, 1)) = 0
        _ShadowColor ("Shadow Band Color", Color) = (0.50, 0.55, 0.70, 1)
        _MidColor ("Middle Band Color", Color) = (0.78, 0.80, 0.86, 1)
        _LightColor ("Light Band Color", Color) = (1, 0.98, 0.91, 1)
        _ShadowThreshold ("Shadow To Middle Threshold", Range(0, 1)) = 0.42
        _LightThreshold ("Middle To Light Threshold", Range(0, 1)) = 0.76
        _BandSoftness ("Band Edge Softness", Range(0.001, 0.2)) = 0.05
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 1
        _AmbientStrength ("Ambient Probe Strength", Range(0, 2)) = 0.4
        _BackLightColor ("Back Light (foliage)", Color) = (0, 0, 0, 1)
        _TerrainBlend ("Terrain Vertex Blend (0/1)", Float) = 0
        _Grass2Tint ("Terrain Layer 2 Tint (vertex G)", Color) = (1.1, 1.15, 1, 1)
        _SecondMap ("Terrain Dirt Texture (vertex R)", 2D) = "white" {}
        _SecondColor ("Terrain Dirt Tint", Color) = (1, 1, 1, 1)
        _BlendNoise ("Terrain Blend Noise", 2D) = "gray" {}
        _BlendNoiseTiling ("Terrain Blend Noise Tiling", Float) = 0.15
        _FadeOccluder ("Fade When Blocking Elephant (0/1)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_ClipMap); SAMPLER(sampler_ClipMap);
        TEXTURE2D(_MacroMap); SAMPLER(sampler_MacroMap);
        TEXTURE2D(_SecondMap); SAMPLER(sampler_SecondMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_BlendNoise); SAMPLER(sampler_BlendNoise);
        TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _ClipMap_ST;
            float4 _MacroMap_ST;
            float4 _BaseColor;
            float4 _GradientBottom;
            float4 _GradientTop;
            float4 _ShadowColor;
            float4 _MidColor;
            float4 _LightColor;
            float4 _BackLightColor;
            float4 _Grass2Tint;
            float4 _SecondColor;
            float4 _SecondMap_ST;
            float _TerrainBlend;
            float _BumpScale;
            float _NormalDetailInfluence;
            float _OcclusionStrength;
            float _BlendNoiseTiling;
            float _TextureStrength;
            float _TextureMipBias;
            float _WorldTiling;
            float _MacroTiling;
            float _MacroStrength;
            float _GradientStrength;
            float _GradientMinY;
            float _GradientMaxY;
            float _Cutoff;
            float _AlphaClip;
            float _Cull;
            float _NormalUpBias;
            float _ShadowThreshold;
            float _LightThreshold;
            float _BandSoftness;
            float _ShadowStrength;
            float _AmbientStrength;
            float _FadeOccluder;
        CBUFFER_END

        // Set by ForestElephantCamera: xyz = point to keep visible, w = on (1) / off (0).
        float4 _ElephantFadeCenter;
        // x = radius in metres, y = opacity at the centre, z = depth margin in metres.
        float4 _ElephantFadeParams;
        static const float ForestBayer4x4[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        struct ForestAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            float4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct ForestVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float gradient : TEXCOORD3;
            half fogFactor : TEXCOORD4;
            half4 color : TEXCOORD5;
            half4 tangentWS : TEXCOORD6;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        ForestVaryings ForestVertex(ForestAttributes input)
        {
            ForestVaryings output = (ForestVaryings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.tangentWS = half4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
            output.uv = input.uv;
            output.color = _TerrainBlend > 0 ? (half4)input.color : half4(0, 0, 0, 1);
            output.gradient = saturate((input.positionOS.y - _GradientMinY) / max(1e-4, _GradientMaxY - _GradientMinY));
            output.fogFactor = ComputeFogFactor(position.positionCS.z);
            return output;
        }

        float2 ForestUV(ForestVaryings input)
        {
            return _WorldTiling > 0 ? input.positionWS.xz * _WorldTiling : TRANSFORM_TEX(input.uv, _BaseMap);
        }

        void ForestClip(ForestVaryings input)
        {
            #if defined(_ALPHATEST_ON)
                half mask = SAMPLE_TEXTURE2D(_ClipMap, sampler_ClipMap, TRANSFORM_TEX(input.uv, _ClipMap)).r;
                clip(mask - _Cutoff);
            #endif
        }

        // Screen-door fade for anything between the camera and the elephant, inside a soft circle around it.
        // Dithering keeps the material opaque, so depth, sorting and the SRP Batcher are unaffected.
        void ElephantOccluderClip(float3 positionWS, float4 positionCS)
        {
            if (_FadeOccluder <= 0 || _ElephantFadeCenter.w <= 0) return;
            float3 fragV = TransformWorldToView(positionWS);
            float3 centerV = TransformWorldToView(_ElephantFadeCenter.xyz);
            float fragDepth = -fragV.z;
            float centerDepth = -centerV.z;
            if (centerDepth <= 0.1 || fragDepth <= 0.01) return;
            float inFront = saturate(centerDepth - _ElephantFadeParams.z - fragDepth);
            float2 offset = fragV.xy / fragDepth - centerV.xy / centerDepth;
            float radius = _ElephantFadeParams.x / centerDepth;
            float inside = 1 - smoothstep(radius * 0.55, radius, length(offset));
            float opacity = lerp(1, _ElephantFadeParams.y, inside * inFront * _ElephantFadeCenter.w);
            uint2 pixel = (uint2)positionCS.xy % 4;
            float threshold = (ForestBayer4x4[pixel.y * 4 + pixel.x] + 0.5) / 16.0;
            clip(opacity - threshold);
        }

        half3 ForestAlbedo(ForestVaryings input)
        {
            half3 tex = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, ForestUV(input), _TextureMipBias).rgb;
            half3 albedo = lerp(half3(1, 1, 1), tex, _TextureStrength) * _BaseColor.rgb;
            if (_TerrainBlend > 0)
            {
                // UE-style noisy height blend so layer borders break up organically.
                half n = SAMPLE_TEXTURE2D(_BlendNoise, sampler_BlendNoise, input.positionWS.xz * _BlendNoiseTiling).r - 0.5h;
                half grass2W = smoothstep(0.25h, 0.75h, input.color.g + n * 0.6h) * step(0.01h, input.color.g);
                half dirtW = smoothstep(0.25h, 0.75h, input.color.r + n * 0.6h) * step(0.01h, input.color.r);
                albedo *= lerp(half3(1, 1, 1), _Grass2Tint.rgb, grass2W);
                half3 dirt = SAMPLE_TEXTURE2D_BIAS(_SecondMap, sampler_SecondMap, input.positionWS.xz * _WorldTiling, _TextureMipBias).rgb;
                dirt = lerp(half3(1, 1, 1), dirt, _TextureStrength) * _SecondColor.rgb;
                albedo = lerp(albedo, dirt, dirtW);
            }
            half3 gradientColor = lerp(_GradientBottom.rgb, _GradientTop.rgb, input.gradient);
            albedo = lerp(albedo, gradientColor * _BaseColor.rgb, _GradientStrength);
            half macro = SAMPLE_TEXTURE2D(_MacroMap, sampler_MacroMap, input.positionWS.xz * _MacroTiling).r;
            albedo *= lerp(1.0h, 0.75h + macro * 0.5h, _MacroStrength);
            return albedo;
        }
        ENDHLSL

        Pass
        {
            Name "ForestForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ForestVertex
            #pragma fragment ForestFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            half4 ForestFragment(ForestVaryings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ForestClip(input);
                ElephantOccluderClip(input.positionWS, input.positionCS);
                half3 geomNormal = normalize(input.normalWS) * (isFrontFace ? 1.0h : -1.0h);
                // Painted surface detail from the UE normal map, blended only partly into the
                // light bands so trunks/stones gain form without breaking into speckles.
                half3 tangentWS = normalize(input.tangentWS.xyz);
                half3 bitangentWS = cross(geomNormal, tangentWS) * input.tangentWS.w;
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D_BIAS(_BumpMap, sampler_BumpMap, input.uv, _TextureMipBias * 0.5h), _BumpScale);
                half3 detailNormal = normalize(TransformTangentToWorld(normalTS, half3x3(tangentWS, bitangentWS, geomNormal)));
                half3 normalWS = normalize(lerp(geomNormal, detailNormal, _NormalDetailInfluence));
                normalWS = normalize(lerp(normalWS, half3(0, 1, 0), _NormalUpBias));
                half occlusion = lerp(1.0h, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).r, _OcclusionStrength);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
                half ndl = dot(normalWS, mainLight.direction);
                half wrappedLight = saturate(ndl * 0.5h + 0.5h);
                half lightAmount = wrappedLight * lerp(1.0h, mainLight.shadowAttenuation, _ShadowStrength);
                half edgeWidth = max(_BandSoftness, fwidth(lightAmount) * 0.75h);
                half middleThreshold = min(_ShadowThreshold, _LightThreshold);
                half lightThreshold = max(_ShadowThreshold, _LightThreshold);
                half middleBand = smoothstep(middleThreshold - edgeWidth, middleThreshold + edgeWidth, lightAmount);
                half lightBand = smoothstep(lightThreshold - edgeWidth, lightThreshold + edgeWidth, lightAmount);
                half3 bands = lerp(_ShadowColor.rgb, _MidColor.rgb, middleBand);
                bands = lerp(bands, _LightColor.rgb, lightBand);
                half3 albedo = ForestAlbedo(input);
                half3 ambient = SampleSH(normalWS);
                half3 color = albedo * (bands * mainLight.color * mainLight.distanceAttenuation * lerp(1.0h, occlusion, 0.5h) + ambient * _AmbientStrength * occlusion);
                color += albedo * _BackLightColor.rgb * saturate(-ndl) * mainLight.shadowAttenuation;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            ForestVaryings ShadowVertex(ForestAttributes input)
            {
                ForestVaryings output = (ForestVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                output.positionWS = positionWS;
                output.uv = input.uv;
                return output;
            }

            half4 ShadowFragment(ForestVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ForestClip(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ForestVertex
            #pragma fragment DepthFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            half DepthFragment(ForestVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ForestClip(input);
                ElephantOccluderClip(input.positionWS, input.positionCS);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ForestVertex
            #pragma fragment NormalsFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            half4 NormalsFragment(ForestVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                ForestClip(input);
                ElephantOccluderClip(input.positionWS, input.positionCS);
                return half4(normalize(input.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
