Shader "Blueprint Tool/Connection Geometry"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
                half3 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings result;
                result.position = TransformObjectToHClip(input.position.xyz);
                result.normal = TransformObjectToWorldNormal(input.normal);
            #if defined(UNITY_COLORSPACE_GAMMA)
                result.color = input.color.rgb;
            #else
                result.color = SRGBToLinear(input.color.rgb);
            #endif
                return result;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normal);
                half lit = saturate(dot(normal, half3(-0.32h, 0.85h, -0.42h)));
                return half4(input.color * (0.64h + 0.36h * lit), 1);
            }
            ENDHLSL
        }
    }
}
