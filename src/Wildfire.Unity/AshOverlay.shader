Shader "Wildfire/AshOverlay"
{
    Properties
    {
        _AshTex ("Ash Texture", 2D) = "white" {}
        _MaskTex ("Mask Texture", 2D) = "white" {}
        _MaxVisibleLevel ("Highest visible ground level", Float) = 65535
        _MaxOpacity ("Max Opacity", Range(0, 1)) = 0.9
        _Level1Coverage ("Level 1 Coverage", Range(0, 1)) = 0.30
        _Level2Coverage ("Level 2 Coverage", Range(0, 1)) = 0.65
        _Level3Coverage ("Level 3 Coverage", Range(0, 1)) = 0.92
        _CoverageSoftness ("Coverage Softness", Range(0, 0.2)) = 0.065
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZTest LEqual
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half4 _MainLightColor;

            // Every ground plane faces up. Sample the main light and ambient
            // sky once per vertex, with a cool minimum for moonlit ground.
            float3 GroundLight()
            {
                float3 sky = max(0.0, ShadeSH9(float4(0,1,0,1)));
                return clamp(.91 * _MainLightColor.rgb + .55 * sky, float3(.31,.40,.63), 1.);
            }

            sampler2D _AshTex;
            sampler2D _MaskTex;
            StructuredBuffer<uint> _CompanionFields;
            StructuredBuffer<uint> _AtmosphericFields;
            float _UseCompanionAsh;
            float _UseAtmosphericAsh;
            int _GridWidth;
            int _GridHeight;
            int _GridDepth;
            float _MaxVisibleLevel;
            float _MaxOpacity;
            float _Level1Coverage;
            float _Level2Coverage;
            float _Level3Coverage;
            float _CoverageSoftness;
            static const float AshBoundaryWarpCells = 0.13;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float3 groundLight : TEXCOORD3;
            };

            uint CompanionIndex(int x, int y, int z)
            {
                int clampedX = clamp(x, 0, max(_GridWidth - 1, 0));
                int clampedY = clamp(y, 0, max(_GridHeight - 1, 0));
                int clampedZ = clamp(z, 0, max(_GridDepth - 1, 0));
                return (uint)((clampedZ * _GridWidth * _GridHeight) + (clampedY * _GridWidth) + clampedX);
            }

            float2 CompanionAshAndContamination(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= _GridWidth || y >= _GridHeight || z >= _GridDepth)
                {
                    return float2(0.0, 0.0);
                }

                uint companion = _CompanionFields[CompanionIndex(x, y, z)];
                return float2(
                    (float)((companion >> 16) & 0x3u) / 3.0,
                    ((companion >> 18) & 0x3u) != 0u ? 1.0 : 0.0);
            }

            uint CompanionMaterialClass(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= _GridWidth || y >= _GridHeight || z >= _GridDepth)
                {
                    return 0u;
                }

                return _CompanionFields[CompanionIndex(x, y, z)] & 0xFFu;
            }

            bool IsAshLandingSurface(int x, int y, int z)
            {
                uint kind = CompanionMaterialClass(x, y, z);
                return kind == 1u || (kind >= 2u && kind <= 7u && CompanionMaterialClass(x, y, z - 1) != kind);
            }

            float2 AtmosphericFalloutAshAndContamination(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= _GridWidth || y >= _GridHeight || z >= _GridDepth)
                {
                    return float2(0.0, 0.0);
                }

                uint atmospheric = _AtmosphericFields[CompanionIndex(x, y, z)] & 0xFFFFu;
                uint ash = (atmospheric >> 9) & 0x7u;
                uint contamination = (atmospheric >> 12) & 0x7u;
                float ashLevel = (float)min(3u, ash) / 3.0;
                return float2(ashLevel, contamination != 0u ? 1.0 : 0.0);
            }

            // Stretch the world-space mask along a diagonal. The grain is
            // fixed to the terrain, including when the wind or camera turns.
            float2 DriftUV(float2 uv)
            {
                return float2(.8 * uv.x + .6 * uv.y, .8 * uv.y - .6 * uv.x);
            }

            // The picker and the gatherer classify the exact tile. Feather the
            // amount across like deposits without mixing their resource grades.
            float2 DepositAt(int2 tile, int z)
            {
                return _UseAtmosphericAsh > 0.5
                    ? AtmosphericFalloutAshAndContamination(tile.x, tile.y, z)
                    : CompanionAshAndContamination(tile.x, tile.y, z);
            }

            float LikeAsh(int2 tile, int z, float grade)
            {
                float2 nearby = DepositAt(tile, z);
                if (nearby.x <= 0.0 || nearby.y != grade) return 0.0;
                return IsAshLandingSurface(tile.x, tile.y, z) ? nearby.x : 0.0;
            }

            // Round the two exposed sides of a corner together. If both
            // sides connect but the diagonal is empty, fade towards that inlet.
            float AshEdgeDistance(float2 distanceToSide, float across, float along, float corner)
            {
                if (across > 0.0 && along > 0.0)
                    return corner > 0.0 ? 1.0 : length(distanceToSide);
                const float radius = .40;
                float2 exposed = float2(across == 0.0, along == 0.0);
                return radius - length(max(radius - distanceToSide, 0.0) * exposed);
            }

            // Amount, contamination grade and a separate silhouette. The
            // texture mask can stay opaque even at very low amounts.
            float3 FeatheredAsh(v2f i, float2 dx, float2 dy)
            {
                int z = (int)floor(i.uv2.y + .5);
                int2 tile = (int2)floor(i.worldPos.xz);
                float2 source = DepositAt(tile, z);
                float3 deposit = 0.0;
                UNITY_BRANCH
                if (source.x > 0.0 && IsAshLandingSurface(tile.x, tile.y, z))
                {
                    float2 offset = frac(i.worldPos.xz) - .5;
                    int2 side = (int2)step(0.0, offset) * 2 - 1;
                    float across = LikeAsh(tile + int2(side.x, 0), z, source.y);
                    float along = LikeAsh(tile + int2(0, side.y), z, source.y);
                    float corner = across > 0.0 || along > 0.0 ? LikeAsh(tile + side, z, source.y) : 0.0;

                    // Vary the width, keeping both sides of a seam at exactly
                    // half weight. Two diagonally isolated tiles never blend.
                    float2 distanceToSide = .5 - abs(offset);
                    float2 broad = float2(
                        tex2Dgrad(_MaskTex, i.uv + float2(.173, .619), dx, dy).r,
                        tex2Dgrad(_MaskTex, i.uv + float2(.731, .281), dx, dy).r);
                    float2 warp = (broad - .5) * (AshBoundaryWarpCells * 2.0);
                    float2 blend = .5 * (1.0 - smoothstep(0.0, .32 + warp, distanceToSide));
                    float amount = lerp(lerp(source.x, across, blend.x), lerp(along, corner, blend.x), blend.y);
                    deposit = float3(amount, source.y, AshEdgeDistance(distanceToSide, across, along, corner));
                }
                return deposit;
            }

            float CoverageForAsh(float ash)
            {
                float level = saturate(ash) * 3.0;
                if (level <= 1.0)
                {
                    return lerp(0.0, _Level1Coverage, level);
                }

                if (level <= 2.0)
                {
                    return lerp(_Level1Coverage, _Level2Coverage, level - 1.0);
                }

                return lerp(_Level2Coverage, _Level3Coverage, level - 2.0);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.color = v.color;
                o.uv = v.uv;
                o.uv2 = v.uv2;
                o.groundLight = GroundLight();
                // Each ground quad has one integral level. Collapse hidden
                // quads before rasterization, including worked soil and roots.
                o.vertex = v.uv2.y > _MaxVisibleLevel ? float4(0, 0, 0, 1) : UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Only the burned root owns this stain. The soft fringe can
                // cross onto adjacent ground, never hang in air over a cliff.
                if (i.uv2.x > 1.5)
                {
                    float2 root = abs(i.color.rg * 2.0 - 1.0);
                    int2 tile = (int2)floor(i.worldPos.xz);
                    int layer = (int)floor(i.uv2.y + 0.5);
                    uint kind = CompanionMaterialClass(tile.x, tile.y, layer);
                    // Layer 3 is clipped to a confirmed ground path on the CPU.
                    // Use exactly one pass even while the material grid catches up.
                    bool ordinary = kind <= 4u && IsAshLandingSurface(tile.x, tile.y, layer);
                    if (ordinary != (i.uv2.x < 2.5))
                        return fixed4(0, 0, 0, 0);
                    float grain = tex2D(_AshTex, i.uv * 1.8).r;
                    float breakup = tex2D(_MaskTex, i.uv * 2.3).r;
                    float dose = saturate(i.color.b);
                    // Align the bare patches across adjacent roots so that
                    // overlapping glazes leave some ground texture showing.
                    float flecks = tex2D(_MaskTex, i.uv * float2(5.3, 4.7) + .32).r;
                    float stain = smoothstep(.21, .77, 0.65 * breakup + .35 * flecks);
                    float edge = length(root) + (breakup - .50) * .28;
                    float scar = (1.0 - smoothstep(.44, .91 + .18 * dose, edge)) *
                        (1.0 - smoothstep(.84, 1.0, max(root.x, root.y)));
                    float charred = smoothstep(.24, .94, dose) * (.52 + .48 * stain);
                    float3 umber = float3(.27,.17,.11);
                    float3 coal = float3(.105,.094,.096);
                    float3 tint = lerp(umber, coal, charred) * (.74 + .54 * grain);
                    float density = lerp(.24, .79, stain) * (.78 + .26 * flecks);
                    return fixed4(tint * i.groundLight, scar * _MaxOpacity * sqrt(dose) * density);
                }

                // An applied dose covers the tile corner to corner. Loose fallout
                // keeps the irregular mask on the underlying elevation plane.
                if (i.uv2.x > 0.5)
                {
                    float grain = tex2D(_AshTex, i.uv).r;
                    float3 soil = lerp(float3(0.14, 0.065, 0.025), float3(0.38, 0.22, 0.085), grain);
                    return fixed4(soil * i.groundLight, saturate(_MaxOpacity * 0.73));
                }

                // Compute the gradients before skipping empty pixels. A quad
                // spans a whole level, even if only one tile holds ash.
                float2 dx = ddx(i.uv);
                float2 dy = ddy(i.uv);
                bool useCompanionAsh = _UseCompanionAsh > 0.5 && i.uv2.x >= 0.0;
                float3 deposit = useCompanionAsh
                    ? FeatheredAsh(i, dx, dy)
                    : float3(saturate(i.color.a), 0.0, 1.0);
                UNITY_BRANCH
                if (deposit.x <= 0.0 || deposit.z <= 0.0) return 0.0;

                float ash = tex2Dgrad(_AshTex, i.uv, dx, dy).r;
                // Thin deposits leave scattered flecks. Denser drifts join
                // across cells without planting a bright spot in each center.
                float bed = tex2Dgrad(_MaskTex, i.uv, dx, dy).r;
                float2 stretch = float2(3.5, 7.5);
                float streak = tex2Dgrad(_MaskTex, DriftUV(i.uv) * stretch + float2(.29, .43),
                    DriftUV(dx) * stretch, DriftUV(dy) * stretch).r;
                float fleck = tex2Dgrad(_MaskTex, i.uv * 15.0 + float2(.63, .17), dx * 15.0, dy * 15.0).r;
                float grain = .28 * bed + .42 * streak + .30 * fleck;
                float depth = CoverageForAsh(deposit.x);
                float fringe = 1.0 - smoothstep(.02, .31, deposit.z);
                float threshold = .735 - .42 * depth + .20 * fringe;
                float coverage = smoothstep(threshold - _CoverageSoftness, threshold + _CoverageSoftness, grain);
                float dust = .55 * smoothstep(.38, .78, fleck);
                coverage = max(coverage, dust) * smoothstep(0.0, .12, deposit.z);
                float opacity = lerp(.54, 1.0, smoothstep(.23, .77, grain));
                float3 mineral = lerp(float3(.49, .45, .42), float3(.92, .90, .83), ash);
                float3 tainted = lerp(float3(.32, .22, .38), float3(.78, .60, .86), ash);
                mineral = lerp(mineral, tainted, deposit.y);
                return fixed4(mineral * i.groundLight, saturate(coverage * _MaxOpacity * opacity));
            }
            ENDCG
        }
    }

    Fallback "Transparent/Diffuse"
}
