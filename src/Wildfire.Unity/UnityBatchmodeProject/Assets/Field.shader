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
            #include "Field.cginc"

            Varying vert(float4 vertex:POSITION, float2 uv:TEXCOORD0)
            {
                return Billboard((uint)vertex.x,vertex.y,uv);
            }
            ENDCG
        }
    }
}
