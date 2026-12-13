using System;
using System.Runtime.InteropServices;

namespace HuoyingJishiqi {
    internal static class D3D11Api {
        [DllImport("dxgi.dll")]
        public static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

        [DllImport("d3d11.dll")]
        public static extern int D3D11CreateDevice(
            IntPtr adapter, uint driverType, IntPtr software, uint flags,
            IntPtr featureLevels, uint featureLevelCount, uint sdkVersion,
            out IntPtr device, out uint featureLevel, out IntPtr context);

        [DllImport("dcomp.dll")]
        public static extern int DCompositionCreateDevice(IntPtr dxgiDevice, ref Guid iid, out IntPtr dcompDevice);

        [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
        public static extern int D3DCompile(
            byte[] srcData, IntPtr srcSize, string srcName, IntPtr defines, IntPtr include,
            string entryPoint, string target, uint flags1, uint flags2, out IntPtr code, out IntPtr errorMsgs);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1Fn(IntPtr p, uint idx, out IntPtr adapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumOutputsFn(IntPtr p, uint idx, out IntPtr output);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetOutputDescFn(IntPtr p, out DXGI_OUTPUT_DESC desc);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DuplicateOutputFn(IntPtr p, IntPtr device, out IntPtr dupl);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int AcquireNextFrameFn(IntPtr p, uint timeoutMs, out DXGI_OUTDUPL_FRAME_INFO info, out IntPtr res);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ReleaseFrameFn(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSwapChainForCompFn(IntPtr p, IntPtr device, ref DXGI_SWAP_CHAIN_DESC1 desc, IntPtr restrict, out IntPtr swapChain);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PresentFn(IntPtr p, uint syncInterval, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBufferFn(IntPtr p, uint idx, ref Guid riid, out IntPtr surf);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ResizeBuffersFn(IntPtr p, uint count, uint w, uint h, uint fmt, uint flags);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBufferFn(IntPtr p, ref D3D11_BUFFER_DESC desc, IntPtr init, out IntPtr buf);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTex2DFn(IntPtr p, ref D3D11_TEXTURE2D_DESC desc, IntPtr init, out IntPtr tex);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSRVFn(IntPtr p, IntPtr res, IntPtr desc, out IntPtr srv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateRTVFn(IntPtr p, IntPtr res, IntPtr desc, out IntPtr rtv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateVSFn(IntPtr p, IntPtr code, IntPtr len, IntPtr linkage, out IntPtr vs);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreatePSFn(IntPtr p, IntPtr code, IntPtr len, IntPtr linkage, out IntPtr ps);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSamplerFn(IntPtr p, ref D3D11_SAMPLER_DESC desc, out IntPtr samp);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr GetBufPtrFn(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr GetBufSizeFn(IntPtr p);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetShaderFn(IntPtr p, IntPtr shader, IntPtr cls, uint num);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetArrFn(IntPtr p, uint start, uint count, IntPtr[] items);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawFn(IntPtr p, uint count, uint start);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int MapFn(IntPtr p, IntPtr res, uint sub, uint type, uint flags, out D3D11_MAPPED_SUBRESOURCE mapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UnmapFn(IntPtr p, IntPtr res, uint sub);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetTopologyFn(IntPtr p, uint topo);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void OMSetRTFn(IntPtr p, uint count, IntPtr[] rtvs, IntPtr dsv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void RSSetViewportsFn(IntPtr p, uint count, ref D3D11_VIEWPORT vp);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CopySubresRegionFn(IntPtr p, IntPtr dst, uint dstSub, uint dstX, uint dstY, uint dstZ, IntPtr src, uint srcSub, ref D3D11_BOX srcBox);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CopyResFn(IntPtr p, IntPtr dst, IntPtr src);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UpdateSubresFn(IntPtr p, IntPtr dst, uint sub, IntPtr box, IntPtr src, uint rowPitch, uint depthPitch);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ClearRTVFn(IntPtr p, IntPtr rtv, float[] rgba);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DCompCommitFn(IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DCompCreateTargetFn(IntPtr p, IntPtr hwnd, int topmost, out IntPtr target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DCompCreateVisualFn(IntPtr p, out IntPtr visual);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DCompSetRootFn(IntPtr p, IntPtr visual);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DCompSetContentFn(IntPtr p, IntPtr content);

        public static int EnumAdapters1(IntPtr f, uint i, out IntPtr a) { return Com.GetFn<EnumAdapters1Fn>(f, 12)(f, i, out a); }
        public static int EnumOutputs(IntPtr a, uint i, out IntPtr o) { return Com.GetFn<EnumOutputsFn>(a, 7)(a, i, out o); }
        public static int GetOutputDesc(IntPtr o, out DXGI_OUTPUT_DESC d) { return Com.GetFn<GetOutputDescFn>(o, 7)(o, out d); }
        public static int DuplicateOutput(IntPtr o1, IntPtr dev, out IntPtr dupl) { return Com.GetFn<DuplicateOutputFn>(o1, 22)(o1, dev, out dupl); }
        public static int AcquireNextFrame(IntPtr d, uint ms, out DXGI_OUTDUPL_FRAME_INFO i, out IntPtr r) { return Com.GetFn<AcquireNextFrameFn>(d, 8)(d, ms, out i, out r); }
        public static int ReleaseFrame(IntPtr d) { return Com.GetFn<ReleaseFrameFn>(d, 14)(d); }
        public static int CreateSwapChainForComp(IntPtr f2, IntPtr dev, ref DXGI_SWAP_CHAIN_DESC1 d, out IntPtr sc) { return Com.GetFn<CreateSwapChainForCompFn>(f2, 24)(f2, dev, ref d, IntPtr.Zero, out sc); }
        public static int Present(IntPtr sc, uint sync, uint flags) { return Com.GetFn<PresentFn>(sc, 8)(sc, sync, flags); }
        public static int GetBuffer(IntPtr sc, uint idx, ref Guid iid, out IntPtr s) { return Com.GetFn<GetBufferFn>(sc, 9)(sc, idx, ref iid, out s); }
        public static int ResizeBuffers(IntPtr sc, uint c, uint w, uint h, uint f, uint fl) { return Com.GetFn<ResizeBuffersFn>(sc, 13)(sc, c, w, h, f, fl); }

        public static IntPtr CreateBuffer(IntPtr dev, ref D3D11_BUFFER_DESC d) { IntPtr b; Com.Check(Com.GetFn<CreateBufferFn>(dev, 3)(dev, ref d, IntPtr.Zero, out b), "CreateBuffer"); return b; }
        public static IntPtr CreateTexture2D(IntPtr dev, ref D3D11_TEXTURE2D_DESC d) { IntPtr t; Com.Check(Com.GetFn<CreateTex2DFn>(dev, 5)(dev, ref d, IntPtr.Zero, out t), "CreateTexture2D"); return t; }
        public static IntPtr CreateSRV(IntPtr dev, IntPtr res) { IntPtr s; Com.Check(Com.GetFn<CreateSRVFn>(dev, 7)(dev, res, IntPtr.Zero, out s), "CreateSRV"); return s; }
        public static IntPtr CreateRTV(IntPtr dev, IntPtr res) { IntPtr r; Com.Check(Com.GetFn<CreateRTVFn>(dev, 9)(dev, res, IntPtr.Zero, out r), "CreateRTV"); return r; }
        public static IntPtr CreateVS(IntPtr dev, IntPtr blob) { IntPtr vs; Com.Check(Com.GetFn<CreateVSFn>(dev, 12)(dev, GetBlobPtr(blob), GetBlobSize(blob), IntPtr.Zero, out vs), "CreateVS"); return vs; }
        public static IntPtr CreatePS(IntPtr dev, IntPtr blob) { IntPtr ps; Com.Check(Com.GetFn<CreatePSFn>(dev, 15)(dev, GetBlobPtr(blob), GetBlobSize(blob), IntPtr.Zero, out ps), "CreatePS"); return ps; }
        public static IntPtr CreateSampler(IntPtr dev, ref D3D11_SAMPLER_DESC d) { IntPtr s; Com.Check(Com.GetFn<CreateSamplerFn>(dev, 23)(dev, ref d, out s), "CreateSampler"); return s; }

        public static IntPtr GetBlobPtr(IntPtr blob) { return Com.GetFn<GetBufPtrFn>(blob, 3)(blob); }
        public static IntPtr GetBlobSize(IntPtr blob) { return Com.GetFn<GetBufSizeFn>(blob, 4)(blob); }

        public static void PSSetSRVs(IntPtr ctx, uint start, IntPtr[] srvs) { Com.GetFn<SetArrFn>(ctx, 8)(ctx, start, (uint)srvs.Length, srvs); }
        public static void PSSetShader(IntPtr ctx, IntPtr ps) { Com.GetFn<SetShaderFn>(ctx, 9)(ctx, ps, IntPtr.Zero, 0); }
        public static void PSSetSamplers(IntPtr ctx, uint start, IntPtr[] s) { Com.GetFn<SetArrFn>(ctx, 10)(ctx, start, (uint)s.Length, s); }
        public static void VSSetShader(IntPtr ctx, IntPtr vs) { Com.GetFn<SetShaderFn>(ctx, 11)(ctx, vs, IntPtr.Zero, 0); }
        public static void Draw(IntPtr ctx, uint count, uint start) { Com.GetFn<DrawFn>(ctx, 13)(ctx, count, start); }
        public static int Map(IntPtr ctx, IntPtr res, uint type, out D3D11_MAPPED_SUBRESOURCE m) { return Com.GetFn<MapFn>(ctx, 14)(ctx, res, 0, type, 0, out m); }
        public static void Unmap(IntPtr ctx, IntPtr res) { Com.GetFn<UnmapFn>(ctx, 15)(ctx, res, 0); }
        public static void PSSetCBs(IntPtr ctx, uint start, IntPtr[] cbs) { Com.GetFn<SetArrFn>(ctx, 16)(ctx, start, (uint)cbs.Length, cbs); }
        public static void IASetTopology(IntPtr ctx, uint topo) { Com.GetFn<SetTopologyFn>(ctx, 24)(ctx, topo); }
        public static void OMSetRT(IntPtr ctx, IntPtr rtv) { Com.GetFn<OMSetRTFn>(ctx, 33)(ctx, 1, new IntPtr[] { rtv }, IntPtr.Zero); }
        public static void RSSetViewport(IntPtr ctx, float w, float h) {
            D3D11_VIEWPORT vp = new D3D11_VIEWPORT { TopLeftX = 0, TopLeftY = 0, Width = w, Height = h, MinDepth = 0, MaxDepth = 1 };
            Com.GetFn<RSSetViewportsFn>(ctx, 44)(ctx, 1, ref vp);
        }
        public static void CopySubresourceRegion(IntPtr ctx, IntPtr dst, uint dstX, uint dstY, IntPtr src, ref D3D11_BOX box) {
            Com.GetFn<CopySubresRegionFn>(ctx, 46)(ctx, dst, 0, dstX, dstY, 0, src, 0, ref box);
        }
        public static void CopyResource(IntPtr ctx, IntPtr dst, IntPtr src) { Com.GetFn<CopyResFn>(ctx, 47)(ctx, dst, src); }
        public static void UpdateSubresource(IntPtr ctx, IntPtr dst, IntPtr src, uint rowPitch) { Com.GetFn<UpdateSubresFn>(ctx, 48)(ctx, dst, 0, IntPtr.Zero, src, rowPitch, 0); }
        public static void ClearRTV(IntPtr ctx, IntPtr rtv, float[] rgba) { Com.GetFn<ClearRTVFn>(ctx, 50)(ctx, rtv, rgba); }

        public static void DCompCommit(IntPtr d) { Com.Check(Com.GetFn<DCompCommitFn>(d, 3)(d), "DCompCommit"); }
        public static IntPtr DCompCreateTarget(IntPtr d, IntPtr hwnd) { IntPtr t; Com.Check(Com.GetFn<DCompCreateTargetFn>(d, 6)(d, hwnd, 1, out t), "DCompCreateTarget"); return t; }
        public static IntPtr DCompCreateVisual(IntPtr d) { IntPtr v; Com.Check(Com.GetFn<DCompCreateVisualFn>(d, 7)(d, out v), "DCompCreateVisual"); return v; }
        public static void DCompSetRoot(IntPtr t, IntPtr v) { Com.Check(Com.GetFn<DCompSetRootFn>(t, 3)(t, v), "DCompSetRoot"); }
        public static void DCompSetContent(IntPtr v, IntPtr c) { Com.Check(Com.GetFn<DCompSetContentFn>(v, 15)(v, c), "DCompSetContent"); }

        public static IntPtr CompileShader(string hlsl, string entry, string target) {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(hlsl);
            IntPtr code, errs;
            int hr = D3DCompile(bytes, (IntPtr)bytes.Length, entry, IntPtr.Zero, IntPtr.Zero, entry, target, 0, 0, out code, out errs);
            if (hr < 0) {
                string msg = "";
                if (errs != IntPtr.Zero) {
                    msg = Marshal.PtrToStringAnsi(GetBlobPtr(errs), (int)GetBlobSize(errs));
                    Com.SafeRelease(ref errs);
                }
                throw new Exception("HLSL compile error (" + entry + "): " + msg);
            }
            Com.SafeRelease(ref errs);
            return code;
        }
    }
}
