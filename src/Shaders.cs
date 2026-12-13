namespace HuoyingJishiqi {
    internal static class Shaders {
        public const string FullscreenVS = @"
struct VSOut {
    float4 pos : SV_Position;
    float2 uv  : TEXCOORD0;
};
VSOut main(uint id : SV_VertexID) {
    VSOut o;
    o.uv = float2((id << 1) & 2, id & 2);
    o.pos = float4(o.uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
    return o;
}
";

        public const string BlitPS = @"
Texture2D uTex : register(t0);
SamplerState uSamp : register(s0);
float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    return float4(uTex.Sample(uSamp, uv).rgb, 1.0);
}
";

        public const string BlurPS = @"
cbuffer BlurCB : register(b0) {
    float2 uDirection;
    float2 uPad;
};
Texture2D uTex : register(t0);
SamplerState uSamp : register(s0);
float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float3 c = uTex.Sample(uSamp, uv).rgb * 0.2270270270;
    c += uTex.Sample(uSamp, uv + uDirection * 1.3846153846).rgb * 0.3162162162;
    c += uTex.Sample(uSamp, uv - uDirection * 1.3846153846).rgb * 0.3162162162;
    c += uTex.Sample(uSamp, uv + uDirection * 3.2307692308).rgb * 0.0702702703;
    c += uTex.Sample(uSamp, uv - uDirection * 3.2307692308).rgb * 0.0702702703;
    return float4(c, 1.0);
}
";

        // Dynamic Island Liquid Glass + Accent Rim + Foreground HUD Composite (Premultiplied Alpha)
        public const string LiquidGlassPS = @"
cbuffer GlassCB : register(b0) {
    float4 uWinRect;    // xy = window pos relative to monitor, zw = window px size
    float4 uDeskSize;   // xy = monitor px size, z = dpiScale, w = shadowPadPx
    float4 uOpt1;       // x = radius, y = frost, z = refraction, w = bevel (logical)
    float4 uOpt2;       // x = dispersion, y = highlight, z = maxLuma, w = saturation
    float4 uTint;       // rgb = tint color, a = tint strength
    float4 uShadow;     // x = size, y = offsetY, z = alpha, w = opacity
    float4 uIsland;     // x = pillW, y = pillH (logical), z = accentStrength, w = hudOpacity
    float4 uAccent;     // rgb = status glow color, a = pulse (0..1)
};
Texture2D uSharp : register(t0);
Texture2D uSoft  : register(t1);
Texture2D uFrost : register(t2);
Texture2D uHud   : register(t3);
SamplerState uSamp : register(s0);

float sdRoundBox(float2 p, float2 b, float r) {
    float2 q = abs(p) - b + r;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

float luma(float3 c) {
    return dot(c, float3(0.2126, 0.7152, 0.0722));
}

float3 sampleBackdrop(float2 deskPx, float frost) {
    float2 uv = clamp(deskPx / uDeskSize.xy, float2(0.001, 0.001), float2(0.999, 0.999));
    float3 softC = uSoft.Sample(uSamp, uv).rgb;
    if (frost < 0.25) {
        float3 sharpC = uSharp.Sample(uSamp, uv).rgb;
        return lerp(sharpC, softC, frost / 0.25);
    }
    float3 frostC = uFrost.Sample(uSamp, uv).rgb;
    return lerp(softC, frostC, (frost - 0.25) / 0.75);
}

float4 main(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float dpi = max(uDeskSize.z, 0.5);
    float2 winLogical = uWinRect.zw / dpi;
    float2 boxSize = max(uIsland.xy, float2(48.0, 24.0));
    float2 halfSize = boxSize * 0.5;
    float2 p = pos.xy / dpi - winLogical * 0.5;
    float r = min(uOpt1.x, min(halfSize.x, halfSize.y));

    float d = sdRoundBox(p, halfSize, r);
    float aa = max(fwidth(d), 1e-4);
    float mask = 1.0 - smoothstep(-aa, 0.0, d);

    float shadowA = 0.0;
    if (uShadow.x > 0.0 && uShadow.z > 0.0) {
        float sd = sdRoundBox(p - float2(0.0, uShadow.y), halfSize, r);
        float sm = (1.0 - smoothstep(0.0, uShadow.x, sd)) * smoothstep(-aa, 0.0, d);
        shadowA = sm * uShadow.z * uShadow.w;
    }
    if (mask <= 0.0) {
        return float4(0.0, 0.0, 0.0, shadowA);
    }

    const float e = 0.5;
    float2 g = float2(
        sdRoundBox(p + float2(e, 0.0), halfSize, r) - sdRoundBox(p - float2(e, 0.0), halfSize, r),
        sdRoundBox(p + float2(0.0, e), halfSize, r) - sdRoundBox(p - float2(0.0, e), halfSize, r)
    );
    float2 n = length(g) > 1e-5 ? normalize(g) : float2(0.0, 0.0);

    float t = saturate(-d / max(uOpt1.w, 0.001));
    float edge = 1.0 - t;
    float bend = edge * edge;
    float2 offPx = -n * bend * uOpt1.z * dpi;

    float2 deskPx = uWinRect.xy + pos.xy;
    float disp = uOpt2.x;
    float frost = uOpt1.y;
    float3 col;
    col.r = sampleBackdrop(deskPx + offPx * (1.0 + disp), frost).r;
    col.g = sampleBackdrop(deskPx + offPx, frost).g;
    col.b = sampleBackdrop(deskPx + offPx * (1.0 - disp), frost).b;

    float l = luma(col);
    col = max(lerp(float3(l, l, l), col, uOpt2.w), 0.0);
    l = luma(col);
    if (uOpt2.z < 0.99 && l > uOpt2.z) {
        col *= uOpt2.z / l;
    }
    col = lerp(col, uTint.rgb, uTint.a);

    float fy = saturate((p.y + halfSize.y) / max(boxSize.y, 1.0));
    col += (0.04 * (1.0 - fy) * uOpt2.y);

    float2 L = normalize(float2(-0.55, -0.83));
    float facing = dot(n, L);
    float light = max(facing, 0.0) + 0.35 * max(-facing, 0.0);
    float rim = 1.0 - smoothstep(0.0, 1.5, -d);
    float inner = pow(edge, 4.0) * 0.16;
    float3 spec = float3(1.0, 1.0, 1.0) * (rim * (0.14 + 0.76 * light) + inner * (0.24 + 0.72 * light)) * uOpt2.y;
    float3 accGlow = uAccent.rgb * (rim * 0.55 + pow(edge, 2.5) * 0.28) * uIsland.z * (0.72 + 0.28 * uAccent.a);
    col = saturate(col + spec + accGlow);

    float ga = mask * uShadow.w;
    float4 glassOut = float4(col * ga, ga);

    // Option 1 transparency: glass body fades via uShadow.w while foreground HUD stays crisp via mask * uIsland.w
    float2 hudUv = (p + halfSize) / boxSize;
    float4 hud = uHud.Sample(uSamp, clamp(hudUv, 0.0, 1.0)) * (mask * uIsland.w);
    float4 combined = hud + glassOut * (1.0 - hud.a);

    float4 shadowOut = float4(0.0, 0.0, 0.0, shadowA);
    return combined + shadowOut * (1.0 - combined.a);
}
";
    }
}
