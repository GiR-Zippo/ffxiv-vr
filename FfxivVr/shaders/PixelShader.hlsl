struct VertexShaderOutput
{
    float4 position : SV_POSITION;
    float2 texcoord : TEXCOORD;
};

cbuffer PixelShaderConstants
{
    int mode;
    float gamma, sharpness, padding2;
    float4 constantColor;
    float2 uvScale;
    float2 uvOffset;
};

Texture2D tex;
SamplerState tex_sampler;

float4 main(VertexShaderOutput vertexShaderOutput) : SV_TARGET
{
    float4 color;
    float2 texCoord = vertexShaderOutput.texcoord * uvScale + uvOffset;
    if (mode == 0)
    {
        float4 c = tex.Sample(tex_sampler, texCoord);
        if (sharpness > 0)
        {
            float3 n = tex.Sample(tex_sampler, texCoord, int2(0, -1)).rgb;
            float3 s = tex.Sample(tex_sampler, texCoord, int2(0, 1)).rgb;
            float3 w = tex.Sample(tex_sampler, texCoord, int2(-1, 0)).rgb;
            float3 e = tex.Sample(tex_sampler, texCoord, int2(1, 0)).rgb;
            float3 mn = min(c.rgb, min(min(n, s), min(w, e)));
            float3 mx = max(c.rgb, max(max(n, s), max(w, e)));
            float3 amp = sqrt(saturate(min(mn, 1 - mx) / max(mx, 0.0001)));
            float3 k = -amp * lerp(0.125, 0.2, sharpness);
            c.rgb = saturate((c.rgb + (n + s + w + e) * k) / (1 + 4 * k));
        }
        color = c * constantColor;
    }
    else if (mode == 1) // Draw circle
    {
        float d2 = length(texCoord - float2(0.5, 0.5));
        if (d2 < 0.5)
        {
            color = constantColor;
        }
        else
        {
            color = float4(0, 0, 0, 0);
        }
    }
    else if (mode == 2) // Fill mode
    {
        color = constantColor;
    }
    else
    {
        color = float4(1, 0, 0, 1);
    }
    
    // Apply gamma, not sure why but this does fix it
    return float4(pow(abs(color.r), gamma), pow(abs(color.g), gamma), pow(abs(color.b), gamma), color.a);
}