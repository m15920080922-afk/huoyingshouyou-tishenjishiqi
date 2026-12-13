using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HuoyingJishiqi {
    internal sealed class RenderTarget : IDisposable {
        public IntPtr Tex, Srv, Rtv;
        public int W, H;

        public void Create(IntPtr dev, int w, int h) {
            Dispose();
            W = w < 1 ? 1 : w;
            H = h < 1 ? 1 : h;
            D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC {
                Width = (uint)W, Height = (uint)H, MipLevels = 1, ArraySize = 1,
                Format = DxConst.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = DxConst.D3D11_USAGE_DEFAULT,
                BindFlags = DxConst.D3D11_BIND_SHADER_RESOURCE | DxConst.D3D11_BIND_RENDER_TARGET
            };
            Tex = D3D11Api.CreateTexture2D(dev, ref td);
            Srv = D3D11Api.CreateSRV(dev, Tex);
            Rtv = D3D11Api.CreateRTV(dev, Tex);
        }

        public void Dispose() {
            Com.SafeRelease(ref Rtv);
            Com.SafeRelease(ref Srv);
            Com.SafeRelease(ref Tex);
        }
    }

    internal struct IslandRenderState {
        public float PillW, PillH;
        public float ScaleFactor;
        public float GlassOpacity;
        public float AccentR, AccentG, AccentB, AccentStrength, AccentPulse;
        public float HudOpacity;
    }

    internal sealed class GlassRenderer : IDisposable {
        public const int ShadowPadLogical = 34;
        public readonly DesktopCapture Capture = new DesktopCapture();

        private IntPtr _factory, _device, _ctx, _swapChain, _backRtv;
        private IntPtr _dcompDev, _dcompTarget, _dcompVisual;
        private IntPtr _vs, _blitPs, _blurPs, _glassPs, _sampler;
        private IntPtr _blurCb, _glassCb, _captureTex, _captureSrv;
        private IntPtr _hudTex, _hudSrv;
        private int _hudW, _hudH;
        private IntPtr _roiStaging;
        private int _roiStgW, _roiStgH;
        private readonly RenderTarget _half = new RenderTarget();
        private readonly RenderTarget _softA = new RenderTarget();
        private readonly RenderTarget _softB = new RenderTarget();
        private readonly RenderTarget _frostA = new RenderTarget();
        private readonly RenderTarget _frostB = new RenderTarget();
        private readonly IntPtr[] _nullSrv1 = new IntPtr[1];
        private readonly IntPtr[] _nullSrv4 = new IntPtr[4];
        private int _winW, _winH;

        public void Initialize(IntPtr hwnd, int winW, int winH) {
            InitializeOnPoint(hwnd, winW, winH, 0, 0);
        }

        public void InitializeOnPoint(IntPtr hwnd, int winW, int winH, int monPtX, int monPtY) {
            Dispose();
            _winW = winW; _winH = winH;
            Guid fid = Guids.IDXGIFactory2;
            Com.Check(D3D11Api.CreateDXGIFactory1(ref fid, out _factory), "CreateDXGIFactory1");
            Capture.SelectOutputContaining(_factory, monPtX, monPtY);

            uint fl;
            Com.Check(D3D11Api.D3D11CreateDevice(
                Capture.Adapter, DxConst.D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero,
                DxConst.D3D11_CREATE_DEVICE_BGRA_SUPPORT, IntPtr.Zero, 0,
                DxConst.D3D11_SDK_VERSION, out _device, out fl, out _ctx), "D3D11CreateDevice");

            DXGI_SWAP_CHAIN_DESC1 scd = new DXGI_SWAP_CHAIN_DESC1 {
                Width = (uint)winW, Height = (uint)winH,
                Format = DxConst.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                BufferUsage = DxConst.DXGI_USAGE_RENDER_TARGET_OUTPUT,
                BufferCount = 2,
                Scaling = DxConst.DXGI_SCALING_STRETCH,
                SwapEffect = DxConst.DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
                AlphaMode = DxConst.DXGI_ALPHA_MODE_PREMULTIPLIED
            };
            Com.Check(D3D11Api.CreateSwapChainForComp(_factory, _device, ref scd, out _swapChain), "CreateSwapChainForComp");

            IntPtr dxgiDev = Com.QueryInterface(_device, Guids.IDXGIDevice);
            try {
                Guid dcid = Guids.IDCompositionDevice;
                Com.Check(D3D11Api.DCompositionCreateDevice(dxgiDev, ref dcid, out _dcompDev), "DCompositionCreateDevice");
            } finally { Com.SafeRelease(ref dxgiDev); }

            _dcompTarget = D3D11Api.DCompCreateTarget(_dcompDev, hwnd);
            _dcompVisual = D3D11Api.DCompCreateVisual(_dcompDev);
            D3D11Api.DCompSetContent(_dcompVisual, _swapChain);
            D3D11Api.DCompSetRoot(_dcompTarget, _dcompVisual);
            D3D11Api.DCompCommit(_dcompDev);

            RebuildBackBuffer();
            InitResources();
            Capture.InitDuplication(_device);
            Capture.SeedWithGdi(_ctx, _captureTex);
            UpdateBlurPyramid();
        }

        public bool EnsureMonitorForPoint(IntPtr hwnd, int winW, int winH, int ptX, int ptY) {
            if (Capture.ContainsPoint(ptX, ptY)) return false;
            try {
                InitializeOnPoint(hwnd, winW, winH, ptX, ptY);
                return true;
            } catch {
                return false;
            }
        }

        private void InitResources() {
            IntPtr b;
            b = D3D11Api.CompileShader(Shaders.FullscreenVS, "main", "vs_5_0"); _vs = D3D11Api.CreateVS(_device, b); Com.SafeRelease(ref b);
            b = D3D11Api.CompileShader(Shaders.BlitPS, "main", "ps_5_0"); _blitPs = D3D11Api.CreatePS(_device, b); Com.SafeRelease(ref b);
            b = D3D11Api.CompileShader(Shaders.BlurPS, "main", "ps_5_0"); _blurPs = D3D11Api.CreatePS(_device, b); Com.SafeRelease(ref b);
            b = D3D11Api.CompileShader(Shaders.LiquidGlassPS, "main", "ps_5_0"); _glassPs = D3D11Api.CreatePS(_device, b); Com.SafeRelease(ref b);

            D3D11_SAMPLER_DESC sd = new D3D11_SAMPLER_DESC {
                Filter = DxConst.D3D11_FILTER_MIN_MAG_MIP_LINEAR,
                AddressU = DxConst.D3D11_TEXTURE_ADDRESS_CLAMP,
                AddressV = DxConst.D3D11_TEXTURE_ADDRESS_CLAMP,
                AddressW = DxConst.D3D11_TEXTURE_ADDRESS_CLAMP,
                ComparisonFunc = DxConst.D3D11_COMPARISON_NEVER, MaxLOD = float.MaxValue
            };
            _sampler = D3D11Api.CreateSampler(_device, ref sd);
            _blurCb = CreateDynamicCB((uint)Marshal.SizeOf(typeof(BlurCB)));
            _glassCb = CreateDynamicCB((uint)Marshal.SizeOf(typeof(GlassCB)));

            int dw = Capture.DeskW, dh = Capture.DeskH;
            D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC {
                Width = (uint)dw, Height = (uint)dh, MipLevels = 1, ArraySize = 1,
                Format = DxConst.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = DxConst.D3D11_USAGE_DEFAULT, BindFlags = DxConst.D3D11_BIND_SHADER_RESOURCE
            };
            _captureTex = D3D11Api.CreateTexture2D(_device, ref td);
            _captureSrv = D3D11Api.CreateSRV(_device, _captureTex);

            _half.Create(_device, dw / 2, dh / 2);
            _softA.Create(_device, dw / 4, dh / 4);
            _softB.Create(_device, dw / 4, dh / 4);
            _frostA.Create(_device, dw / 8, dh / 8);
            _frostB.Create(_device, dw / 8, dh / 8);
            EnsureHudTexture(256, 64);
        }

        private void EnsureHudTexture(int w, int h) {
            if (w < 8) w = 8; if (h < 8) h = 8;
            if (_hudTex != IntPtr.Zero && _hudW == w && _hudH == h) return;
            Com.SafeRelease(ref _hudSrv); Com.SafeRelease(ref _hudTex);
            _hudW = w; _hudH = h;
            D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC {
                Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1,
                Format = DxConst.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = DxConst.D3D11_USAGE_DEFAULT, BindFlags = DxConst.D3D11_BIND_SHADER_RESOURCE
            };
            _hudTex = D3D11Api.CreateTexture2D(_device, ref td);
            _hudSrv = D3D11Api.CreateSRV(_device, _hudTex);
        }

        public void UploadHudBitmap(Bitmap bmp) {
            if (bmp == null) return;
            EnsureHudTexture(bmp.Width, bmp.Height);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try { D3D11Api.UpdateSubresource(_ctx, _hudTex, bd.Scan0, (uint)bd.Stride); }
            finally { bmp.UnlockBits(bd); }
        }

        public bool ReadDesktopRectBgra(int deskX, int deskY, int w, int h, ref byte[] buffer) {
            int sx = deskX - Capture.DeskX;
            int sy = deskY - Capture.DeskY;
            if (w <= 0 || h <= 0 || sx < 0 || sy < 0 || sx + w > Capture.DeskW || sy + h > Capture.DeskH) return false;
            if (_roiStaging == IntPtr.Zero || _roiStgW < w || _roiStgH < h) {
                Com.SafeRelease(ref _roiStaging);
                _roiStgW = Math.Max(w, _roiStgW);
                _roiStgH = Math.Max(h, _roiStgH);
                D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC {
                    Width = (uint)_roiStgW, Height = (uint)_roiStgH, MipLevels = 1, ArraySize = 1,
                    Format = DxConst.DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                    Usage = DxConst.D3D11_USAGE_STAGING, CPUAccessFlags = DxConst.D3D11_CPU_ACCESS_READ
                };
                _roiStaging = D3D11Api.CreateTexture2D(_device, ref td);
            }
            D3D11_BOX box = new D3D11_BOX { left = (uint)sx, top = (uint)sy, front = 0, right = (uint)(sx + w), bottom = (uint)(sy + h), back = 1 };
            D3D11Api.CopySubresourceRegion(_ctx, _roiStaging, 0, 0, _captureTex, ref box);
            D3D11_MAPPED_SUBRESOURCE m;
            if (D3D11Api.Map(_ctx, _roiStaging, DxConst.D3D11_MAP_READ, out m) < 0) return false;
            try {
                int need = w * h * 4;
                if (buffer == null || buffer.Length < need) buffer = new byte[need];
                int rowBytes = w * 4;
                for (int y = 0; y < h; y++) {
                    Marshal.Copy(IntPtr.Add(m.pData, (int)(y * m.RowPitch)), buffer, y * rowBytes, rowBytes);
                }
                return true;
            } finally {
                D3D11Api.Unmap(_ctx, _roiStaging);
            }
        }

        private IntPtr CreateDynamicCB(uint bytes) {
            D3D11_BUFFER_DESC bd = new D3D11_BUFFER_DESC {
                ByteWidth = bytes, Usage = DxConst.D3D11_USAGE_DYNAMIC,
                BindFlags = DxConst.D3D11_BIND_CONSTANT_BUFFER, CPUAccessFlags = DxConst.D3D11_CPU_ACCESS_WRITE
            };
            return D3D11Api.CreateBuffer(_device, ref bd);
        }

        private void WriteCB<T>(IntPtr cb, T data) where T : struct {
            D3D11_MAPPED_SUBRESOURCE m;
            Com.Check(D3D11Api.Map(_ctx, cb, DxConst.D3D11_MAP_WRITE_DISCARD, out m), "MapCB");
            Marshal.StructureToPtr(data, m.pData, false);
            D3D11Api.Unmap(_ctx, cb);
        }

        private void RebuildBackBuffer() {
            Com.SafeRelease(ref _backRtv);
            Guid iid = Guids.ID3D11Texture2D;
            IntPtr bb;
            Com.Check(D3D11Api.GetBuffer(_swapChain, 0, ref iid, out bb), "GetBuffer");
            try { _backRtv = D3D11Api.CreateRTV(_device, bb); }
            finally { Com.SafeRelease(ref bb); }
        }

        public void Resize(int winW, int winH) {
            if (winW < 64) winW = 64; if (winH < 64) winH = 64;
            if (winW == _winW && winH == _winH) return;
            _winW = winW; _winH = winH;
            Com.SafeRelease(ref _backRtv);
            D3D11Api.OMSetRT(_ctx, IntPtr.Zero);
            Com.Check(D3D11Api.ResizeBuffers(_swapChain, 2, (uint)winW, (uint)winH, DxConst.DXGI_FORMAT_B8G8R8A8_UNORM, 0), "ResizeBuffers");
            RebuildBackBuffer();
        }

        public bool PollDesktop(uint timeoutMs) {
            if (Capture.TryAcquire(_device, _ctx, _captureTex, timeoutMs)) {
                UpdateBlurPyramid();
                return true;
            }
            return false;
        }

        private void UpdateBlurPyramid() {
            D3D11Api.IASetTopology(_ctx, DxConst.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            D3D11Api.VSSetShader(_ctx, _vs);
            D3D11Api.PSSetSamplers(_ctx, 0, new IntPtr[] { _sampler });
            Blit(_captureSrv, _half);
            Blit(_half.Srv, _softA);
            Blur(_softA, _softB, 1.0f, 2);
            Blit(_softA.Srv, _frostA);
            Blur(_frostA, _frostB, 1.6f, 3);
            D3D11Api.PSSetSRVs(_ctx, 0, _nullSrv1);
        }

        private void Blit(IntPtr srcSrv, RenderTarget dst) {
            D3D11Api.PSSetSRVs(_ctx, 0, _nullSrv1);
            D3D11Api.OMSetRT(_ctx, dst.Rtv);
            D3D11Api.RSSetViewport(_ctx, dst.W, dst.H);
            D3D11Api.PSSetShader(_ctx, _blitPs);
            D3D11Api.PSSetSRVs(_ctx, 0, new IntPtr[] { srcSrv });
            D3D11Api.Draw(_ctx, 3, 0);
        }

        private void Blur(RenderTarget a, RenderTarget b, float spread, int iterations) {
            D3D11Api.PSSetShader(_ctx, _blurPs);
            D3D11Api.PSSetCBs(_ctx, 0, new IntPtr[] { _blurCb });
            for (int i = 0; i < iterations; i++) {
                D3D11Api.PSSetSRVs(_ctx, 0, _nullSrv1);
                D3D11Api.OMSetRT(_ctx, b.Rtv);
                D3D11Api.RSSetViewport(_ctx, b.W, b.H);
                WriteCB(_blurCb, new BlurCB { DirX = spread / a.W, DirY = 0f });
                D3D11Api.PSSetSRVs(_ctx, 0, new IntPtr[] { a.Srv });
                D3D11Api.Draw(_ctx, 3, 0);

                D3D11Api.PSSetSRVs(_ctx, 0, _nullSrv1);
                D3D11Api.OMSetRT(_ctx, a.Rtv);
                D3D11Api.RSSetViewport(_ctx, a.W, a.H);
                WriteCB(_blurCb, new BlurCB { DirX = 0f, DirY = spread / b.H });
                D3D11Api.PSSetSRVs(_ctx, 0, new IntPtr[] { b.Srv });
                D3D11Api.Draw(_ctx, 3, 0);
            }
        }

        public void LoadBackdropImage(string path) {
            using (Bitmap src = new Bitmap(path))
            using (Bitmap bmp = new Bitmap(Capture.DeskW, Capture.DeskH, PixelFormat.Format32bppArgb)) {
                using (Graphics g = Graphics.FromImage(bmp)) {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(src, 0, 0, Capture.DeskW, Capture.DeskH);
                }
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try { D3D11Api.UpdateSubresource(_ctx, _captureTex, bd.Scan0, (uint)bd.Stride); }
                finally { bmp.UnlockBits(bd); }
            }
            UpdateBlurPyramid();
        }

        public void Render(int winX, int winY, float dpiScale, GlassStyle s, IslandRenderState isl, bool vsync) {
            D3D11Api.IASetTopology(_ctx, DxConst.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            D3D11Api.VSSetShader(_ctx, _vs);
            D3D11Api.PSSetShader(_ctx, _glassPs);
            D3D11Api.PSSetSamplers(_ctx, 0, new IntPtr[] { _sampler });
            D3D11Api.OMSetRT(_ctx, _backRtv);
            D3D11Api.RSSetViewport(_ctx, _winW, _winH);

            float sf = isl.ScaleFactor > 0.2f ? isl.ScaleFactor : 1.0f;
            float gOp = isl.GlassOpacity > 0.01f ? isl.GlassOpacity : s.Opacity;
            GlassCB cb = new GlassCB {
                WinX = winX - Capture.DeskX, WinY = winY - Capture.DeskY, WinW = _winW, WinH = _winH,
                DeskW = Capture.DeskW, DeskH = Capture.DeskH, DpiScale = dpiScale, ShadowPadPx = ShadowPadLogical * dpiScale,
                Radius = s.Radius * sf, Frost = s.Frost, Refraction = s.Refraction * sf, Bevel = s.Bevel * sf,
                Dispersion = s.Dispersion, Highlight = s.Highlight, MaxLuma = s.MaxLuma, Saturation = s.Saturation,
                TintR = s.TintR, TintG = s.TintG, TintB = s.TintB, TintA = s.TintA,
                ShadowSize = s.ShadowSize * sf, ShadowOffsetY = s.ShadowOffsetY * sf, ShadowAlpha = s.ShadowAlpha, Opacity = gOp,
                PillW = isl.PillW * sf, PillH = isl.PillH * sf, AccentStrength = isl.AccentStrength, HudOpacity = isl.HudOpacity,
                AccentR = isl.AccentR, AccentG = isl.AccentG, AccentB = isl.AccentB, AccentPulse = isl.AccentPulse
            };
            WriteCB(_glassCb, cb);
            D3D11Api.PSSetCBs(_ctx, 0, new IntPtr[] { _glassCb });
            D3D11Api.PSSetSRVs(_ctx, 0, new IntPtr[] { _captureSrv, _softA.Srv, _frostA.Srv, _hudSrv });
            D3D11Api.Draw(_ctx, 3, 0);
            D3D11Api.PSSetSRVs(_ctx, 0, _nullSrv4);
            D3D11Api.Present(_swapChain, vsync ? 1u : 0u, 0);
        }

        public void SaveCompositePreview(string path, int winX, int winY) {
            int cw = _winW + 120, ch = _winH + 120;
            int ox = winX - Capture.DeskX - 60, oy = winY - Capture.DeskY - 60;
            byte[] desk = ReadTexBytes(_captureTex, Capture.DeskW, Capture.DeskH);
            Guid iid = Guids.ID3D11Texture2D;
            IntPtr bb;
            Com.Check(D3D11Api.GetBuffer(_swapChain, 0, ref iid, out bb), "GetBufferSnap");
            byte[] win;
            try { win = ReadTexBytes(bb, _winW, _winH); } finally { Com.SafeRelease(ref bb); }

            using (Bitmap bmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb)) {
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, cw, ch), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                byte[] outBuf = new byte[cw * ch * 4];
                for (int y = 0; y < ch; y++) {
                    int dy = oy + y; if (dy < 0) dy = 0; if (dy >= Capture.DeskH) dy = Capture.DeskH - 1;
                    for (int x = 0; x < cw; x++) {
                        int dx = ox + x; if (dx < 0) dx = 0; if (dx >= Capture.DeskW) dx = Capture.DeskW - 1;
                        int di = (dy * Capture.DeskW + dx) * 4;
                        int oi = (y * cw + x) * 4;
                        float bgB = desk[di], bgG = desk[di + 1], bgR = desk[di + 2];
                        int wx = x - 60, wy = y - 60;
                        if (wx >= 0 && wx < _winW && wy >= 0 && wy < _winH) {
                            int wi = (wy * _winW + wx) * 4;
                            float a = win[wi + 3] / 255f;
                            float inv = 1f - a;
                            outBuf[oi]     = (byte)Math.Min(255, win[wi]     + bgB * inv);
                            outBuf[oi + 1] = (byte)Math.Min(255, win[wi + 1] + bgG * inv);
                            outBuf[oi + 2] = (byte)Math.Min(255, win[wi + 2] + bgR * inv);
                            outBuf[oi + 3] = 255;
                        } else {
                            outBuf[oi] = (byte)bgB; outBuf[oi + 1] = (byte)bgG; outBuf[oi + 2] = (byte)bgR; outBuf[oi + 3] = 255;
                        }
                    }
                }
                Marshal.Copy(outBuf, 0, bd.Scan0, outBuf.Length);
                bmp.UnlockBits(bd);
                bmp.Save(path, ImageFormat.Png);
            }
        }

        private byte[] ReadTexBytes(IntPtr srcTex, int w, int h) {
            D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC {
                Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1,
                Format = DxConst.DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = DxConst.D3D11_USAGE_STAGING, CPUAccessFlags = DxConst.D3D11_CPU_ACCESS_READ
            };
            IntPtr stg = D3D11Api.CreateTexture2D(_device, ref td);
            try {
                D3D11Api.CopyResource(_ctx, stg, srcTex);
                D3D11_MAPPED_SUBRESOURCE m;
                Com.Check(D3D11Api.Map(_ctx, stg, DxConst.D3D11_MAP_READ, out m), "MapRead");
                try {
                    byte[] data = new byte[w * h * 4];
                    for (int y = 0; y < h; y++)
                        Marshal.Copy(IntPtr.Add(m.pData, (int)(y * m.RowPitch)), data, y * w * 4, w * 4);
                    return data;
                } finally { D3D11Api.Unmap(_ctx, stg); }
            } finally { Com.SafeRelease(ref stg); }
        }

        public void Dispose() {
            Capture.Dispose();
            _half.Dispose(); _softA.Dispose(); _softB.Dispose(); _frostA.Dispose(); _frostB.Dispose();
            Com.SafeRelease(ref _roiStaging);
            Com.SafeRelease(ref _hudSrv); Com.SafeRelease(ref _hudTex);
            Com.SafeRelease(ref _captureSrv); Com.SafeRelease(ref _captureTex);
            Com.SafeRelease(ref _blurCb); Com.SafeRelease(ref _glassCb);
            Com.SafeRelease(ref _sampler); Com.SafeRelease(ref _vs); Com.SafeRelease(ref _blitPs);
            Com.SafeRelease(ref _blurPs); Com.SafeRelease(ref _glassPs);
            Com.SafeRelease(ref _backRtv); Com.SafeRelease(ref _dcompVisual);
            Com.SafeRelease(ref _dcompTarget); Com.SafeRelease(ref _dcompDev);
            Com.SafeRelease(ref _swapChain); Com.SafeRelease(ref _ctx);
            Com.SafeRelease(ref _device); Com.SafeRelease(ref _factory);
        }
    }
}
