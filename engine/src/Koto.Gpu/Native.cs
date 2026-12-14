using System.Runtime.InteropServices;

namespace Koto.Gpu;

#pragma warning disable CS1591 // the C names say it: see webgpu.h of the pinned wgpu-native release

/// <summary>
/// The slice of webgpu.h and wgpu.h that Koto uses, for wgpu-native <see cref="WgpuVersion"/>. Hand-written so it
/// matches the pinned release exactly; grow it as the renderer needs more. Layouts follow the C structs on x64.
/// </summary>
internal static unsafe partial class Native
{
    /// <summary>The wgpu-native release these bindings are written against (engine/tools/fetch-wgpu.ps1 pins it).</summary>
    public const string WgpuVersion = "v29.0.0.0";

    private const string Lib = "wgpu_native";

    public static readonly nuint StrLen = nuint.MaxValue;
    public const uint DepthSliceUndefined = uint.MaxValue;

    // enums
    public const uint STypeShaderSourceWgsl = 0x02;
    public const uint STypeSurfaceSourceWindowsHwnd = 0x05;
    public const uint CallbackModeAllowProcessEvents = 0x02;
    public const uint RequestAdapterSuccess = 0x01;
    public const uint RequestDeviceSuccess = 0x01;
    public const uint MapAsyncSuccess = 0x01;
    public const uint TextureFormatRgba8Unorm = 0x16;
    public const uint TextureFormatBgra8Unorm = 0x1B;
    public const uint TextureDimension2D = 0x02;
    public const uint LoadOpClear = 0x02;
    public const uint StoreOpStore = 0x01;
    public const uint TopologyTriangleList = 0x04;
    public const uint FrontFaceCcw = 0x01;
    public const uint CullModeNone = 0x01;
    public const uint TextureAspectAll = 0x01;
    public const uint PresentModeFifo = 0x01;
    public const uint CompositeAlphaAuto = 0x00;
    public const uint SurfaceTextureSuccessOptimal = 0x01;
    public const uint SurfaceTextureSuccessSuboptimal = 0x02;

    // flags (64-bit in this header)
    public const ulong BufferUsageMapRead = 0x01;
    public const ulong BufferUsageCopyDst = 0x08;
    public const ulong MapModeRead = 0x01;
    public const ulong TextureUsageCopySrc = 0x01;
    public const ulong TextureUsageRenderAttachment = 0x10;
    public const ulong ColorWriteMaskAll = 0x0F;

    [StructLayout(LayoutKind.Sequential)]
    public struct StringView
    {
        public byte* Data;
        public nuint Length;

        public static StringView Null => new() { Data = null, Length = StrLen };

