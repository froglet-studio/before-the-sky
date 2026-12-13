using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using static Koto.Gpu.Native;

namespace Koto.Gpu;

/// <summary>Why the GPU could not be opened: no wgpu-native library, or no adapter on this machine.</summary>
/// <param name="message">What happened.</param>
public sealed class GpuUnavailableException(string message) : Exception(message);

/// <summary>
/// A WebGPU instance, adapter, device and queue on wgpu-native. Opened headless (no window) for tools and bars, or
/// for a window's surface (see <see cref="Surface"/>). Errors the device reports are collected in <see cref="Errors"/>.
/// </summary>
public sealed unsafe class GpuDevice : IDisposable
{
    private static readonly List<string> AllErrors = [];

    private GpuDevice(nint instance, nint adapter, nint device, nint queue, string adapterName, string backend)
    {
        Instance = instance;
        Adapter = adapter;
        Device = device;
        Queue = queue;
        AdapterName = adapterName;
        Backend = backend;
    }

    internal nint Instance { get; }

    internal nint Adapter { get; }

    internal nint Device { get; }

    internal nint Queue { get; }

    /// <summary>The adapter's name, as the driver gives it.</summary>
    public string AdapterName { get; }

    /// <summary>The backend wgpu chose: Vulkan, D3D12, Metal...</summary>
    public string Backend { get; }

    /// <summary>Validation and other errors the device has reported so far (any device in this process).</summary>
    public static IReadOnlyList<string> Errors
    {
        get
        {
            lock (AllErrors)
            {
                return [.. AllErrors];
            }
        }
    }

    /// <summary>Whether the wgpu-native library can be loaded from here.</summary>
    public static bool LibraryPresent => NativeLibrary.TryLoad("wgpu_native", typeof(GpuDevice).Assembly, null, out _);

    /// <summary>Open the GPU without a window.</summary>
    /// <param name="fallbackAdapter">Ask for the software adapter (for machines without a GPU).</param>
    public static GpuDevice OpenHeadless(bool fallbackAdapter = false) => Open(0, fallbackAdapter);

    internal static GpuDevice Open(nint compatibleSurface, bool fallbackAdapter = false, nint existingInstance = 0)
    {
        if (!LibraryPresent)
        {
            throw new GpuUnavailableException($"wgpu-native {WgpuVersion} not found: run engine/tools/fetch-wgpu.ps1");
        }

        nint instance = existingInstance != 0 ? existingInstance : CreateInstance(null);
        if (instance == 0)
        {
            throw new GpuUnavailableException("wgpuCreateInstance failed");
        }

        var opts = new RequestAdapterOptions { ForceFallbackAdapter = fallbackAdapter ? 1u : 0u, CompatibleSurface = compatibleSurface };
        var got = new Pending();
        InstanceRequestAdapter(instance, &opts, new CallbackInfo
        {
            Mode = CallbackModeAllowProcessEvents,
            Callback = (nint)(delegate* unmanaged[Cdecl]<uint, nint, StringView, void*, void*, void>)&OnAdapter,
            Userdata1 = (void*)got.Pin,
        });
        Wait(instance, got);
        got.Free();
        if (got.Status != RequestAdapterSuccess || got.Handle == 0)
        {
            throw new GpuUnavailableException($"no GPU adapter: {got.Message}");
        }

        nint adapter = got.Handle;
        AdapterInfo info = default;
        string name = "", backend = "";
        if (AdapterGetInfo(adapter, &info) == 1)
        {
            name = info.Device.ToString();
            backend = info.BackendType switch
            {
                3 => "D3D11",
                4 => "D3D12",
                5 => "Metal",
                6 => "Vulkan",
                7 => "OpenGL",
                8 => "OpenGLES",
                _ => $"backend {info.BackendType}",
            };
            AdapterInfoFreeMembers(info);
        }

        var dev = new Pending();
        var desc = new DeviceDescriptor
        {
            Label = StringView.Null,
            DefaultQueue = new QueueDescriptor { Label = StringView.Null },
            UncapturedErrorCallbackInfo = new UncapturedErrorCallbackInfo
            {
                Callback = (nint)(delegate* unmanaged[Cdecl]<nint*, uint, StringView, void*, void*, void>)&OnError,
            },
        };
        AdapterRequestDevice(adapter, &desc, new CallbackInfo
        {
            Mode = CallbackModeAllowProcessEvents,
            Callback = (nint)(delegate* unmanaged[Cdecl]<uint, nint, StringView, void*, void*, void>)&OnDevice,
            Userdata1 = (void*)dev.Pin,
        });
        Wait(instance, dev);
        dev.Free();
        if (dev.Status != RequestDeviceSuccess || dev.Handle == 0)
        {
            throw new GpuUnavailableException($"no GPU device: {dev.Message}");
        }

        return new GpuDevice(instance, adapter, dev.Handle, DeviceGetQueue(dev.Handle), name, backend);
    }

