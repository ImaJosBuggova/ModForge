#if OPENGL
#define SV_POSITION POSITION
#define VS_PROFILE vs_3_0
#define PS_PROFILE ps_3_0
#else
#define VS_PROFILE vs_4_0
#define PS_PROFILE ps_4_0
#endif

float4x4 ViewProjection;
float4x4 LightViewProjection;
float WorldLight;
float ShadowStrength;
float ShadowTexelSize;
float Cutout;
texture BlockTexture;
texture ShadowMap;
sampler BlockSampler = sampler_state { Texture = <BlockTexture>; };
sampler ShadowSampler = sampler_state
{
    Texture = <ShadowMap>;
    MinFilter = Point;
    MagFilter = Point;
    MipFilter = None;
    AddressU = Clamp;
    AddressV = Clamp;
};

struct VertexInput
{
    float4 Position : POSITION0;
    float4 Color : COLOR0;
    float2 TexCoord : TEXCOORD0;
};
struct VertexOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 TexCoord : TEXCOORD0;
    float4 LightPosition : TEXCOORD1;
};

VertexOutput MainVertex(VertexInput input)
{
    VertexOutput output;
    output.Position = mul(input.Position, ViewProjection);
    output.LightPosition = mul(input.Position, LightViewProjection);
    output.Color = input.Color;
    output.TexCoord = input.TexCoord;
    return output;
}

VertexOutput DepthVertex(VertexInput input)
{
    VertexOutput output = MainVertex(input);
    output.Position = output.LightPosition;
    return output;
}

float4 PackDepth(float depth)
{
    float3 encoded = frac(depth * float3(1.0, 255.0, 65025.0));
    encoded.xy -= encoded.yz / 255.0;
    return float4(encoded, 1.0);
}

float4 DepthPixel(VertexOutput input) : COLOR0
{
    float alpha = tex2D(BlockSampler, input.TexCoord).a;
    if (Cutout > 0.5) clip(alpha - 0.5);
    return PackDepth(min(input.LightPosition.z / input.LightPosition.w, 0.99999));
}

float ShadowSample(float2 uv, float receiverDepth)
{
    float3 packed = tex2D(ShadowSampler, uv).rgb;
    float depth = dot(packed, float3(1.0, 1.0 / 255.0, 1.0 / 65025.0));
    return receiverDepth - 0.0015 > depth ? 1.0 : 0.0;
}

float4 MainPixel(VertexOutput input) : COLOR0
{
    float4 color = tex2D(BlockSampler, input.TexCoord) * input.Color;
    if (Cutout > 0.5) clip(color.a - 0.5);
    float3 light = input.LightPosition.xyz / input.LightPosition.w;
    float2 uv = float2(light.x * 0.5 + 0.5, 0.5 - light.y * 0.5);
    float2 uvDx = ddx(uv);
    float2 uvDy = ddy(uv);
    float depthDx = ddx(light.z);
    float depthDy = ddy(light.z);
    float determinant = uvDx.x * uvDy.y - uvDx.y * uvDy.x;
    float2 depthGradient = 0.0;
    // Account for receiver slope when comparing neighboring shadow-map texels.
    if (abs(determinant) > 0.0000000001)
        depthGradient = float2(depthDx * uvDy.y - depthDy * uvDx.y,
            uvDx.x * depthDy - uvDy.x * depthDx) / determinant;
    float shadow = 0.0;
    if (light.z > 0.0 && light.z < 1.0 && all(uv >= 0.0) && all(uv <= 1.0))
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        [unroll]
        for (int y = -1; y <= 1; y++)
        {
            float2 offset = float2(x, y) * ShadowTexelSize;
            float receiver = light.z + clamp(dot(depthGradient, offset), -0.005, 0.005);
            shadow += ShadowSample(uv + offset, receiver);
        }
        float edge = min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y));
        shadow *= ShadowStrength / 9.0 * saturate(edge / (ShadowTexelSize * 2.0));
    }
    return float4(color.rgb * WorldLight * (1.0 - shadow), color.a);
}

technique ShadowDepth { pass P0 { VertexShader = compile VS_PROFILE DepthVertex(); PixelShader = compile PS_PROFILE DepthPixel(); } }
technique ShadowColor { pass P0 { VertexShader = compile VS_PROFILE MainVertex(); PixelShader = compile PS_PROFILE MainPixel(); } }
