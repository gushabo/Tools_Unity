Shader "Hidden/tsitski/Texture Array Blit"
{
    Properties
    {
        _MainTex("Texture", 2D) = "white" {}
        _Mode("Mode", Float) = 0
    }

    SubShader
    {
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex BlitVertex
            #pragma fragment BlitFragment
            // Built-in include, so it compiles in every render pipeline
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Mode;

            struct BlitAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct BlitVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            BlitVaryings BlitVertex(BlitAttributes input)
            {
                BlitVaryings output;
                output.positionCS = UnityObjectToClipPos(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float4 BlitFragment(BlitVaryings input) : SV_Target
            {
                float4 color = tex2D(_MainTex, input.uv);
                if (_Mode > 0.5)
                    return float4(1.0, color.g, 1.0, color.a * color.r); // RG or AG normal map to AG
                return color;
            }
            ENDHLSL
        }
    }
}
