Shader "Custom/VoxelGreedyTransparent"
{
    Properties
    {
        _BlockTextures ("Block Texture Array", 2DArray) = "" {}
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma require 2darray
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex    : POSITION;
                float3 normal    : NORMAL;
                float2 uv        : TEXCOORD0;
                float  texIndex  : TEXCOORD1;
                float3 lightData : TEXCOORD2;
            };

            struct v2f
            {
                float4 pos       : SV_POSITION;
                float3 normalWS  : TEXCOORD0;
                float2 uv        : TEXCOORD1;
                float  texIndex  : TEXCOORD2;
                float3 lightData : TEXCOORD3;
                UNITY_FOG_COORDS(4)
            };

            UNITY_DECLARE_TEX2DARRAY(_BlockTextures);
            float _VoxelDayNightActive;
            float4 _VoxelSkyAmbient;
            float4 _VoxelSunColor;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.texIndex = v.texIndex;
                o.lightData = v.lightData;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float2 tiledUV = frac(i.uv);
                float2 dx = ddx(i.uv);
                float2 dy = ddy(i.uv);

                fixed4 albedo = _BlockTextures.SampleGrad(sampler_BlockTextures, float3(tiledUV, i.texIndex), dx, dy);

                float sky = i.lightData.x;
                float blockL = i.lightData.y;
                float ao = i.lightData.z;

                float3 skyColor = lerp(float3(0.40, 0.44, 0.51), _VoxelSkyAmbient.rgb * 1.06, _VoxelDayNightActive);
                float3 sunColor = lerp(float3(0.75, 0.73, 0.68), _VoxelSunColor.rgb, _VoxelDayNightActive);

                float3 n = normalize(i.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float ndotl = saturate(dot(n, lightDir));
                float3 skyAmbient = skyColor * max(sky, 0.16);
                float3 sunContrib = sunColor * ndotl * sky;
                float3 blockGlow = float3(1.00, 0.76, 0.42) * (blockL * blockL * 1.15 + blockL * 0.28);
                float3 lighting = (skyAmbient + sunContrib + blockGlow) * ao;

                fixed4 col = fixed4(albedo.rgb * lighting, albedo.a);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}
