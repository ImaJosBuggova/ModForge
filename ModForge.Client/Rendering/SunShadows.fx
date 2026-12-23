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
float TerrainLighting;
float TerrainTransparency;
float ShadowStrength;
float SunStrength;
float ShadowTexelSize;
float Cutout;
float UseNormalMap;
float UseSpecularMap;
float3 CameraPosition;
texture BlockTexture;
texture ShadowMap;
texture NormalMap;
texture SpecularMap;
sampler BlockSampler : register(s0) = sampler_state { Texture = <BlockTexture>; };
sampler NormalSampler : register(s2) = sampler_state
{
    Texture = <NormalMap>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = None;
    AddressU = Wrap;
    AddressV = Wrap;
};
sampler SpecularSampler : register(s3) = sampler_state
{
    Texture = <SpecularMap>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = None;
    AddressU = Wrap;
    AddressV = Wrap;
};
sampler ShadowSampler : register(s1) = sampler_state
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
    float4 LocalLightPositionRadius : TEXCOORD1;
    float4 LocalLightColorSky : TEXCOORD2;
    float4 SkyColor : TEXCOORD3;
};
struct VertexOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 TexCoord : TEXCOORD0;
    float4 LightPosition : TEXCOORD1;
    float3 WorldPosition : TEXCOORD2;
    float3 SunDirection : TEXCOORD3;
    float4 LocalLightDirectionRadius : TEXCOORD4;
    float4 LocalLightColorSky : TEXCOORD5;
    float3 SkyColor : TEXCOORD6;
};

