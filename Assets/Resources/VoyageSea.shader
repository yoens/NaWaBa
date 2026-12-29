Shader "NaWaBa/SkyIslandClouds"
{
    Properties { _Chart("Flight history", 2D)="black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Chart);
            SAMPLER(sampler_Chart);
            CBUFFER_START(UnityPerMaterial)
                float4 _Flight;
                float4 _ChartSize;
                float4 _Beacon;
                float4 _Glow;
                float4 _Lit;
                float4 _Shade;
                float4 _Deep;
                float4 _Sky;
            CBUFFER_END
            struct Varyings
            {
                float4 pos:SV_POSITION;
                float3 normal:TEXCOORD0;
                float3 cloud:TEXCOORD1;
                float glow:TEXCOORD2;
            };
            Varyings vert(float3 pos:POSITION,float3 normal:NORMAL,float3 centre:TEXCOORD0)
            {
                Varyings o;
                float low=step(centre.y,-20);
                float2 uv=centre.xz/_ChartSize.xy+.5;
                float seen=SAMPLE_TEXTURE2D_LOD(_Chart,sampler_Chart,saturate(uv),0).r;
                // Edge texels must not extend the trail into the uncharted sky.
                float2 outside=abs(centre.xz)-_ChartSize.xy*.5;
                seen*=1-smoothstep(0,3,max(outside.x,outside.y));
                float d=distance(centre.xz,_Flight.xy);
                float open=max(smoothstep(.09,.78,seen),1-smoothstep(36,62,d))*(1-low);
                float phase=dot(centre.xz,float2(.19,.31))+_Time.y*.32;
                float3 p=centre+(pos-centre)*(1-open)*(1-low*_Flight.z);
                // A local dip in the bank exposes the skyline before the island is charted.
                float portRange=distance(p.xz,_Beacon.xy);
                float local=(1-smoothstep(18,103,portRange))*(1-low);
                float approach=_Beacon.z*local;
                p.y-=approach*16;
                p.y+=_Flight.z*6*(1-low)*(1-open);
                o.glow=local*_Beacon.w*smoothstep(.02,.4,_Beacon.z)*(1-open);
                float parting=open*(1-open)*(1-_Flight.z);
                p.xz+=(centre.xz-_Flight.xy)*(parting*.46);
                p.y+=sin(phase)*.75-open*3;
                p.x+=cos(phase*.75)*.65;
                float farFade=smoothstep(85,216,distance(_WorldSpaceCameraPos.xz,p.xz))*(1-_Flight.z);
                o.cloud=float3(low,farFade,saturate((p.y+5-6*_Flight.z)*.045));
                o.pos=TransformObjectToHClip(p);
                o.normal=normal;
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 n=normalize(i.normal);
                float light=saturate(dot(n,normalize(float3(-.45,.8,-.36)))*.52+.48);
                float3 col=lerp(_Shade.rgb,_Lit.rgb,smoothstep(.18,1.05,light*.60+i.cloud.z*.38));
                col=lerp(col,_Deep.rgb*(1+light*.4),i.cloud.x);
                col=lerp(col,_Glow.rgb,i.glow*.44);
                return half4(lerp(col,_Sky.rgb,i.cloud.y),1);
            }
            ENDHLSL
        }
    }
}
