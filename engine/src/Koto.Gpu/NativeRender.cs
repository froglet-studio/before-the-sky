using System.Runtime.InteropServices;

namespace Koto.Gpu;

#pragma warning disable CS1591 // the C names say it: see webgpu.h of the pinned wgpu-native release

/// <summary>The part of webgpu.h the M3 renderer adds: depth, compute, storage buffers, texture views and arrays.</summary>
internal static unsafe partial class Native
{
    public const uint TextureFormatR16Float = 0x09;
    public const uint TextureFormatR32Float = 0x0E;
    public const uint TextureFormatRgba16Float = 0x28;
    public const uint TextureFormatRgba32Float = 0x29;
    public const uint TextureFormatDepth32Float = 0x30;
    public const uint BufferBindingTypeStorage = 0x03;
    public const uint BufferBindingTypeReadOnlyStorage = 0x04;
    public const uint SamplerBindingTypeNonFiltering = 0x03;
    public const uint SamplerBindingTypeComparison = 0x04;
    public const uint TextureSampleTypeUnfilterableFloat = 0x03;
    public const uint TextureSampleTypeDepth = 0x04;
    public const uint TextureViewDimension2DArray = 0x03;
    public const uint TextureAspectDepthOnly = 0x03;
    public const uint CompareFunctionLess = 0x02;
    public const uint CompareFunctionLessEqual = 0x04;
    public const uint CompareFunctionGreater = 0x05;
    public const uint CompareFunctionAlways = 0x08;
    public const uint StencilOperationKeep = 0x01;
    public const uint OptionalBoolFalse = 0x00;
    public const uint OptionalBoolTrue = 0x01;
    public const uint CullModeBack = 0x03;
    public const uint LoadOpLoad = 0x01;
    public const uint StoreOpDiscard = 0x02;
    public const uint VertexFormatFloat32x3 = 0x1E;
    public const uint VertexFormatFloat32x4 = 0x1F;
    public const uint IndexFormatUint32 = 0x02;
    public const uint AddressModeRepeat = 0x02;
    public const uint FilterModeNearest = 0x01;
    public const uint MipmapFilterModeNearest = 0x01;
    public const ulong ShaderStageCompute = 0x04;
    public const ulong BufferUsageCopySrc = 0x04;
    public const ulong BufferUsageStorage = 0x80;

    [StructLayout(LayoutKind.Sequential)]
    public struct StencilFaceState
    {
        public uint Compare;
        public uint FailOp;
        public uint DepthFailOp;
        public uint PassOp;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DepthStencilState
    {
        public ChainedStruct* NextInChain;
        public uint Format;
        public uint DepthWriteEnabled;
        public uint DepthCompare;
        public StencilFaceState StencilFront;
        public StencilFaceState StencilBack;
        public uint StencilReadMask;
        public uint StencilWriteMask;
        public int DepthBias;
        public float DepthBiasSlopeScale;
        public float DepthBiasClamp;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RenderPassDepthStencilAttachment
    {
        public ChainedStruct* NextInChain;
        public nint View;
        public uint DepthLoadOp;
        public uint DepthStoreOp;
        public float DepthClearValue;
        public uint DepthReadOnly;
        public uint StencilLoadOp;
        public uint StencilStoreOp;
        public uint StencilClearValue;
        public uint StencilReadOnly;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TextureViewDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public uint Format;
        public uint Dimension;
        public uint BaseMipLevel;
        public uint MipLevelCount;
        public uint BaseArrayLayer;
        public uint ArrayLayerCount;
        public uint Aspect;
        public ulong Usage;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ComputeState
    {
        public ChainedStruct* NextInChain;
        public nint Module;
        public StringView EntryPoint;
        public nuint ConstantCount;
        public void* Constants;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ComputePipelineDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nint Layout;
        public ComputeState Compute;
    }

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateComputePipeline")]
    public static partial nint DeviceCreateComputePipeline(nint device, ComputePipelineDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePipelineGetBindGroupLayout")]
    public static partial nint ComputePipelineGetBindGroupLayout(nint pipeline, uint groupIndex);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPipelineGetBindGroupLayout")]
    public static partial nint RenderPipelineGetBindGroupLayout(nint pipeline, uint groupIndex);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePipelineRelease")]
    public static partial void ComputePipelineRelease(nint pipeline);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandEncoderBeginComputePass")]
    public static partial nint CommandEncoderBeginComputePass(nint encoder, void* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePassEncoderSetPipeline")]
    public static partial void ComputePassEncoderSetPipeline(nint pass, nint pipeline);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePassEncoderSetBindGroup")]
    public static partial void ComputePassEncoderSetBindGroup(nint pass, uint index, nint group, nuint dynamicOffsetCount, uint* dynamicOffsets);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePassEncoderDispatchWorkgroups")]
    public static partial void ComputePassEncoderDispatchWorkgroups(nint pass, uint x, uint y, uint z);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePassEncoderEnd")]
    public static partial void ComputePassEncoderEnd(nint pass);

    [LibraryImport(Lib, EntryPoint = "wgpuComputePassEncoderRelease")]
    public static partial void ComputePassEncoderRelease(nint pass);

    [LibraryImport(Lib, EntryPoint = "wgpuCommandEncoderCopyBufferToBuffer")]
    public static partial void CommandEncoderCopyBufferToBuffer(nint encoder, nint source, ulong sourceOffset, nint destination, ulong destinationOffset, ulong size);

    [LibraryImport(Lib, EntryPoint = "wgpuTextureCreateView")]
    public static partial nint TextureCreateViewWith(nint texture, TextureViewDescriptor* descriptor);
}
