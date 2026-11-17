Shader "Custom/UnitXRaySilhouette"
{
    Properties
    {
        _SilhouetteColor                ("Silhouette Base Color", Color)       = (0.2, 0.65, 1.0, 0.85)
        [HideInInspector] _CustomSilhouetteColor ("Custom Silhouette Color", Color) = (0.0, 0.0, 0.0, 0.0)
        [HideInInspector] _CustomSilhouetteColor_Instanced ("Custom Silhouette Color Instanced", Color) = (0.0, 0.0, 0.0, 0.0)
        _RimPower                       ("Rim Edge Power", Range(0.5, 6.0))    = 2.5
        _RimIntensity                   ("Rim Edge Glow", Range(0.0, 5.0))     = 2.5
        _InnerAlpha                     ("Inner Fill Alpha", Range(0.0, 1.0))  = 0.35
        _ScanlineSpeed                  ("Scanline Scroll Speed", Float)       = 3.0
        _ScanlineFreq                   ("Scanline Frequency", Float)          = 40.0
        _ScanlineAmount                 ("Scanline Intensity", Range(0.0, 0.4))= 0.12
    }

    SubShader
    {
        Tags
        {
            "Queue"             = "Transparent+50"
            "RenderType"        = "Transparent"
            "IgnoreProjector"   = "True"
            "RenderPipeline"    = "UniversalPipeline"
        }

        Cull Back
        ZWrite Off
        ZTest Greater       // Only draw pixels occluded behind buildings/obstacles
        Blend SrcAlpha OneMinusSrcAlpha

        Stencil
        {
            Ref 16
            Comp NotEqual
            Pass Keep
        }

        Pass
        {
            Name "UnitXRaySilhouette"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float3 positionWS   : TEXCOORD0;
                float3 normalWS     : TEXCOORD1;
                float3 viewDirWS    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _SilhouetteColor;
                float4 _CustomSilhouetteColor;
                float  _RimPower;
                float  _RimIntensity;
                float  _InnerAlpha;
                float  _ScanlineSpeed;
                float  _ScanlineFreq;
                float  _ScanlineAmount;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _CustomSilhouetteColor_Instanced)
            UNITY_INSTANCING_BUFFER_END(Props)

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS);

                output.positionCS = vertexInput.positionCS;
                output.positionWS = vertexInput.positionWS;
                output.normalWS   = normalInput.normalWS;
                output.viewDirWS  = GetWorldSpaceNormalizeViewDir(vertexInput.positionWS);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float4 baseColor = _SilhouetteColor;
                #if defined(UNITY_INSTANCING_ENABLED)
                    float4 customCol = UNITY_ACCESS_INSTANCED_PROP(Props, _CustomSilhouetteColor_Instanced);
                    if (customCol.a > 0.01)
                    {
                        baseColor = customCol;
                    }
                    else if (_CustomSilhouetteColor.a > 0.01)
                    {
                        baseColor = _CustomSilhouetteColor;
                    }
                #else
                    if (_CustomSilhouetteColor.a > 0.01)
                    {
                        baseColor = _CustomSilhouetteColor;
                    }
                #endif

                float3 normal = normalize(input.normalWS);
                float3 viewDir = normalize(input.viewDirWS);

                // Tactical Fresnel rim: glowing bright edge outline
                float NdotV = saturate(dot(normal, viewDir));
                float fresnel = pow(1.0 - NdotV, _RimPower) * _RimIntensity;

                // Subtle tactical scanline holographic feel
                float scanline = sin((input.positionWS.y + _Time.y * _ScanlineSpeed) * _ScanlineFreq) * 0.5 + 0.5;
                float scanMod = 1.0 - (scanline * _ScanlineAmount);

                // Combine body fill with edge outline
                float alpha = saturate(baseColor.a * (_InnerAlpha + fresnel)) * scanMod;
                float3 col = baseColor.rgb * (1.0 + fresnel * 0.8) * scanMod;

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
