#ifndef TSITSKI_LAYERS_INCLUDED
#define TSITSKI_LAYERS_INCLUDED

#define TSITSKI_SLOTS 8
#define TSITSKI_WEIGHT_EPSILON 0.004

TEXTURE2D_ARRAY(_AlbedoArray);
SAMPLER(sampler_AlbedoArray);
TEXTURE2D_ARRAY(_NormalArray);
TEXTURE2D_ARRAY(_MaskArray);
SAMPLER(sampler_MaskArray);
TEXTURE2D(_LayerData);

struct TriplanarUV
{
    float2 uvX;
    float2 uvY;
    float2 uvZ;
    float2 dxX;
    float2 dyX;
    float2 dxY;
    float2 dyY;
    float2 dxZ;
    float2 dyZ;
    float3 blend;
    float3 axisSign;
};

struct LayerSurface
{
    half3 albedo;
    float3 normalWS;
    half metallic;
    half smoothness;
    half occlusion;
    half height;
};

float4 TsitskiLayerData(int layer, int row)
{
    return LOAD_TEXTURE2D_LOD(_LayerData, int2(layer, row), 0);
}

float3 TsitskiTriplanarBlend(float3 normalWS, float sharpness)
{
    float3 w = pow(abs(normalWS), sharpness);
    w /= max(w.x + w.y + w.z, 1e-5);
    w *= step(0.01, w);
    return w / max(w.x + w.y + w.z, 1e-5);
}

TriplanarUV TsitskiTriplanarUV(float3 positionWS, float3 normalWS, float3 dpdx, float3 dpdy, float sharpness)
{
    TriplanarUV t;
    t.blend = TsitskiTriplanarBlend(normalWS, sharpness);
    t.axisSign = step(0.0, normalWS) * 2.0 - 1.0;

    float3 s = t.axisSign;
    t.uvX = float2(positionWS.z * s.x, positionWS.y);
    t.uvY = float2(positionWS.x * s.y, positionWS.z);
    t.uvZ = float2(-positionWS.x * s.z, positionWS.y);
    t.dxX = float2(dpdx.z * s.x, dpdx.y);
    t.dyX = float2(dpdy.z * s.x, dpdy.y);
    t.dxY = float2(dpdx.x * s.y, dpdx.z);
    t.dyY = float2(dpdy.x * s.y, dpdy.z);
    t.dxZ = float2(-dpdx.x * s.z, dpdx.y);
    t.dyZ = float2(-dpdy.x * s.z, dpdy.y);
    return t;
}

float4 TsitskiSampleTriplanarGrad(TEXTURE2D_ARRAY_PARAM(tex, samplerTex), TriplanarUV t, float4 tiling, float layer)
{
    float4 result = 0;
    [branch] if (t.blend.x > 0)
        result += SAMPLE_TEXTURE2D_ARRAY_GRAD(tex, samplerTex, t.uvX * tiling.xy + tiling.zw, layer, t.dxX * tiling.xy, t.dyX * tiling.xy) * t.blend.x;
    [branch] if (t.blend.y > 0)
        result += SAMPLE_TEXTURE2D_ARRAY_GRAD(tex, samplerTex, t.uvY * tiling.xy + tiling.zw, layer, t.dxY * tiling.xy, t.dyY * tiling.xy) * t.blend.y;
    [branch] if (t.blend.z > 0)
        result += SAMPLE_TEXTURE2D_ARRAY_GRAD(tex, samplerTex, t.uvZ * tiling.xy + tiling.zw, layer, t.dxZ * tiling.xy, t.dyZ * tiling.xy) * t.blend.z;
    return result;
}

