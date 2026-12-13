using System;
using System.Runtime.InteropServices;

namespace HuoyingJishiqi {
    internal sealed class DesktopCapture : IDisposable {
        public IntPtr Adapter;
        public IntPtr Output1;
        public IntPtr Duplication;
        public int DeskX, DeskY, DeskW, DeskH;
        public bool HasFrame;
        public int LastDuplHr, LastAcquireHr;
        public bool LastGdiOk;
        private int _lastDuplRetryTick;
        private int _lastGdiTick;
        private IntPtr _gdiMemDc, _gdiDib, _gdiOld, _gdiBits;
        private int _gdiW, _gdiH;

        public bool ContainsPoint(int x, int y) {
            return DeskW > 0 && DeskH > 0 && x >= DeskX && x < DeskX + DeskW && y >= DeskY && y < DeskY + DeskH;
        }

        public void SelectPrimaryOutput(IntPtr factory) {
            SelectOutputContaining(factory, 0, 0);
        }

        public void SelectOutputContaining(IntPtr factory, int targetX, int targetY) {
            Com.SafeRelease(ref Duplication);
            Com.SafeRelease(ref Output1);
            Com.SafeRelease(ref Adapter);

            IntPtr fallbackAdapter = IntPtr.Zero;
            IntPtr fallbackOutput = IntPtr.Zero;
            DXGI_OUTPUT_DESC fallbackDesc = new DXGI_OUTPUT_DESC();

            for (uint ai = 0; ; ai++) {
                IntPtr adapter;
                int hr = D3D11Api.EnumAdapters1(factory, ai, out adapter);
                if (hr == DxConst.DXGI_ERROR_NOT_FOUND) break;
                Com.Check(hr, "EnumAdapters1");

                bool keepAdapter = false;
                for (uint oi = 0; ; oi++) {
                    IntPtr output;
                    hr = D3D11Api.EnumOutputs(adapter, oi, out output);
                    if (hr == DxConst.DXGI_ERROR_NOT_FOUND) break;
                    Com.Check(hr, "EnumOutputs");

                    DXGI_OUTPUT_DESC desc;
                    Com.Check(D3D11Api.GetOutputDesc(output, out desc), "GetOutputDesc");
                    if (desc.AttachedToDesktop != 0) {
                        bool hitsTarget = desc.DesktopCoordinates.Left <= targetX && desc.DesktopCoordinates.Right > targetX
                                       && desc.DesktopCoordinates.Top <= targetY && desc.DesktopCoordinates.Bottom > targetY;
                        if (hitsTarget) {
                            Com.SafeRelease(ref fallbackOutput);
                            Com.SafeRelease(ref fallbackAdapter);
                            Adapter = adapter;
                            Output1 = Com.QueryInterface(output, Guids.IDXGIOutput1);
                            Com.SafeRelease(ref output);
                            ApplyDesc(desc);
                            return;
                        }
                        bool isPrimary = desc.DesktopCoordinates.Left <= 0 && desc.DesktopCoordinates.Right > 0
                                      && desc.DesktopCoordinates.Top <= 0 && desc.DesktopCoordinates.Bottom > 0;
                        if (fallbackOutput == IntPtr.Zero || isPrimary) {
                            Com.SafeRelease(ref fallbackOutput);
                            Com.SafeRelease(ref fallbackAdapter);
                            fallbackAdapter = adapter;
                            fallbackOutput = output;
                            fallbackDesc = desc;
                            keepAdapter = true;
                            continue;
                        }
                    }
                    Com.SafeRelease(ref output);
                }
                if (!keepAdapter) Com.SafeRelease(ref adapter);
            }

            if (fallbackOutput == IntPtr.Zero) throw new Exception("No active desktop display output found.");
            Adapter = fallbackAdapter;
            Output1 = Com.QueryInterface(fallbackOutput, Guids.IDXGIOutput1);
            Com.SafeRelease(ref fallbackOutput);
            ApplyDesc(fallbackDesc);
        }

        private void ApplyDesc(DXGI_OUTPUT_DESC desc) {
            DeskX = desc.DesktopCoordinates.Left;
            DeskY = desc.DesktopCoordinates.Top;
            DeskW = desc.DesktopCoordinates.Right - desc.DesktopCoordinates.Left;
            DeskH = desc.DesktopCoordinates.Bottom - desc.DesktopCoordinates.Top;
        }