        public readonly override string ToString() => Data is null ? "" : Length == StrLen
            ? Marshal.PtrToStringUTF8((nint)Data) ?? ""
            : System.Text.Encoding.UTF8.GetString(Data, (int)Length);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ChainedStruct
    {
        public ChainedStruct* Next;
        public uint SType;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RequestAdapterOptions
    {
        public ChainedStruct* NextInChain;
        public uint FeatureLevel;
        public uint PowerPreference;
        public uint ForceFallbackAdapter;
        public uint BackendType;
        public nint CompatibleSurface;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CallbackInfo
    {
        public ChainedStruct* NextInChain;
        public uint Mode;
        public nint Callback;
        public void* Userdata1;
        public void* Userdata2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UncapturedErrorCallbackInfo
    {
        public ChainedStruct* NextInChain;
        public nint Callback;
        public void* Userdata1;
        public void* Userdata2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QueueDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nuint RequiredFeatureCount;
        public void* RequiredFeatures;
        public void* RequiredLimits;
        public QueueDescriptor DefaultQueue;
        public CallbackInfo DeviceLostCallbackInfo;
        public UncapturedErrorCallbackInfo UncapturedErrorCallbackInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Extent3D
    {
        public uint Width;
        public uint Height;
        public uint DepthOrArrayLayers;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TextureDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public ulong Usage;
        public uint Dimension;
        public Extent3D Size;
        public uint Format;
        public uint MipLevelCount;
        public uint SampleCount;
        public nuint ViewFormatCount;
        public uint* ViewFormats;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ShaderSourceWgsl
    {
        public ChainedStruct Chain;
        public StringView Code;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ShaderModuleDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VertexState
    {
        public ChainedStruct* NextInChain;
        public nint Module;
        public StringView EntryPoint;
        public nuint ConstantCount;
        public void* Constants;
        public nuint BufferCount;
        public void* Buffers;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PrimitiveState
    {
        public ChainedStruct* NextInChain;
        public uint Topology;
        public uint StripIndexFormat;
        public uint FrontFace;
        public uint CullMode;
        public uint UnclippedDepth;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MultisampleState
    {
        public ChainedStruct* NextInChain;
        public uint Count;
        public uint Mask;
        public uint AlphaToCoverageEnabled;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ColorTargetState
    {
        public ChainedStruct* NextInChain;
        public uint Format;
        public void* Blend;
        public ulong WriteMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FragmentState
    {
        public ChainedStruct* NextInChain;
        public nint Module;
        public StringView EntryPoint;
        public nuint ConstantCount;
        public void* Constants;
        public nuint TargetCount;
        public ColorTargetState* Targets;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RenderPipelineDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nint Layout;
        public VertexState Vertex;
        public PrimitiveState Primitive;
        public void* DepthStencil;
        public MultisampleState Multisample;
        public FragmentState* Fragment;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Color
    {
        public double R;
        public double G;
        public double B;
        public double A;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RenderPassColorAttachment
    {
        public ChainedStruct* NextInChain;
        public nint View;
        public uint DepthSlice;
        public nint ResolveTarget;
        public uint LoadOp;
        public uint StoreOp;
        public Color ClearValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RenderPassDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nuint ColorAttachmentCount;
        public RenderPassColorAttachment* ColorAttachments;
        public void* DepthStencilAttachment;
        public nint OcclusionQuerySet;
        public void* TimestampWrites;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public ulong Usage;
        public ulong Size;
        public uint MappedAtCreation;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Origin3D
    {
        public uint X;
        public uint Y;
        public uint Z;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TexelCopyTextureInfo
    {
        public nint Texture;
        public uint MipLevel;
        public Origin3D Origin;
        public uint Aspect;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TexelCopyBufferLayout
    {
        public ulong Offset;
        public uint BytesPerRow;
        public uint RowsPerImage;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TexelCopyBufferInfo
    {
        public TexelCopyBufferLayout Layout;
        public nint Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SurfaceSourceWindowsHwnd
    {
        public ChainedStruct Chain;
        public nint Hinstance;
        public nint Hwnd;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SurfaceDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SurfaceCapabilities
    {
        public ChainedStruct* NextInChain;
        public ulong Usages;
        public nuint FormatCount;
        public uint* Formats;
        public nuint PresentModeCount;
        public uint* PresentModes;
        public nuint AlphaModeCount;
        public uint* AlphaModes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SurfaceConfiguration
    {
        public ChainedStruct* NextInChain;
        public nint Device;
        public uint Format;
        public ulong Usage;
        public uint Width;
        public uint Height;
        public nuint ViewFormatCount;
        public uint* ViewFormats;
        public uint AlphaMode;
        public uint PresentMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SurfaceTexture
    {
        public ChainedStruct* NextInChain;
        public nint Texture;
        public uint Status;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AdapterInfo
    {
        public ChainedStruct* NextInChain;
        public StringView Vendor;
        public StringView Architecture;
        public StringView Device;
        public StringView Description;
        public uint BackendType;
        public uint AdapterType;
        public uint VendorId;
        public uint DeviceId;
        public uint SubgroupMinSize;
        public uint SubgroupMaxSize;
    }

    [LibraryImport(Lib, EntryPoint = "wgpuCreateInstance")]
    public static partial nint CreateInstance(void* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuInstanceRequestAdapter")]
    public static partial ulong InstanceRequestAdapter(nint instance, RequestAdapterOptions* options, CallbackInfo callbackInfo);

    [LibraryImport(Lib, EntryPoint = "wgpuInstanceProcessEvents")]
    public static partial void InstanceProcessEvents(nint instance);

    [LibraryImport(Lib, EntryPoint = "wgpuInstanceCreateSurface")]
    public static partial nint InstanceCreateSurface(nint instance, SurfaceDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuAdapterRequestDevice")]
    public static partial ulong AdapterRequestDevice(nint adapter, DeviceDescriptor* descriptor, CallbackInfo callbackInfo);

    [LibraryImport(Lib, EntryPoint = "wgpuAdapterGetInfo")]
    public static partial uint AdapterGetInfo(nint adapter, AdapterInfo* info);

    [LibraryImport(Lib, EntryPoint = "wgpuAdapterInfoFreeMembers")]
    public static partial void AdapterInfoFreeMembers(AdapterInfo info);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceGetQueue")]
    public static partial nint DeviceGetQueue(nint device);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateTexture")]
    public static partial nint DeviceCreateTexture(nint device, TextureDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuTextureCreateView")]
    public static partial nint TextureCreateView(nint texture, void* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateShaderModule")]
    public static partial nint DeviceCreateShaderModule(nint device, ShaderModuleDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateRenderPipeline")]
    public static partial nint DeviceCreateRenderPipeline(nint device, RenderPipelineDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateBuffer")]
    public static partial nint DeviceCreateBuffer(nint device, BufferDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateCommandEncoder")]
    public static partial nint DeviceCreateCommandEncoder(nint device, void* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandEncoderBeginRenderPass")]
    public static partial nint CommandEncoderBeginRenderPass(nint encoder, RenderPassDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderSetPipeline")]
    public static partial void RenderPassEncoderSetPipeline(nint pass, nint pipeline);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderDraw")]
    public static partial void RenderPassEncoderDraw(nint pass, uint vertexCount, uint instanceCount, uint firstVertex, uint firstInstance);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderEnd")]
    public static partial void RenderPassEncoderEnd(nint pass);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandEncoderCopyTextureToBuffer")]
    public static partial void CommandEncoderCopyTextureToBuffer(nint encoder, TexelCopyTextureInfo* source, TexelCopyBufferInfo* destination, Extent3D* copySize);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandEncoderFinish")]
    public static partial nint CommandEncoderFinish(nint encoder, void* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuQueueSubmit")]
    public static partial void QueueSubmit(nint queue, nuint count, nint* commands);

    [LibraryImport(Lib, EntryPoint = "wgpuBufferMapAsync")]
    public static partial ulong BufferMapAsync(nint buffer, ulong mode, nuint offset, nuint size, CallbackInfo callbackInfo);

    [LibraryImport(Lib, EntryPoint = "wgpuBufferGetConstMappedRange")]
    public static partial void* BufferGetConstMappedRange(nint buffer, nuint offset, nuint size);

    [LibraryImport(Lib, EntryPoint = "wgpuBufferUnmap")]
    public static partial void BufferUnmap(nint buffer);

    [LibraryImport(Lib, EntryPoint = "wgpuDevicePoll")]
    public static partial uint DevicePoll(nint device, uint wait, void* submissionIndex);

    [LibraryImport(Lib, EntryPoint = "wgpuSurfaceGetCapabilities")]
    public static partial uint SurfaceGetCapabilities(nint surface, nint adapter, SurfaceCapabilities* capabilities);

    [LibraryImport(Lib, EntryPoint = "wgpuSurfaceCapabilitiesFreeMembers")]
    public static partial void SurfaceCapabilitiesFreeMembers(SurfaceCapabilities capabilities);

    [LibraryImport(Lib, EntryPoint = "wgpuSurfaceConfigure")]
    public static partial void SurfaceConfigure(nint surface, SurfaceConfiguration* config);

    [LibraryImport(Lib, EntryPoint = "wgpuSurfaceGetCurrentTexture")]
    public static partial void SurfaceGetCurrentTexture(nint surface, SurfaceTexture* texture);

    [LibraryImport(Lib, EntryPoint = "wgpuSurfacePresent")]
    public static partial uint SurfacePresent(nint surface);

    [LibraryImport(Lib, EntryPoint = "wgpuInstanceRelease")]
    public static partial void InstanceRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuAdapterRelease")]
    public static partial void AdapterRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceRelease")]
    public static partial void DeviceRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuQueueRelease")]
    public static partial void QueueRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuTextureRelease")]
    public static partial void TextureRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuTextureViewRelease")]
    public static partial void TextureViewRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuShaderModuleRelease")]
    public static partial void ShaderModuleRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPipelineRelease")]
    public static partial void RenderPipelineRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuBufferRelease")]
    public static partial void BufferRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandEncoderRelease")]
    public static partial void CommandEncoderRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandBufferRelease")]
    public static partial void CommandBufferRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderRelease")]
    public static partial void RenderPassEncoderRelease(nint o);

    [LibraryImport(Lib, EntryPoint = "wgpuSurfaceRelease")]
    public static partial void SurfaceRelease(nint o);
}