float4 TsitskiSampleTriplanarLod(TEXTURE2D_ARRAY_PARAM(tex, samplerTex), TriplanarUV t, float4 tiling, float layer, float lod)
{
    float4 result = 0;
    [branch] if (t.blend.x > 0)
        result += SAMPLE_TEXTURE2D_ARRAY_LOD(tex, samplerTex, t.uvX * tiling.xy + tiling.zw, layer, lod) * t.blend.x;
    [branch] if (t.blend.y > 0)
        result += SAMPLE_TEXTURE2D_ARRAY_LOD(tex, samplerTex, t.uvY * tiling.xy + tiling.zw, layer, lod) * t.blend.y;
    [branch] if (t.blend.z > 0)
        result += SAMPLE_TEXTURE2D_ARRAY_LOD(tex, samplerTex, t.uvZ * tiling.xy + tiling.zw, layer, lod) * t.blend.z;
    return result;
}

void TsitskiNormalizeSlots(inout float weights[TSITSKI_SLOTS])
{
    float total = 0;
    [unroll] for (int i = 0; i < TSITSKI_SLOTS; i++)
        total += weights[i];

    if (total < 1e-4)
    {
        weights[0] = 1;
        total = 1;
    }

    [unroll] for (int j = 0; j < TSITSKI_SLOTS; j++)
        weights[j] /= total;
}

void TsitskiHeightBlend(inout float weights[TSITSKI_SLOTS], float heights[TSITSKI_SLOTS], float heightBlend)
{
    [branch] if (heightBlend <= 0)
        return;

    float transition = lerp(1.0, 0.04, heightBlend);
    float maxHeight = -1;
    [unroll] for (int i = 0; i < TSITSKI_SLOTS; i++)
        if (weights[i] > TSITSKI_WEIGHT_EPSILON)
            maxHeight = max(maxHeight, heights[i] + weights[i]);

    float total = 0;
    float blended[TSITSKI_SLOTS];
    [unroll] for (int j = 0; j < TSITSKI_SLOTS; j++)
    {
        blended[j] = weights[j] > TSITSKI_WEIGHT_EPSILON ? max(heights[j] + weights[j] - maxHeight + transition, 0) * weights[j] : 0;
        total += blended[j];
    }

    float amount = saturate(heightBlend * 4.0);
    [unroll] for (int k = 0; k < TSITSKI_SLOTS; k++)
        weights[k] = lerp(weights[k], blended[k] / max(total, 1e-5), amount);
}

float4 TsitskiLayerMask(float4 raw, int layer)
{
    return lerp(TsitskiLayerData(layer, 3), TsitskiLayerData(layer, 4), raw);
}