VertexOutput MainVertex(VertexInput input)
{
    VertexOutput output;
    output.Position = mul(input.Position, ViewProjection);
    output.LightPosition = mul(input.Position, LightViewProjection);
    output.Color = input.Color;
    output.TexCoord = input.TexCoord;
    output.WorldPosition = input.Position.xyz;
    output.LocalLightDirectionRadius = float4(input.LocalLightPositionRadius.xyz - input.Position.xyz,
        input.LocalLightPositionRadius.w);
    output.LocalLightColorSky = input.LocalLightColorSky;
    output.SkyColor = input.SkyColor.rgb;
    // Orthographic light depth grows away from the sun, so its world gradient points opposite to it.
    output.SunDirection = -normalize(float3(
        mul(float4(1, 0, 0, 0), LightViewProjection).z,
        mul(float4(0, 1, 0, 0), LightViewProjection).z,
        mul(float4(0, 0, 1, 0), LightViewProjection).z));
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

float3 SafeNormalize(float3 value)
{
    return value * rsqrt(max(dot(value, value), 1e-20));
}

// The tangent frame comes from derivatives, so chunk vertices need no normals or tangents.
float3 SurfaceNormal(float3 position, float2 texCoord)
{
    float3 positionDx = ddx(position);
    float3 positionDy = ddy(position);
    float2 texDx = ddx(texCoord);
    float2 texDy = ddy(texCoord);
    float orientation = texDx.x * texDy.y - texDx.y * texDy.x < 0.0 ? -1.0 : 1.0;
    float3 tangent = SafeNormalize((positionDx * texDy.y - positionDy * texDx.y) * orientation);
    // Texture V grows downwards while the normal map's green axis points up.
    float3 up = SafeNormalize((positionDx * texDy.x - positionDy * texDx.x) * orientation);
    float3 normal = SafeNormalize(cross(tangent, up));
    float3 sample = tex2D(NormalSampler, texCoord).xyz * 2.0 - 1.0;
    return SafeNormalize(lerp(normal,
        SafeNormalize(tangent * sample.x + up * sample.y + normal * sample.z), UseNormalMap));
}

// Metallic-roughness Cook-Torrance BRDF, with Schlick Fresnel and GGX masking.
float3 SurfaceBrdf(float3 albedo, float3 normal, float3 view, float3 sun, float3 material, float diffuseAmount)
{
    float roughness = clamp(material.r, 0.1, 1.0);
    float metallic = saturate(material.g);
    float3 f0 = lerp(0.08 * material.b, albedo, metallic);
    float3 halfVector = SafeNormalize(view + sun);
    float nv = saturate(dot(normal, view));
    float nl = saturate(dot(normal, sun));
    float nh = saturate(dot(normal, halfVector));
    float vh = saturate(dot(view, halfVector));
    float a = roughness * roughness;
    float a2 = a * a;
    float d = nh * nh * (a2 - 1.0) + 1.0;
    float distribution = a2 / max(3.14159265 * d * d, 0.00001);
    float k = (roughness + 1.0) * (roughness + 1.0) / 8.0;
    float geometry = (nv / max(nv * (1.0 - k) + k, 0.00001)) *
        (nl / max(nl * (1.0 - k) + k, 0.00001));
    float3 fresnel = f0 + (1.0 - f0) * pow(1.0 - vh, 5.0);
    float3 specular = distribution * geometry * fresnel / max(4.0 * nv * nl, 0.00001);
    float3 diffuse = (1.0 - fresnel) * (1.0 - metallic) * albedo / 3.14159265;
    return (diffuse * diffuseAmount + specular) * nl;
}

float4 MainPixel(VertexOutput input) : COLOR0
{
    float4 textureColor = tex2D(BlockSampler, input.TexCoord);
    float3 illumination = lerp(input.Color.rgb,
        max(input.Color.rgb, input.SkyColor * WorldLight), TerrainLighting);
    float4 color = textureColor * float4(illumination, input.Color.a);
    if (Cutout > 0.5) clip(color.a - 0.5);
    float3 light = input.LightPosition.xyz / input.LightPosition.w;
    float2 uv = float2(light.x * 0.5 + 0.5, 0.5 - light.y * 0.5);
    float2 uvDx = ddx(uv);
    float2 uvDy = ddy(uv);
    float depthDx = ddx(light.z);
    float depthDy = ddy(light.z);
    float determinant = uvDx.x * uvDy.y - uvDx.y * uvDy.x;
    float2 depthGradient = 0.0;
    // Account for receiver slope at each sampled texel center.
    if (abs(determinant) > 0.0000000001)
        depthGradient = float2(depthDx * uvDy.y - depthDy * uvDx.y,
            uvDx.x * depthDy - uvDy.x * depthDx) / determinant;
    float shadow = 0.0;
    if (ShadowStrength > 0.0 && light.z > 0.0 && light.z < 1.0 && all(uv >= 0.0) && all(uv <= 1.0))
    {
        float2 texel = uv / ShadowTexelSize - 0.5;
        float2 baseTexel = floor(texel);
        float2 fraction = frac(texel);
        [unroll]
        for (int x = 0; x <= 1; x++)
        [unroll]
        for (int y = 0; y <= 1; y++)
        {
            float2 sampleUv = clamp((baseTexel + float2(x, y) + 0.5) * ShadowTexelSize,
                0.5 * ShadowTexelSize, 1.0 - 0.5 * ShadowTexelSize);
            float receiver = light.z + dot(depthGradient, sampleUv - uv);
            float weight = (x == 0 ? 1.0 - fraction.x : fraction.x) *
                (y == 0 ? 1.0 - fraction.y : fraction.y);
            shadow += ShadowSample(sampleUv, receiver) * weight;
        }
        float edge = min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y));
        shadow *= ShadowStrength * saturate(edge / (ShadowTexelSize * 2.0));
    }
    float3 normal = SurfaceNormal(input.WorldPosition, input.TexCoord);
    float3 sun = SafeNormalize(input.SunDirection);
    float3 view = SafeNormalize(CameraPosition - input.WorldPosition);
    float3 material = lerp(float3(0.85, 0.0, 0.5), tex2D(SpecularSampler, input.TexCoord).rgb,
        UseSpecularMap);
    float3 albedo = pow(max(color.rgb, 0.0), 2.2);
    float sunlit = saturate(SunStrength - shadow / 0.55);
    // The ambient term approximates sky illumination; no environment reflections are available.
    float3 daytime = 0.32 * albedo + 2.5 * sunlit * SurfaceBrdf(albedo, normal, view, sun, material, 1.0);
    float3 linearColor = lerp(albedo, daytime, SunStrength * input.LocalLightColorSky.w);
    float3 localVector = input.LocalLightDirectionRadius.xyz;
    float attenuation = saturate(1.0 - length(localVector) / max(input.LocalLightDirectionRadius.w, 0.00001));
    float3 localDirection = SafeNormalize(localVector);
    float3 localSpecular = 2.5 * input.LocalLightColorSky.xyz * attenuation *
        SurfaceBrdf(pow(max(textureColor.rgb, 0.0), 2.2), normal, view, localDirection, material, 0.0);
    float available = max(0.0, 1.0 - max(linearColor.r, max(linearColor.g, linearColor.b)));
    float peak = max(localSpecular.r, max(localSpecular.g, localSpecular.b));
    linearColor += localSpecular * min(1.0, available / max(peak, 0.00001));
    float opacity = 1.0 - TerrainTransparency;
    return float4(pow(max(linearColor, 0.0), 1.0 / 2.2) * opacity, color.a * opacity);
}

technique ShadowDepth { pass P0 { VertexShader = compile VS_PROFILE DepthVertex(); PixelShader = compile PS_PROFILE DepthPixel(); } }
technique ShadowColor { pass P0 { VertexShader = compile VS_PROFILE MainVertex(); PixelShader = compile PS_PROFILE MainPixel(); } }
