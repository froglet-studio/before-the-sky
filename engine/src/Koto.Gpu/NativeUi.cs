using System.Runtime.InteropServices;

namespace Koto.Gpu;

#pragma warning disable CS1591 // the C names say it: see webgpu.h of the pinned wgpu-native release

/// <summary>The part of webgpu.h the editor's UI renderer uses: bind groups, samplers, vertex layouts, blending.</summary>
internal static unsafe partial class Native
{
    public const uint TextureFormatRgba8UnormSrgb = 0x17;
    public const uint TextureFormatBgra8UnormSrgb = 0x1C;
    public const uint BufferBindingTypeUniform = 0x02;
    public const uint SamplerBindingTypeFiltering = 0x02;
    public const uint TextureSampleTypeFloat = 0x02;
    public const uint TextureViewDimension2D = 0x02;
    public const uint VertexFormatUnorm8x4 = 0x09;
    public const uint VertexFormatFloat32x2 = 0x1D;
    public const uint VertexStepModeVertex = 0x01;
    public const uint IndexFormatUint16 = 0x01;
    public const uint BlendOperationAdd = 0x01;
    public const uint BlendFactorOne = 0x02;
    public const uint BlendFactorSrcAlpha = 0x05;
    public const uint BlendFactorOneMinusSrcAlpha = 0x06;
    public const uint AddressModeClampToEdge = 0x01;
    public const uint FilterModeLinear = 0x02;
    public const uint MipmapFilterModeLinear = 0x02;
    public const ulong WholeSize = ulong.MaxValue;
    public const ulong ShaderStageVertex = 0x01;
    public const ulong ShaderStageFragment = 0x02;
    public const ulong BufferUsageIndex = 0x10;
    public const ulong BufferUsageVertex = 0x20;
    public const ulong BufferUsageUniform = 0x40;
    public const ulong TextureUsageCopyDst = 0x02;
    public const ulong TextureUsageTextureBinding = 0x04;

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferBindingLayout
    {
        public ChainedStruct* NextInChain;
        public uint Type;
        public uint HasDynamicOffset;
        public ulong MinBindingSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SamplerBindingLayout
    {
        public ChainedStruct* NextInChain;
        public uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TextureBindingLayout
    {
        public ChainedStruct* NextInChain;
        public uint SampleType;
        public uint ViewDimension;
        public uint Multisampled;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StorageTextureBindingLayout
    {
        public ChainedStruct* NextInChain;
        public uint Access;
        public uint Format;
        public uint ViewDimension;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BindGroupLayoutEntry
    {
        public ChainedStruct* NextInChain;
        public uint Binding;
        public ulong Visibility;
        public uint BindingArraySize;
        public BufferBindingLayout Buffer;
        public SamplerBindingLayout Sampler;
        public TextureBindingLayout Texture;
        public StorageTextureBindingLayout StorageTexture;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BindGroupLayoutDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nuint EntryCount;
        public BindGroupLayoutEntry* Entries;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PipelineLayoutDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nuint BindGroupLayoutCount;
        public nint* BindGroupLayouts;
        public uint ImmediateSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BindGroupEntry
    {
        public ChainedStruct* NextInChain;
        public uint Binding;
        public nint Buffer;
        public ulong Offset;
        public ulong Size;
        public nint Sampler;
        public nint TextureView;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BindGroupDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public nint Layout;
        public nuint EntryCount;
        public BindGroupEntry* Entries;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SamplerDescriptor
    {
        public ChainedStruct* NextInChain;
        public StringView Label;
        public uint AddressModeU;
        public uint AddressModeV;
        public uint AddressModeW;
        public uint MagFilter;
        public uint MinFilter;
        public uint MipmapFilter;
        public float LodMinClamp;
        public float LodMaxClamp;
        public uint Compare;
        public ushort MaxAnisotropy;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VertexAttribute
    {
        public ChainedStruct* NextInChain;
        public uint Format;
        public ulong Offset;
        public uint ShaderLocation;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VertexBufferLayout
    {
        public ChainedStruct* NextInChain;
        public uint StepMode;
        public ulong ArrayStride;
        public nuint AttributeCount;
        public VertexAttribute* Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlendComponent
    {
        public uint Operation;
        public uint SrcFactor;
        public uint DstFactor;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BlendState
    {
        public BlendComponent Color;
        public BlendComponent Alpha;
    }

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateBindGroupLayout")]
    public static partial nint DeviceCreateBindGroupLayout(nint device, BindGroupLayoutDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreatePipelineLayout")]
    public static partial nint DeviceCreatePipelineLayout(nint device, PipelineLayoutDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateBindGroup")]
    public static partial nint DeviceCreateBindGroup(nint device, BindGroupDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuDeviceCreateSampler")]
    public static partial nint DeviceCreateSampler(nint device, SamplerDescriptor* descriptor);

    [LibraryImport(Lib, EntryPoint = "wgpuBindGroupRelease")]
    public static partial void BindGroupRelease(nint bindGroup);

    [LibraryImport(Lib, EntryPoint = "wgpuBindGroupLayoutRelease")]
    public static partial void BindGroupLayoutRelease(nint layout);

    [LibraryImport(Lib, EntryPoint = "wgpuPipelineLayoutRelease")]
    public static partial void PipelineLayoutRelease(nint layout);

    [LibraryImport(Lib, EntryPoint = "wgpuSamplerRelease")]
    public static partial void SamplerRelease(nint sampler);

    [LibraryImport(Lib, EntryPoint = "wgpuBufferDestroy")]
    public static partial void BufferDestroy(nint buffer);

    [LibraryImport(Lib, EntryPoint = "wgpuQueueWriteBuffer")]
    public static partial void QueueWriteBuffer(nint queue, nint buffer, ulong offset, void* data, nuint size);

    [LibraryImport(Lib, EntryPoint = "wgpuQueueWriteTexture")]
    public static partial void QueueWriteTexture(nint queue, TexelCopyTextureInfo* destination, void* data, nuint dataSize, TexelCopyBufferLayout* layout, Extent3D* writeSize);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderSetVertexBuffer")]
    public static partial void RenderPassEncoderSetVertexBuffer(nint pass, uint slot, nint buffer, ulong offset, ulong size);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderSetIndexBuffer")]
    public static partial void RenderPassEncoderSetIndexBuffer(nint pass, nint buffer, uint format, ulong offset, ulong size);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderSetBindGroup")]
    public static partial void RenderPassEncoderSetBindGroup(nint pass, uint index, nint group, nuint dynamicOffsetCount, uint* dynamicOffsets);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderSetScissorRect")]
    public static partial void RenderPassEncoderSetScissorRect(nint pass, uint x, uint y, uint width, uint height);

    [LibraryImport(Lib, EntryPoint = "wgpuRenderPassEncoderDrawIndexed")]
    public static partial void RenderPassEncoderDrawIndexed(nint pass, uint indexCount, uint instanceCount, uint firstIndex, int baseVertex, uint firstInstance);
}
