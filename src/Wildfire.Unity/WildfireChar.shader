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
                // Follow the grain of the source so dark cracks in bark and
                // joints between planks still read through the char.
                float wood = sqrt(saturate(dot(rgb, float3(.213, .715, .072))));
                float ridges = grain(i.uv * float2(91, 43));
                float patches = grain(i.uv * float2(14, 19) + ridges * .42);
                float scar = smoothstep(.20, .80, .60 * patches + .40 * ridges);
                float3 charcoal = float3(.005, .006, .007) + float3(.061, .058, .057) * wood * wood;
                float3 timber = float3(.010, .008, .006) + float3(.090, .060, .038) * wood;
                float3 soot = lerp(charcoal, timber, .55 * (1 - scar));
                // A lighter crust at high-contrast edges keeps the shape of
                // boards at night without covering them in white flecks.
                float edge = saturate(fwidth(wood) * 6);
                float crest = smoothstep(.40, .80, .57 * wood + .30 * ridges + .13 * patches);
                float3 baked = soot + float3(.196, .186, .176) * crest * (.30 + .70 * edge);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    baked = LinearToGammaSpace(baked);
                #endif
                return float4(baked, source.a);
            }
            ENDCG
        }
    }
}
