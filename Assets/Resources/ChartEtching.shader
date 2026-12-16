Shader "NaWaBa/Chart Etching"
{
    Properties { _MainTex ("Island", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            float luminance(float2 uv)
            {
                return dot(tex2D(_MainTex, uv).rgb, float3(.299, .587, .114));
            }

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float2 pixel = abs(_MainTex_TexelSize.xy) * 1.6;
                float value = luminance(uv);
                float outline = abs(value - luminance(uv + float2(pixel.x, 0)))
                              + abs(value - luminance(uv + float2(0, pixel.y)));
                float hatch = smoothstep(.48, .9, sin((uv.x + uv.y * .8) * 198));
                float shade = saturate((.7 - value) * 1.8);
                float edgeFade = 1 - smoothstep(.39, .51, length((uv - .5) * float2(.98, .85)));
                return fixed4(.24, .115, .04, saturate(outline * 5 + shade * (.27 + hatch * .62)) * edgeFade);
            }
            ENDCG
        }
    }
}