LayerSurface TsitskiSampleLayersTriplanar(float3 positionWS, float3 normalWS, float weights[TSITSKI_SLOTS], float layers[TSITSKI_SLOTS],
    float sharpness, float heightBlend)
{
    float3 n = normalize(normalWS);
    TriplanarUV t = TsitskiTriplanarUV(positionWS, n, ddx(positionWS), ddy(positionWS), sharpness);

    float4 masks[TSITSKI_SLOTS];
    float heights[TSITSKI_SLOTS];
    [unroll] for (int i = 0; i < TSITSKI_SLOTS; i++)
    {
        masks[i] = float4(0, 1, 0.5, 0);
        [branch] if (weights[i] > TSITSKI_WEIGHT_EPSILON)
        {
            int layer = (int)layers[i];
            masks[i] = TsitskiLayerMask(TsitskiSampleTriplanarGrad(TEXTURE2D_ARRAY_ARGS(_MaskArray, sampler_MaskArray), t, TsitskiLayerData(layer, 0), layer), layer);
        }
        heights[i] = masks[i].b;
    }

    TsitskiHeightBlend(weights, heights, heightBlend);

    half3 albedo = 0;
    half metallic = 0;
    half smoothness = 0;
    half occlusion = 0;
    half height = 0;
    float3 tnX = 0;
    float3 tnY = 0;
    float3 tnZ = 0;

    [unroll] for (int j = 0; j < TSITSKI_SLOTS; j++)
    {
        float w = weights[j];
        [branch] if (w > TSITSKI_WEIGHT_EPSILON)
        {
            int layer = (int)layers[j];
            float4 tiling = TsitskiLayerData(layer, 0);
            float4 diffuseMin = TsitskiLayerData(layer, 1);
            float4 diffuseMax = TsitskiLayerData(layer, 2);
            float normalScale = diffuseMin.a;

            float4 diffuse = TsitskiSampleTriplanarGrad(TEXTURE2D_ARRAY_ARGS(_AlbedoArray, sampler_AlbedoArray), t, tiling, layer);
            albedo += lerp(diffuseMin.rgb, diffuseMax.rgb, diffuse.rgb) * w;
            metallic += masks[j].r * w;
            occlusion += masks[j].g * w;
            smoothness += masks[j].a * w;
            height += masks[j].b * w;

            float2 uvX = t.uvX * tiling.xy + tiling.zw;
            float2 uvY = t.uvY * tiling.xy + tiling.zw;
            float2 uvZ = t.uvZ * tiling.xy + tiling.zw;
            [branch] if (t.blend.x > 0)
                tnX += UnpackNormalScale(SAMPLE_TEXTURE2D_ARRAY_GRAD(_NormalArray, sampler_AlbedoArray, uvX, layer, t.dxX * tiling.xy, t.dyX * tiling.xy), normalScale) * w;
            [branch] if (t.blend.y > 0)
                tnY += UnpackNormalScale(SAMPLE_TEXTURE2D_ARRAY_GRAD(_NormalArray, sampler_AlbedoArray, uvY, layer, t.dxY * tiling.xy, t.dyY * tiling.xy), normalScale) * w;
            [branch] if (t.blend.z > 0)
                tnZ += UnpackNormalScale(SAMPLE_TEXTURE2D_ARRAY_GRAD(_NormalArray, sampler_AlbedoArray, uvZ, layer, t.dxZ * tiling.xy, t.dyZ * tiling.xy), normalScale) * w;
        }
    }

    tnX.x *= t.axisSign.x;
    tnY.x *= t.axisSign.y;
    tnZ.x *= -t.axisSign.z;

    tnX = float3(tnX.xy + n.zy, abs(tnX.z) * n.x);
    tnY = float3(tnY.xy + n.xz, abs(tnY.z) * n.y);
    tnZ = float3(tnZ.xy + n.xy, abs(tnZ.z) * n.z);

    float3 blendedNormal = tnX.zyx * t.blend.x + tnY.xzy * t.blend.y + tnZ.xyz * t.blend.z;

    LayerSurface surface;
    surface.albedo = albedo;
    surface.normalWS = normalize(lerp(n, blendedNormal, step(1e-5, dot(blendedNormal, blendedNormal))));
    surface.metallic = saturate(metallic);
    surface.smoothness = saturate(smoothness);
    surface.occlusion = saturate(occlusion);
    surface.height = height;
    return surface;
}