        public void InitDuplication(IntPtr device) {
            Com.SafeRelease(ref Duplication);
            _lastDuplRetryTick = Environment.TickCount;
            int hr = D3D11Api.DuplicateOutput(Output1, device, out Duplication);
            LastDuplHr = hr;
            if (hr < 0) Duplication = IntPtr.Zero;
        }

        public bool TryAcquire(IntPtr device, IntPtr ctx, IntPtr captureTex, uint timeoutMs) {
            if (Duplication == IntPtr.Zero) {
                if (unchecked(Environment.TickCount - _lastDuplRetryTick) > 3000) InitDuplication(device);
                if (Duplication == IntPtr.Zero) {
                    if (unchecked(Environment.TickCount - _lastGdiTick) >= 50) {
                        _lastGdiTick = Environment.TickCount;
                        SeedWithGdi(ctx, captureTex);
                        return LastGdiOk;
                    }
                    return false;
                }
            }
            DXGI_OUTDUPL_FRAME_INFO info;
            IntPtr res;
            int hr = D3D11Api.AcquireNextFrame(Duplication, timeoutMs, out info, out res);
            LastAcquireHr = hr;
            if (hr == DxConst.DXGI_ERROR_WAIT_TIMEOUT) return false;
            if (hr == DxConst.DXGI_ERROR_ACCESS_LOST) {
                Com.SafeRelease(ref Duplication);
                return false;
            }
            if (hr < 0) return false;
            try {
                if (res != IntPtr.Zero) {
                    IntPtr tex = Com.QueryInterface(res, Guids.ID3D11Texture2D);
                    try {
                        D3D11Api.CopyResource(ctx, captureTex, tex);
                        HasFrame = true;
                        return true;
                    } finally { Com.SafeRelease(ref tex); }
                }
                return false;
            } finally {
                Com.SafeRelease(ref res);
                D3D11Api.ReleaseFrame(Duplication);
            }
        }

        public void SeedWithGdi(IntPtr ctx, IntPtr captureTex) {
            IntPtr screenDc = Win32Ext.GetDC(IntPtr.Zero);
            try {
                if (_gdiMemDc == IntPtr.Zero || _gdiW != DeskW || _gdiH != DeskH) {
                    FreeGdiCache();
                    _gdiMemDc = Win32Ext.CreateCompatibleDC(screenDc);
                    Win32.BITMAPINFO bmi = new Win32.BITMAPINFO();
                    bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
                    bmi.bmiHeader.biWidth = DeskW;
                    bmi.bmiHeader.biHeight = -DeskH;
                    bmi.bmiHeader.biPlanes = 1;
                    bmi.bmiHeader.biBitCount = 32;
                    _gdiDib = Win32Ext.CreateDIBSection(_gdiMemDc, ref bmi, 0, out _gdiBits, IntPtr.Zero, 0);
                    _gdiOld = Win32Ext.SelectObject(_gdiMemDc, _gdiDib);
                    _gdiW = DeskW; _gdiH = DeskH;
                }
                LastGdiOk = Win32Ext.BitBlt(_gdiMemDc, 0, 0, DeskW, DeskH, screenDc, DeskX, DeskY, Win32.SRCCOPY);
                if (LastGdiOk && _gdiBits != IntPtr.Zero) {
                    D3D11Api.UpdateSubresource(ctx, captureTex, _gdiBits, (uint)(DeskW * 4));
                    HasFrame = true;
                }
            } finally {
                Win32Ext.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void FreeGdiCache() {
            if (_gdiMemDc != IntPtr.Zero && _gdiOld != IntPtr.Zero) Win32Ext.SelectObject(_gdiMemDc, _gdiOld);
            if (_gdiDib != IntPtr.Zero) { Win32Ext.DeleteObject(_gdiDib); _gdiDib = IntPtr.Zero; }
            if (_gdiMemDc != IntPtr.Zero) { Win32Ext.DeleteDC(_gdiMemDc); _gdiMemDc = IntPtr.Zero; }
            _gdiOld = IntPtr.Zero; _gdiBits = IntPtr.Zero; _gdiW = 0; _gdiH = 0;
        }

        public void Dispose() {
            FreeGdiCache();
            Com.SafeRelease(ref Duplication);
            Com.SafeRelease(ref Output1);
            Com.SafeRelease(ref Adapter);
        }
    }
}
