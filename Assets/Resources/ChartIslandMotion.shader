Shader "NaWaBa/Chart Island Motion"
{
    Properties { _MainTex ("Map", 2D) = "white" {} }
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
            float4 _ChartRect;
            float _Phase;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 local = input.uv - .5;
                float radius = length(local * 2);
                float weight = 1 - smoothstep(.60, .99, radius);
                // Anchor the base and let the skyline rise and sway like a paper cutout.
                float height = smoothstep(-.35, .32, local.y);
                local.y -= (.5 - .5 * cos(_Phase)) * .047 * weight * height;
                local.x -= sin(_Phase) * .014 * weight * height;
                float2 uv = _ChartRect.xy + local * _ChartRect.zw;
                return fixed4(tex2D(_MainTex, uv).rgb, weight);
            }
            ENDCG
        }
    }
}
