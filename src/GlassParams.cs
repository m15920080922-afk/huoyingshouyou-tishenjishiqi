using System.Runtime.InteropServices;

namespace HuoyingJishiqi {
    [StructLayout(LayoutKind.Sequential)]
    internal struct BlurCB {
        public float DirX, DirY, Pad0, Pad1;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GlassCB {
        public float WinX, WinY, WinW, WinH;
        public float DeskW, DeskH, DpiScale, ShadowPadPx;
        public float Radius, Frost, Refraction, Bevel;
        public float Dispersion, Highlight, MaxLuma, Saturation;
        public float TintR, TintG, TintB, TintA;
        public float ShadowSize, ShadowOffsetY, ShadowAlpha, Opacity;
        public float PillW, PillH, AccentStrength, HudOpacity;
        public float AccentR, AccentG, AccentB, AccentPulse;
    }

    internal sealed class GlassStyle {
        public string Name;
        public float Radius, Frost, Refraction, Bevel;
        public float Dispersion, Highlight, MaxLuma, Saturation;
        public float TintR, TintG, TintB, TintA;
        public float ShadowSize, ShadowOffsetY, ShadowAlpha, Opacity;

        public static GlassStyle Preset(int id) {
            if (id == 1) {
                // Liquid Drop tuned for Dynamic Island over bright game VFX
                return new GlassStyle {
                    Name = "水滴灵动 (Liquid Drop)",
                    Radius = 26f, Frost = 0.16f, Refraction = 18f, Bevel = 22f,
                    Dispersion = 0.24f, Highlight = 1.12f, MaxLuma = 0.56f, Saturation = 1.28f,
                    TintR = 0.06f, TintG = 0.08f, TintB = 0.13f, TintA = 0.26f,
                    ShadowSize = 26f, ShadowOffsetY = 7f, ShadowAlpha = 0.32f, Opacity = 1f
                };
            }
            if (id == 2) {
                return new GlassStyle {
                    Name = "深邃磨砂 (Deep Frost)",
                    Radius = 26f, Frost = 0.72f, Refraction = 15f, Bevel = 20f,
                    Dispersion = 0.20f, Highlight = 0.96f, MaxLuma = 0.36f, Saturation = 1.42f,
                    TintR = 0.07f, TintG = 0.08f, TintB = 0.12f, TintA = 0.42f,
                    ShadowSize = 28f, ShadowOffsetY = 8f, ShadowAlpha = 0.34f, Opacity = 1f
                };
            }
            return new GlassStyle {
                Name = "光学晶透 (Crystal Lens)",
                Radius = 26f, Frost = 0.06f, Refraction = 22f, Bevel = 24f,
                Dispersion = 0.30f, Highlight = 1.22f, MaxLuma = 0.68f, Saturation = 1.20f,
                TintR = 0.05f, TintG = 0.07f, TintB = 0.11f, TintA = 0.18f,
                ShadowSize = 24f, ShadowOffsetY = 6f, ShadowAlpha = 0.28f, Opacity = 1f
            };
        }

        public void Clamp() {
            if (Radius < 8f) Radius = 8f; if (Radius > 40f) Radius = 40f;
            if (Frost < 0f) Frost = 0f; if (Frost > 1f) Frost = 1f;
            if (Refraction < 0f) Refraction = 0f; if (Refraction > 40f) Refraction = 40f;
            if (Bevel < 6f) Bevel = 6f; if (Bevel > 40f) Bevel = 40f;
            if (Dispersion < 0f) Dispersion = 0f; if (Dispersion > 0.8f) Dispersion = 0.8f;
        }
    }
}
