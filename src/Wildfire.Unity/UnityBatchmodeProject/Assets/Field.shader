Shader "Wildfire/Research/Field"
{
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" }
        ZWrite Off
        Cull Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "UnityCG.cginc"

            StructuredBuffer<float2> History;
            StructuredBuffer<float2> TreeRates;
            int Grove;
            uint Columns, SmokeCount;
            float Progress;
            float Burn, Clock, Wind, WindZ;
            float3 Origin;
            struct Varying {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            float randomValue(uint id,uint channel)
            {
                uint n=id*1664525u+channel*1013904223u;
                n^=n>>16; n*=0x7feb352du; n^=n>>15; n*=0x846ca68bu; n^=n>>16;
                return (n & 0x00ffffffu)/16777216.0;
            }

            Varying vert(float4 vertex:POSITION, float2 uv:TEXCOORD0)
            {
                uint index=(uint)vertex.x;
                float3 p=Origin;
                float size=0;
                float4 color=0;
                uint smoke=Grove ? SmokeCount : 12288;
                uint width=Grove ? 2*Columns : 32;
                if(index<smoke)
                {
                    float2 pair=History[index];
                    float density=lerp(pair.x,pair.y,Progress);
                    if(density>.001)
                    {
                        float3 cell=float3(index%width,(index/width)%24,index/(24*width));
                        p+=(cell+.5)*.5;
                        if(!Grove) p-=float3(6,0,4);
                        size=.57;
                        float alpha=Grove ? min(.085,density*.32) : min(.22,density*.68);
                        color=float4(lerp(float3(.33,.28,.24),float3(.075,.065,.06),saturate(density*3))*alpha,alpha);
                    }
                }
                else
                {
                    uint particle=index-smoke;
                    uint tree=particle/200;
                    float strength=Burn;
                    if(Grove)
                    {
                        float2 rates=TreeRates[tree];
                        strength=lerp(rates.x,rates.y,Progress);
                        p+=float3(tree%(width/2)+.5,vertex.y,tree/(width/2)+.5);
                    }
                    float born=floor((Clock-1)*50)-(particle%200);
                    if(born>=0 && strength>0)
                    {
                        uint id=(uint)born+tree*13007u;
                        float age=Clock-1-born*.02;
                        float u=age/(3+randomValue(id,5));
                        float angle=6.283*randomValue(id,2);
                        float r=.19+.48*randomValue(id,3);
                        float gust=min(age,max(Clock-4,0));
                        p+=float3(r*cos(angle)+.12*Wind*gust*gust,.35+age*(.75+.5*randomValue(id,1)),
                            r*sin(angle)+.11*sin(4*age+angle)+.12*WindZ*gust*gust);
                        size=(.135+.135*randomValue(id,8))*(1-smoothstep(.28,1,u))*strength;
                        float3 tint=lerp(float3(1,.38,.014),float3(1,.061,.003),smoothstep(.12,.78,u));
                        float a=saturate(1-u)*smoothstep(0,.1,u);
                        color=float4(tint*1.02*a,.64*a);
                    }
                }
                Varying result;
                float3 eye=mul(UNITY_MATRIX_V,float4(p,1)).xyz;
                eye.xy+=uv*size*(index<smoke ? float2(1,1) : float2(.88,1.36));
                result.pos=mul(UNITY_MATRIX_P,float4(eye,1));
                result.uv=uv;
                result.color=color;
                return result;
            }
            float4 frag(Varying v):SV_Target
            {
                return v.color*(1-smoothstep(.1,1,dot(v.uv,v.uv)));
            }
            ENDCG
        }
    }
}
