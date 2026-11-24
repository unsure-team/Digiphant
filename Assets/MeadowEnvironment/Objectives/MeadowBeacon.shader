// Soft additive light pillar for the current objective (MeadowObjectives). The mesh's v runs from the ground (0)
// to the top (1); the pillar fades upward, is brightest facing the camera, and pulses gently.
Shader "Meadow/Objective Beacon"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1.6, 1.2, 0.45, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1
        _PulseSpeed ("Pulse Speed", Float) = 1.6
        _NearFade ("Fade Out Within (m)", Float) = 6
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Beacon"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _PulseSpeed;
                half _NearFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

            Varyings vert (Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                // Bright in the middle of the column, soft at its silhouette.
                half facing = saturate(abs(dot(normalize(i.normalWS), view)));
                half core = pow(facing, 2.5);
                half height = pow(saturate(1.0 - i.uv.y), 1.6) * smoothstep(0.0, 0.03, i.uv.y);
                half pulse = 0.8 + 0.2 * sin(_Time.y * _PulseSpeed * 6.2831);
                // Fade away when the camera is inside or right next to it, so it never fills the screen.
                half nearFade = saturate(length(GetCameraPositionWS().xz - i.positionWS.xz) / max(0.01, _NearFade));
                half a = core * height * pulse * _Intensity * nearFade;
                return half4(_Color.rgb * a, 1);
            }
            ENDHLSL
        }
    }
}