LayerSurface TsitskiSampleLayersUV(float2 uv, float3 normalWS, float4 tangentWS, float weights[TSITSKI_SLOTS], float layers[TSITSKI_SLOTS], float heightBlend)
{
    float2 dx = ddx(uv);
    float2 dy = ddy(uv);

    float4 masks[TSITSKI_SLOTS];
    float heights[TSITSKI_SLOTS];
    [unroll] for (int i = 0; i < TSITSKI_SLOTS; i++)
    {
        masks[i] = float4(0, 1, 0.5, 0);
        [branch] if (weights[i] > TSITSKI_WEIGHT_EPSILON)
        {
            int layer = (int)layers[i];
            float4 tiling = TsitskiLayerData(layer, 0);
            masks[i] = TsitskiLayerMask(SAMPLE_TEXTURE2D_ARRAY_GRAD(_MaskArray, sampler_MaskArray, uv * tiling.xy + tiling.zw, layer, dx * tiling.xy, dy * tiling.xy), layer);
        }
        heights[i] = masks[i].b;
    }

    TsitskiHeightBlend(weights, heights, heightBlend);

    half3 albedo = 0;
    half metallic = 0;
    half smoothness = 0;
    half occlusion = 0;
    half height = 0;
    float3 normalTS = 0;

    [unroll] for (int j = 0; j < TSITSKI_SLOTS; j++)
    {
        float w = weights[j];
        [branch] if (w > TSITSKI_WEIGHT_EPSILON)
        {
            int layer = (int)layers[j];
            float4 tiling = TsitskiLayerData(layer, 0);
            float4 diffuseMin = TsitskiLayerData(layer, 1);
            float4 diffuseMax = TsitskiLayerData(layer, 2);
            float2 layerUV = uv * tiling.xy + tiling.zw;

            float4 diffuse = SAMPLE_TEXTURE2D_ARRAY_GRAD(_AlbedoArray, sampler_AlbedoArray, layerUV, layer, dx * tiling.xy, dy * tiling.xy);
            albedo += lerp(diffuseMin.rgb, diffuseMax.rgb, diffuse.rgb) * w;
            metallic += masks[j].r * w;
            occlusion += masks[j].g * w;
            smoothness += masks[j].a * w;
            height += masks[j].b * w;
            normalTS += UnpackNormalScale(SAMPLE_TEXTURE2D_ARRAY_GRAD(_NormalArray, sampler_AlbedoArray, layerUV, layer, dx * tiling.xy, dy * tiling.xy), diffuseMin.a) * w;
        }
    }

    float3 n = normalize(normalWS);
    float3 tangent = normalize(tangentWS.xyz - n * dot(tangentWS.xyz, n));
    float3 bitangent = cross(n, tangent) * (tangentWS.w > 0 ? 1.0 : -1.0) * GetOddNegativeScale();
    float3 mapped = normalTS.x * tangent + normalTS.y * bitangent + max(normalTS.z, 1e-3) * n;

    LayerSurface surface;
    surface.albedo = albedo;
    surface.normalWS = normalize(mapped);
    surface.metallic = saturate(metallic);
    surface.smoothness = saturate(smoothness);
    surface.occlusion = saturate(occlusion);
    surface.height = height;
    return surface;
}

float TsitskiLayerDisplacementTriplanar(float3 positionWS, float3 normalWS, float weights[TSITSKI_SLOTS], float layers[TSITSKI_SLOTS],
    float sharpness, float heightBlend, float lod, float center)
{
    float3 n = normalize(normalWS);
    TriplanarUV t = TsitskiTriplanarUV(positionWS, n, 0, 0, sharpness);

    float heights[TSITSKI_SLOTS];
    [unroll] for (int i = 0; i < TSITSKI_SLOTS; i++)
    {
        heights[i] = 0.5;
        [branch] if (weights[i] > TSITSKI_WEIGHT_EPSILON)
        {
            int layer = (int)layers[i];
            heights[i] = TsitskiLayerMask(TsitskiSampleTriplanarLod(TEXTURE2D_ARRAY_ARGS(_MaskArray, sampler_MaskArray), t, TsitskiLayerData(layer, 0), layer, lod), layer).b;
        }
    }

    TsitskiHeightBlend(weights, heights, heightBlend);

    float displacement = 0;
    [unroll] for (int j = 0; j < TSITSKI_SLOTS; j++)
        displacement += (heights[j] - center) * TsitskiLayerData((int)layers[j], 5).x * weights[j];
    return displacement;
}

void TsitskiStrongestSlots(float weights[TSITSKI_SLOTS], out int first, out int second)
{
    first = 0;
    second = -1;
    float firstWeight = weights[0];
    float secondWeight = 0;
    [unroll] for (int i = 1; i < TSITSKI_SLOTS; i++)
    {
        float w = weights[i];
        if (w > firstWeight)
        {
            second = first;
            secondWeight = firstWeight;
            first = i;
            firstWeight = w;
        }
        else if (w > secondWeight)
        {
            second = i;
            secondWeight = w;
        }
    }

    if (secondWeight <= TSITSKI_WEIGHT_EPSILON)
        second = -1;
}

