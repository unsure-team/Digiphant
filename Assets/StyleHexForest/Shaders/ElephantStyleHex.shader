Shader "NPR Explorer/Elephant StyleHex"
{
    // Elephant skin in the StyleHex forest language: soft painterly bands that share the
    // forest's warm-light / cool-shadow palette, a vertical colour gradient (darker feet,
    // lighter back) like the foliage, very low-frequency skin detail, and smoothed shading
    // normals so the light band never breaks into blotches. Eyes and ivory are retained.
    Properties
    {
        [MainTexture] _BaseMap ("Skin Texture", 2D) = "white" {}
        _TextureStrength ("Skin Texture Mix", Range(0, 1)) = 0.2
        _TextureMipBias ("Skin Detail Softening", Range(0, 6)) = 3
        _TextureColorMix ("Skin Texture Colour", Range(0, 1)) = 0
        // Skin wrinkles from the normal map, folded into the light bands. 0 keeps the smooth forest look.
        [Normal] _BumpMap ("Skin Normal Map", 2D) = "bump" {}
        _BumpScale ("Skin Normal Strength", Range(0, 2)) = 1
        _NormalDetailInfluence ("Skin Normal Detail In Bands", Range(0, 1)) = 0
        _GradientBottom ("Lower Body Color", Color) = (0.40, 0.40, 0.43, 1)
        _GradientTop ("Upper Body Color", Color) = (0.66, 0.64, 0.62, 1)
        _GradientMinY ("Gradient Start Height (m above pivot)", Float) = 0.2
        _GradientMaxY ("Gradient End Height (m above pivot)", Float) = 3.0
        _NormalSmoothing ("Shading Normal Smoothing", Range(0, 1)) = 0.25
        _ShadowColor ("Shadow Band Color", Color) = (0.56, 0.62, 0.76, 1)
        _MidColor ("Middle Band Color", Color) = (0.83, 0.86, 0.90, 1)
        _LightColor ("Light Band Color", Color) = (1, 0.98, 0.92, 1)
        // Keeps the bands readable under any sun: the light's colour is kept, but its brightness only counts along a
        // soft curve around the reference (the StyleHex forest sun: linear luminance 1.031). 1 = fully physical, 0 = ignore.
        _LightReference ("Reference Light Luminance", Float) = 1.031
        _LightIntensityResponse ("Light Intensity Response", Range(0, 1)) = 0.25
        _ShadowThreshold ("Shadow To Middle Threshold", Range(0, 1)) = 0.38
        _LightThreshold ("Middle To Light Threshold", Range(0, 1)) = 0.70
        _BandSoftness ("Band Edge Softness", Range(0.001, 0.3)) = 0.11
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 0.85
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 0.45
        _BounceColor ("Ground Bounce Color", Color) = (0.55, 0.62, 0.35, 1)
        _BounceStrength ("Ground Bounce Strength", Range(0, 1)) = 0.12
        _RimColor ("Rim Color", Color) = (1, 0.97, 0.88, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.14
        _RimPower ("Rim Tightness", Range(1, 12)) = 3.5
        _FeatureRetention ("Retain Eyes And Ivory", Range(0, 1)) = 1
        _IvoryColor ("Ivory Color", Color) = (0.97, 0.93, 0.80, 1)
        // Bounds hug the eye and tusk UV islands. Wider rects also catch leg and toe triangles
        // that share the atlas edges (r_Toe in EyeB, l/r_Radius in the tusk rects).
        _EyeRectA ("First Eye Atlas Bounds", Vector) = (0.013, 0.007, 0.143, 0.136)
        _EyeRectB ("Second Eye Atlas Bounds", Vector) = (0.864, 0.005, 0.994, 0.135)
        _TuskRectA ("First Tusk Atlas Bounds", Vector) = (0.012, 0.166, 0.13, 0.478)
        _TuskRectB ("Second Tusk Atlas Bounds", Vector) = (0.875, 0.163, 0.991, 0.472)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _GradientBottom;
            float4 _GradientTop;
            float4 _ShadowColor;
            float4 _MidColor;
            float4 _LightColor;
            float _LightReference;
            float _LightIntensityResponse;
            float4 _BounceColor;
            float4 _RimColor;
            float4 _IvoryColor;
            float4 _EyeRectA;
            float4 _EyeRectB;
            float4 _TuskRectA;
            float4 _TuskRectB;
            float _TextureStrength;
            float _TextureMipBias;
            float _TextureColorMix;
            float _BumpScale;
            float _NormalDetailInfluence;
            float _GradientMinY;
            float _GradientMaxY;
            float _NormalSmoothing;
            float _ShadowThreshold;
            float _LightThreshold;
            float _BandSoftness;
            float _ShadowStrength;
            float _AmbientStrength;
            float _BounceStrength;
            float _RimStrength;
            float _RimPower;
            float _FeatureRetention;
        CBUFFER_END

        struct SkinAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct SkinVaryings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            float height : TEXCOORD3;
            half fogFactor : TEXCOORD4;
            half4 tangentWS : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        SkinVaryings SkinVertex(SkinAttributes input)
        {
            SkinVaryings output = (SkinVaryings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = p.positionCS;
            output.positionWS = p.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.tangentWS = half4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            // Height above the renderer pivot (world metres): stable while walking or jumping.
            output.height = p.positionWS.y - TransformObjectToWorld(float3(0, 0, 0)).y;
            output.fogFactor = ComputeFogFactor(p.positionCS.z);
            return output;
        }

        half FeatureRect(float2 uv, float4 r)
        {
            float2 inside = step(r.xy, uv) * step(uv, r.zw);
            return inside.x * inside.y;
        }
        ENDHLSL

        Pass
        {
            Name "SkinForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinVertex
            #pragma fragment SkinFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            half4 SkinFragment(SkinVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = normalize(input.normalWS);
                if (_NormalDetailInfluence > 0)
                {
                    half3 tangentWS = normalize(input.tangentWS.xyz);
                    half3 bitangentWS = cross(normalWS, tangentWS) * input.tangentWS.w;
                    half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                    half3 detailWS = normalize(TransformTangentToWorld(normalTS, half3x3(tangentWS, bitangentWS, normalWS)));
                    normalWS = normalize(lerp(normalWS, detailWS, _NormalDetailInfluence));
                }
                // Smoothed shading normal: pull toward up so bands follow the big masses.
                half3 bandNormal = normalize(lerp(normalWS, half3(0, 1, 0), _NormalSmoothing));
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));
                half wrapped = saturate(dot(bandNormal, mainLight.direction) * 0.5h + 0.5h);
                half lightAmount = wrapped * lerp(1.0h, mainLight.shadowAttenuation, _ShadowStrength);
                half edge = max(_BandSoftness, fwidth(lightAmount));
                half midBand = smoothstep(_ShadowThreshold - edge, _ShadowThreshold + edge, lightAmount);
                half lightBand = smoothstep(_LightThreshold - edge, _LightThreshold + edge, lightAmount);
                half3 bands = lerp(_ShadowColor.rgb, _MidColor.rgb, midBand);
                bands = lerp(bands, _LightColor.rgb, lightBand);

                // Albedo: vertical gradient plus very soft skin detail.
                half g = smoothstep(_GradientMinY, _GradientMaxY, input.height);
                half3 albedo = lerp(_GradientBottom.rgb, _GradientTop.rgb, g);
                half3 skin = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, input.uv, _TextureMipBias).rgb;
                half skinLum = Luminance(skin);
                albedo *= lerp(1.0h, saturate(skinLum * 1.6h + 0.35h), _TextureStrength);
                // Optional hue variation from the skin texture, keeping its brightness out of it.
                albedo = lerp(albedo, albedo * skin / max(skinLum, 1e-3h), _TextureColorMix);

                float2 atlasUV = frac(input.uv);
                half eyeMask = saturate(FeatureRect(atlasUV, _EyeRectA) + FeatureRect(atlasUV, _EyeRectB)) * _FeatureRetention;
                half tuskMask = saturate(FeatureRect(atlasUV, _TuskRectA) + FeatureRect(atlasUV, _TuskRectB)) * _FeatureRetention;
                half3 eyeColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                albedo = lerp(albedo, eyeColor, eyeMask);
                albedo = lerp(albedo, _IvoryColor.rgb * lerp(0.9h, 1.0h, saturate(skinLum * 2.0h)), tuskMask);

                half3 ambient = SampleSH(normalWS) * _AmbientStrength;
                // Green bounce from the forest floor on down-facing skin (belly, under the trunk).
                ambient += _BounceColor.rgb * saturate(-normalWS.y) * _BounceStrength;
                // Light colour with its brightness compressed toward the reference, so a much brighter sun lifts the
                // bands a little instead of washing them out (the forest sun maps to itself).
                half3 lightRGB = mainLight.color * mainLight.distanceAttenuation;
                half lightLum = max(Luminance(lightRGB), 1e-4h);
                half reference = max(_LightReference, 1e-3h);
                half3 lightTint = lightRGB * (reference * pow(lightLum / reference, _LightIntensityResponse) / lightLum);
                half3 color = albedo * (bands * lightTint + ambient);
                half rim = pow(saturate(1.0h - dot(normalWS, viewDir)), _RimPower) * smoothstep(0.35h, 0.8h, wrapped) * mainLight.shadowAttenuation;
                color += _RimColor.rgb * lightTint * rim * _RimStrength * (1.0h - tuskMask);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            float4 ShadowVertex(SkinAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
            }
            half4 ShadowFragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            Cull Back
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            half DepthFragment(SkinVaryings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinVertex
            #pragma fragment NormalsFragment
            #pragma multi_compile_instancing
            half4 NormalsFragment(SkinVaryings input) : SV_Target { return half4(normalize(input.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
