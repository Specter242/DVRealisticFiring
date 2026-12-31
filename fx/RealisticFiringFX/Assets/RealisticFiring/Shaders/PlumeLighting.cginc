float    _PlumeLocalStrength;
float4   _PlumeLocalPlaces[3];    // xyz = world position, w = inverse range squared
float4   _PlumeLocalColors[3];

// Sample lamp distance and angle once per puff. The six-way textures give
// each pixel its own exposure underneath, in both renderers.
float3 LocalIllumination(float3 world)
{
    float3 sum = 0;
    [unroll] for (int k = 0; k < 3; k++)
    {
        float3 delta = world - _PlumeLocalPlaces[k].xyz;
        float r2 = dot(delta, delta);
        float fade = saturate(1 - r2 * _PlumeLocalPlaces[k].w);
        float below = saturate(delta.y * rsqrt(max(1.0, r2)));
        sum += _PlumeLocalColors[k].rgb * (fade * fade * below);
    }
    return min(sum, 0.8) * _PlumeLocalStrength;
}

half UnderLight(half fromBelow, half fromAbove)
{
    return fromBelow * saturate(0.4h + 1.5h * (fromBelow - fromAbove));
}
