// Full-resolution premultiplied composite for PlumeTileRenderer: draws ONLY
// the tight screen-space bounding quad of active smoke particles.
// In 1x1 mode reads _PlumeTileTex directly; in adaptive VRS mode reads
// hardware-bilinear _PlumeHalfTex on smooth interiors and exact 1x1
// _PlumeTileTex on every geometric depth silhouette edge (_PlumeEdgeFlag).
Shader "RealisticFiring/PlumeTileComposite"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha
        ColorMask RGB

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            Texture2D<half4> _PlumeTileTex;
            Texture2D<half4> _PlumeHalfTex;
            Texture2D<float> _PlumeEdgeFlag;
            SamplerState sampler_linear_clamp;

            // Tight screen-space UV bounds (minU, minV, maxU, maxV), in [0, 1].
            float4 _PlumeTileRect;
            // Half-res UV clamp bounds (minU, minV, maxU, maxV) inside active tile bbox.
            float4 _PlumeHalfClamp;
            // xy = 1 / (halfW * 2, halfH * 2)
            float4 _PlumeHalfInvSize;
            float _PlumeTileReady;
            float _PlumeTileFlipY;
            float _PlumeTileVrs;

            struct appdata
            {
                float4 vertex : POSITION; // xy in [0, 1] unit quad
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            v2f vert(appdata v)
            {
                v2f o;
                if (_PlumeTileReady < 0.5)
                {
                    o.pos = float4(2, 2, 2, 1);
                    return o;
                }
                float2 uv = lerp(_PlumeTileRect.xy, _PlumeTileRect.zw, v.vertex.xy);
                float clipX = uv.x * 2.0 - 1.0;
                // D3D11 RT UV.y = 0 maps to clip.y = +1 when UV starts at top.
                float clipY = _PlumeTileFlipY > 0.5 ? (1.0 - uv.y * 2.0) : (uv.y * 2.0 - 1.0);
                o.pos = float4(clipX, clipY, 0.5, 1.0);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                int2 px = int2(i.pos.xy);
                half4 col;
                if (_PlumeTileVrs > 0.5)
                {
                    int2 qPx = px >> 1;
                    float isEdge = _PlumeEdgeFlag.Load(int3(qPx, 0)).r;
                    if (isEdge > 0.5)
                    {
                        col = _PlumeTileTex.Load(int3(px, 0));
                    }
                    else
                    {
                        float2 huv = clamp(i.pos.xy * _PlumeHalfInvSize.xy, _PlumeHalfClamp.xy, _PlumeHalfClamp.zw);
                        // Never bilinearly filter across an adjacent depth-silhouette edge quad:
                        // prevents background smoke from bleeding onto foreground stack/smokebox metal.
                        float edgeTouch = _PlumeEdgeFlag.SampleLevel(sampler_linear_clamp, huv, 0).r;
                        if (edgeTouch > 0.001)
                            col = _PlumeHalfTex.Load(int3(qPx, 0));
                        else
                            col = _PlumeHalfTex.SampleLevel(sampler_linear_clamp, huv, 0);
                    }
                }
                else
                {
                    col = _PlumeTileTex.Load(int3(px, 0));
                }
                if (col.a <= 0.0h)
                    discard;
                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