    /// <summary>Make a render pipeline from WGSL: a full-screen-less draw with no vertex buffers and one colour target.</summary>
    /// <param name="wgsl">The shader: entry points <c>vs</c> and <c>fs</c>.</param>
    /// <param name="format">The target's texture format (a <see cref="Native"/> TextureFormat value).</param>
    internal nint CreatePipeline(string wgsl, uint format)
    {
        nint module;
        byte[] code = Encoding.UTF8.GetBytes(wgsl);
        fixed (byte* c = code)
        {
            var src = new ShaderSourceWgsl
            {
                Chain = new ChainedStruct { SType = STypeShaderSourceWgsl },
                Code = new StringView { Data = c, Length = (nuint)code.Length },
            };
            var md = new ShaderModuleDescriptor { NextInChain = &src.Chain, Label = StringView.Null };
            module = DeviceCreateShaderModule(Device, &md);
        }

        byte* vs = stackalloc byte[] { (byte)'v', (byte)'s' };
        byte* fs = stackalloc byte[] { (byte)'f', (byte)'s' };
        var target = new ColorTargetState { Format = format, WriteMask = ColorWriteMaskAll };
        var frag = new FragmentState
        {
            Module = module,
            EntryPoint = new StringView { Data = fs, Length = 2 },
            TargetCount = 1,
            Targets = &target,
        };
        var pd = new RenderPipelineDescriptor
        {
            Label = StringView.Null,
            Vertex = new VertexState { Module = module, EntryPoint = new StringView { Data = vs, Length = 2 } },
            Primitive = new PrimitiveState { Topology = TopologyTriangleList, FrontFace = FrontFaceCcw, CullMode = CullModeNone },
            Multisample = new MultisampleState { Count = 1, Mask = uint.MaxValue },
            Fragment = &frag,
        };
        nint pipeline = DeviceCreateRenderPipeline(Device, &pd);
        ShaderModuleRelease(module);
        return pipeline;
    }

    /// <summary>Record a pass that clears a view and draws three vertices with a pipeline.</summary>
    internal void DrawTriangle(nint encoder, nint view, nint pipeline, (double R, double G, double B) clear)
    {
        var att = new RenderPassColorAttachment
        {
            View = view,
            DepthSlice = DepthSliceUndefined,
            LoadOp = LoadOpClear,
            StoreOp = StoreOpStore,
            ClearValue = new Color { R = clear.R, G = clear.G, B = clear.B, A = 1 },
        };
        var rp = new RenderPassDescriptor { Label = StringView.Null, ColorAttachmentCount = 1, ColorAttachments = &att };
        nint pass = CommandEncoderBeginRenderPass(encoder, &rp);
        RenderPassEncoderSetPipeline(pass, pipeline);
        RenderPassEncoderDraw(pass, 3, 1, 0, 0);
        RenderPassEncoderEnd(pass);
        RenderPassEncoderRelease(pass);
    }

    internal void Submit(nint encoder)
    {
        nint cmd = CommandEncoderFinish(encoder, null);
        QueueSubmit(Queue, 1, &cmd);
        CommandBufferRelease(cmd);
        CommandEncoderRelease(encoder);
    }

    /// <summary>Read a mapped buffer back to memory, waiting for the GPU.</summary>
    internal byte[] ReadBuffer(nint buffer, int size)
    {
        var got = new Pending();
        BufferMapAsync(buffer, MapModeRead, 0, (nuint)size, new CallbackInfo
        {
            Mode = CallbackModeAllowProcessEvents,
            Callback = (nint)(delegate* unmanaged[Cdecl]<uint, StringView, void*, void*, void>)&OnMap,
            Userdata1 = (void*)got.Pin,
        });
        for (int i = 0; i < 10000 && !got.Done; i++)
        {
            DevicePoll(Device, 1, null);
            InstanceProcessEvents(Instance);
        }

        got.Free();
        if (got.Status != MapAsyncSuccess)
        {
            throw new InvalidOperationException($"buffer map failed: {got.Message}");
        }

        var bytes = new byte[size];
        new ReadOnlySpan<byte>(BufferGetConstMappedRange(buffer, 0, (nuint)size), size).CopyTo(bytes);
        BufferUnmap(buffer);
        return bytes;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        QueueRelease(Queue);
        DeviceRelease(Device);
        AdapterRelease(Adapter);
        InstanceRelease(Instance);
    }

    private static void Wait(nint instance, Pending p)
    {
        for (int i = 0; i < 100000 && !p.Done; i++)
        {
            InstanceProcessEvents(instance);
            if (!p.Done)
            {
                Thread.Yield();
            }
        }
    }

    private sealed class Pending
    {
        public bool Done;
        public uint Status;
        public nint Handle;
        public string? Message;
        private GCHandle self;

        /// <summary>A handle the native callback passes back; freed when the callback lands.</summary>
        public nint Pin
        {
            get
            {
                self = GCHandle.Alloc(this);
                return GCHandle.ToIntPtr(self);
            }
        }

        public void Free()
        {
            if (self.IsAllocated)
            {
                self.Free();
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAdapter(uint status, nint adapter, StringView message, void* u1, void* u2) => Done(u1, status, adapter, message);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDevice(uint status, nint device, StringView message, void* u1, void* u2) => Done(u1, status, device, message);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnMap(uint status, StringView message, void* u1, void* u2) => Done(u1, status, 0, message);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnError(nint* device, uint type, StringView message, void* u1, void* u2)
    {
        lock (AllErrors)
        {
            AllErrors.Add($"error {type}: {message}");
        }
    }

    private static void Done(void* slot, uint status, nint handle, StringView message)
    {
        var p = (Pending)GCHandle.FromIntPtr((nint)slot).Target!;
        p.Status = status;
        p.Handle = handle;
        p.Message = message.ToString();
        p.Done = true;
    }
}
