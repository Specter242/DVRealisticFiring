// Full-resolution premultiplied composite for FireboxOffscreen's adaptive
// analytic compute raymarcher: draws ONLY the tight screen-space bounding quad
// of the firebox / firehole. Reads hardware-bilinear _FireHalfTex on smooth
// interiors, point-clamped _FireHalfTex adjacent to depth edges, and exact 1x1
// _FireTileTex on every geometric depth silhouette edge (_FireEdgeFlag).
Shader "RealisticFiring/FireboxTileComposite"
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

            Texture2D<half4> _FireTileTex;
            Texture2D<half4> _FireHalfTex;
            Texture2D<float> _FireEdgeFlag;
            SamplerState sampler_linear_clamp;

            // Tight screen-space UV bounds (minU, minV, maxU, maxV), in [0, 1].
            float4 _FireTileRect;
            // Rect-local pixel origin and dimensions (originX, originY, rectW - 1, rectH - 1).
            float4 _FireTileOrigin;
            // Half-res UV clamp bounds (minU, minV, maxU, maxV) inside rect-local RT.
            float4 _FireHalfClamp;
            // xy = 0.5 / halfRectW, 0.5 / halfRectH
            float4 _FireHalfInvSize;
            float _FireTileReady;
            float _FireTileFlipY;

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
                if (_FireTileReady < 0.5)
                {
                    o.pos = float4(2, 2, 2, 1);
                    return o;
                }
                float2 uv = lerp(_FireTileRect.xy, _FireTileRect.zw, v.vertex.xy);
                float clipX = uv.x * 2.0 - 1.0;
                float clipY = _FireTileFlipY > 0.5 ? (1.0 - uv.y * 2.0) : (uv.y * 2.0 - 1.0);
                o.pos = float4(clipX, clipY, 0.5, 1.0);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 localPos = i.pos.xy - _FireTileOrigin.xy;
                float2 huv = clamp(localPos * _FireHalfInvSize.xy, _FireHalfClamp.xy, _FireHalfClamp.zw);
                float edgeTouch = _FireEdgeFlag.SampleLevel(sampler_linear_clamp, huv, 0).r;
                half4 col;
                if (edgeTouch <= 0.001)
                {
                    col = _FireHalfTex.SampleLevel(sampler_linear_clamp, huv, 0);
                }
                else
                {
                    int2 localPx = clamp(int2(localPos), int2(0, 0), int2(_FireTileOrigin.zw));
                    int2 qLocal = localPx >> 1;
                    float isEdge = _FireEdgeFlag.Load(int3(qLocal, 0)).r;
                    if (isEdge > 0.5)
                    {
                        col = _FireTileTex.Load(int3(localPx, 0));
                    }
                    else
                    {
                        // Edge-masked bilinear filter over non-edge _FireHalfTex neighbors: avoids both
                        // bleeding from uninitialized edge slots and harsh 2x2 point-sampled staircases.
                        int2 maxQ = int2(_FireTileOrigin.zw) >> 1;
                        float2 qf = localPos * 0.5 - 0.5;
                        int2 q0 = clamp(int2(floor(qf)), int2(0, 0), maxQ);
                        int2 q1 = min(q0 + int2(1, 1), maxQ);
                        float2 f = saturate(qf - float2(q0));

                        float w00 = (_FireEdgeFlag.Load(int3(q0.x, q0.y, 0)).r <= 0.5) ? (1.0 - f.x) * (1.0 - f.y) : 0.0;
                        float w10 = (_FireEdgeFlag.Load(int3(q1.x, q0.y, 0)).r <= 0.5) ? f.x * (1.0 - f.y) : 0.0;
                        float w01 = (_FireEdgeFlag.Load(int3(q0.x, q1.y, 0)).r <= 0.5) ? (1.0 - f.x) * f.y : 0.0;
                        float w11 = (_FireEdgeFlag.Load(int3(q1.x, q1.y, 0)).r <= 0.5) ? f.x * f.y : 0.0;
                        float wSum = w00 + w10 + w01 + w11;
                        if (wSum > 1e-4)
                        {
                            col = (half4)(
                                _FireHalfTex.Load(int3(q0.x, q0.y, 0)) * (half)w00 +
                                _FireHalfTex.Load(int3(q1.x, q0.y, 0)) * (half)w10 +
                                _FireHalfTex.Load(int3(q0.x, q1.y, 0)) * (half)w01 +
                                _FireHalfTex.Load(int3(q1.x, q1.y, 0)) * (half)w11) / (half)wSum;
                        }
                        else
                        {
                            col = _FireHalfTex.Load(int3(qLocal, 0));
                        }
                    }
                }
                if (col.a <= 0.0h && dot(col.rgb, 1.0h) <= 0.0h)
                    discard;
                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
