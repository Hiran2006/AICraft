Shader "Custom/VoxelGreedyURP"
{
    Properties
    {
        _BlockTextures ("Block Texture Array", 2DArray) = "" {}
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma require 2darray
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex   : POSITION;
                float3 normal   : NORMAL;
                float2 uv       : TEXCOORD0;
                float  texIndex : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos      : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float2 uv       : TEXCOORD1;
                float  texIndex : TEXCOORD2;
            };

            UNITY_DECLARE_TEX2DARRAY(_BlockTextures);

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.texIndex = v.texIndex;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 tiledUV = frac(i.uv);
                float2 dx = ddx(i.uv);
                float2 dy = ddy(i.uv);

                fixed4 albedo = _BlockTextures.SampleGrad(sampler_BlockTextures, float3(tiledUV, i.texIndex), dx, dy);

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float ndotl = saturate(dot(normalize(i.normalWS), lightDir));
                float3 ambient = float3(0.42, 0.45, 0.50);
                float3 lighting = ambient + float3(0.75, 0.73, 0.68) * ndotl;

                return fixed4(albedo.rgb * lighting, 1.0);
            }
            ENDCG
        }
    }
}