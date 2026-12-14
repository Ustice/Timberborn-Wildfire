// Bake once per source atlas. Leave coverage and the native model shader intact.
Shader "Wildfire/Char"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float grain(float2 uv)
            {
                float2 p = floor(uv);
                float2 f = frac(uv);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(p), hash(p + float2(1,0)), f.x),
                            lerp(hash(p + float2(0,1)), hash(p + 1), f.x), f.y);
            }
            float4 frag(v2f_img i) : SV_Target
            {
                float4 source = tex2D(_MainTex, i.uv);
                float3 rgb = source.rgb;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    rgb = GammaToLinearSpace(rgb);
                #endif
                float wood = sqrt(saturate(dot(rgb, float3(.213, .715, .072))));
                float ridges = grain(i.uv * float2(96, 27));
                float flecks = grain(i.uv * 215);
                float ash = smoothstep(.61, .87, .48 * ridges + .26 * flecks + .26 * wood);
                float3 soot = lerp(float3(.009, .008, .010), float3(.105, .070, .045),
                    saturate(wood * .95 + (ridges - .5) * .4));
                float3 baked = lerp(soot, float3(.34, .315, .269), ash);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    baked = LinearToGammaSpace(baked);
                #endif
                return float4(baked, source.a);
            }
            ENDCG
        }
    }
}
