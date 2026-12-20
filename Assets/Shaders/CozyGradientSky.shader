Shader "Doodle/CozyGradientSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.41, 0.69, 0.90, 1)
        _HorizonColor ("Horizon Color", Color) = (0.97, 0.90, 0.76, 1)
        _GroundColor ("Ground Color", Color) = (0.43, 0.40, 0.32, 1)
        _SunGlowColor ("Sun Glow Color", Color) = (1.0, 0.93, 0.78, 1)
        _HorizonSharpness ("Horizon Sharpness", Range(0.5, 6.0)) = 2.2
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunGlowColor;
                half _HorizonSharpness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dirWS);
                half up = saturate(dir.y);
                half down = saturate(-dir.y);

                half skyT = pow(up, 1.0h / max(_HorizonSharpness, 0.1h));
                half3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, skyT);
                col = lerp(col, _GroundColor.rgb, saturate(down * 2.5h));

                Light mainLight = GetMainLight();
                half sunDot = saturate(dot(dir, normalize(mainLight.direction)));
                half sunHalo = pow(sunDot, 16.0h) * 0.38h + smoothstep(0.996h, 0.9992h, sunDot) * 0.65h;
                col += _SunGlowColor.rgb * sunHalo;

                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
