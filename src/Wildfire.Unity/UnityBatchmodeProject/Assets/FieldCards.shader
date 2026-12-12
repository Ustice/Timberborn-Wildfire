Shader "Wildfire/Research/FieldCards"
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
            #include "Field.cginc"

            StructuredBuffer<uint> Visible;
            StructuredBuffer<int2> Active;

            Varying vert(uint id:SV_VertexID)
            {
                uint corner=id%6;
                float2 uv=float2(corner==1 || corner==2 || corner==4 ? 1 : -1,
                                 corner==2 || corner>=4 ? 1 : -1);
                uint quad=id/6;
                uint smoke=Visible[0];
                if(quad<smoke) return Billboard(Visible[quad+1],0,uv);
                uint flame=quad-smoke;
                int2 tree=Active[flame/200];
                return Billboard(SmokeCount+(uint)tree.x*200+flame%200,tree.y,uv);
            }
            ENDCG
        }
    }
}