float TsitskiParallaxDepth(float2 uv, float2 dx, float2 dy, int layerA, float weightA, int layerB, float weightB)
{
    float4 tilingA = TsitskiLayerData(layerA, 0);
    float rawA = SAMPLE_TEXTURE2D_ARRAY_GRAD(_MaskArray, sampler_MaskArray, uv * tilingA.xy + tilingA.zw, layerA, dx * tilingA.xy, dy * tilingA.xy).b;
    float depth = (1.0 - TsitskiLayerMask(float4(0, 0, rawA, 0), layerA).b) * TsitskiLayerData(layerA, 5).x * weightA;

    [branch] if (weightB > 0)
    {
        float4 tilingB = TsitskiLayerData(layerB, 0);
        float rawB = SAMPLE_TEXTURE2D_ARRAY_GRAD(_MaskArray, sampler_MaskArray, uv * tilingB.xy + tilingB.zw, layerB, dx * tilingB.xy, dy * tilingB.xy).b;
        depth += (1.0 - TsitskiLayerMask(float4(0, 0, rawB, 0), layerB).b) * TsitskiLayerData(layerB, 5).x * weightB;
    }

    return depth / max(weightA + weightB, 1e-4);
}

float2 TsitskiParallaxOffset(float2 uv, float2 dx, float2 dy, float3 viewTS, float weights[TSITSKI_SLOTS], float layers[TSITSKI_SLOTS],
    float height, float maxSteps, float refineSteps)
{
    int first, second;
    TsitskiStrongestSlots(weights, first, second);
    int layerA = 0;
    float weightA = 0;
    int layerB = 0;
    float weightB = 0;
    [unroll] for (int s = 0; s < TSITSKI_SLOTS; s++)
    {
        if (s == first)
        {
            layerA = (int)layers[s];
            weightA = weights[s];
        }
        if (s == second)
        {
            layerB = (int)layers[s];
            weightB = weights[s];
        }
    }

    float steps = max(1.0, round(lerp(maxSteps, max(4.0, maxSteps * 0.25), saturate(viewTS.z))));
    float stepDepth = 1.0 / steps;
    float2 step = viewTS.xy / max(viewTS.z, 0.15) * height / steps;

    float2 offset = 0;
    float rayDepth = 0;
    float surfaceDepth = TsitskiParallaxDepth(uv, dx, dy, layerA, weightA, layerB, weightB);
    float previousSurface = surfaceDepth;

    int taken = 0;
    [loop] for (int i = 0; i < 64 && i < (int)steps && rayDepth < surfaceDepth; i++)
    {
        offset -= step;
        rayDepth += stepDepth;
        previousSurface = surfaceDepth;
        surfaceDepth = TsitskiParallaxDepth(uv + offset, dx, dy, layerA, weightA, layerB, weightB);
        taken++;
    }

    [branch] if (refineSteps >= 1 && taken > 0 && rayDepth >= surfaceDepth)
    {
        offset += step;
        rayDepth -= stepDepth;
        surfaceDepth = previousSurface;
        step /= refineSteps;
        stepDepth /= refineSteps;
        [loop] for (int r = 0; r < 32 && r < (int)refineSteps && rayDepth < surfaceDepth; r++)
        {
            offset -= step;
            rayDepth += stepDepth;
            previousSurface = surfaceDepth;
            surfaceDepth = TsitskiParallaxDepth(uv + offset, dx, dy, layerA, weightA, layerB, weightB);
        }
    }

    float after = surfaceDepth - rayDepth;
    float before = previousSurface - (rayDepth - stepDepth);
    float t = after / min(after - before, -1e-5);
    return lerp(offset, offset + step, saturate(t));
}

#endif
