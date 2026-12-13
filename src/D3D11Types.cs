using System;
using System.Runtime.InteropServices;

namespace HuoyingJishiqi {
    internal static class DxConst {
        public const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
        public const uint DXGI_USAGE_RENDER_TARGET_OUTPUT = 0x20;
        public const uint DXGI_SCALING_STRETCH = 0;
        public const uint DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL = 3;
        public const uint DXGI_ALPHA_MODE_PREMULTIPLIED = 1;

        public const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);
        public const int DXGI_ERROR_ACCESS_LOST = unchecked((int)0x887A0026);
        public const int DXGI_ERROR_WAIT_TIMEOUT = unchecked((int)0x887A0027);

        public const uint D3D_DRIVER_TYPE_UNKNOWN = 0;
        public const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;
        public const uint D3D11_SDK_VERSION = 7;

        public const uint D3D11_USAGE_DEFAULT = 0;
        public const uint D3D11_USAGE_DYNAMIC = 2;
        public const uint D3D11_USAGE_STAGING = 3;
        public const uint D3D11_BIND_CONSTANT_BUFFER = 0x4;
        public const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
        public const uint D3D11_BIND_RENDER_TARGET = 0x20;
        public const uint D3D11_CPU_ACCESS_WRITE = 0x10000;
        public const uint D3D11_CPU_ACCESS_READ = 0x20000;
        public const uint D3D11_MAP_READ = 1;
        public const uint D3D11_MAP_WRITE_DISCARD = 4;

        public const uint D3D11_FILTER_MIN_MAG_MIP_LINEAR = 0x15;
        public const uint D3D11_TEXTURE_ADDRESS_CLAMP = 3;
        public const uint D3D11_COMPARISON_NEVER = 1;
        public const uint D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_SAMPLE_DESC { public uint Count, Quality; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_SWAP_CHAIN_DESC1 {
        public uint Width, Height, Format;
        public int Stereo;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint BufferUsage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DXGI_OUTPUT_DESC {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public Win32.RECT DesktopCoordinates;
        public int AttachedToDesktop;
        public uint Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_OUTDUPL_FRAME_INFO {
        public long LastPresentTime, LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced, ProtectedContentMaskedOut;
        public int PointerPosX, PointerPosY, PointerVisible;
        public uint TotalMetadataBufferSize, PointerShapeBufferSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_TEXTURE2D_DESC {
        public uint Width, Height, MipLevels, ArraySize, Format;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint Usage, BindFlags, CPUAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_BUFFER_DESC {
        public uint ByteWidth, Usage, BindFlags, CPUAccessFlags, MiscFlags, StructureByteStride;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_SAMPLER_DESC {
        public uint Filter, AddressU, AddressV, AddressW;
        public float MipLODBias;
        public uint MaxAnisotropy, ComparisonFunc;
        public float Border0, Border1, Border2, Border3;
        public float MinLOD, MaxLOD;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_VIEWPORT {
        public float TopLeftX, TopLeftY, Width, Height, MinDepth, MaxDepth;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_MAPPED_SUBRESOURCE {
        public IntPtr pData;
        public uint RowPitch, DepthPitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_BOX {
        public uint left, top, front, right, bottom, back;
    }
}
