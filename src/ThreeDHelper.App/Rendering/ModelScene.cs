using System.Numerics;
using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using D9 = Vortice.Direct3D9;

namespace ThreeDHelper.Ui.Rendering;

/// <summary>Modello già sulla scheda video. Le posizioni bastano: le normali delle facce le calcola lo shader.</summary>
internal sealed class GpuMesh : IDisposable
{
    private const int ChunkVertices = 3_000_000; // 36 MB: sotto il limite garantito per un singolo buffer
    public readonly List<(ID3D11Buffer Buffer, ID3D11ShaderResourceView View, uint Count)> Chunks = [];

    /// <summary>ID3D11Device si può usare da più thread: il caricamento non blocca l'interfaccia.</summary>
    public GpuMesh(ID3D11Device device, Vector3[] vertices)
    {
        try
        {
            for (var i = 0; i < vertices.Length; i += ChunkVertices)
            {
                var part = new ReadOnlySpan<Vector3>(vertices, i, Math.Min(ChunkVertices, vertices.Length - i));
                var buffer = ModelScene.Structured(device, part);
                Chunks.Add((buffer, device.CreateShaderResourceView(buffer), (uint)part.Length));
            }
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        foreach (var (buffer, view, _) in Chunks) { view.Dispose(); buffer.Dispose(); }
        Chunks.Clear();
    }
}

[StructLayout(LayoutKind.Sequential)]
internal record struct OverlayVertex(Vector3 P, Vector3 N, Vector3 C, Vector2 Uv);

[StructLayout(LayoutKind.Sequential)]
internal struct Constants { public Matrix4x4 World, ViewProjection; public Vector4 Eye; }

/// <summary>Dispositivo Direct3D 11, shader e superficie condivisa con WPF. Non conosce i controlli.</summary>
internal sealed class ModelScene : IDisposable
{
    private const string Shaders = """
        #pragma pack_matrix(row_major)
        cbuffer Constants : register(b0) { float4x4 World; float4x4 ViewProjection; float4 Eye; };

        StructuredBuffer<float3> Positions : register(t0);
        struct MeshPixel { float4 Position : SV_Position; float3 World : TEXCOORD0; nointerpolation float3 Normal : NORMAL; };
        MeshPixel MeshVS(uint id : SV_VertexID)
        {
            uint first = id / 3 * 3;
            float3 a = mul(float4(Positions[first], 1), World).xyz;
            float3 b = mul(float4(Positions[first + 1], 1), World).xyz;
            float3 c = mul(float4(Positions[first + 2], 1), World).xyz;
            float3 n = cross(b - a, c - a);
            float l = dot(n, n);
            MeshPixel o;
            o.World = id == first ? a : id == first + 1 ? b : c;
            o.Normal = l > 0 ? n / sqrt(l) : float3(0, 0, 1);
            o.Position = mul(float4(o.World, 1), ViewProjection);
            return o;
        }
        static const float3 Diffuse = float3(0.36, 0.63, 0.87);
        float3 Light(float3 n, float3 v, float3 direction, float strength)
        {
            float3 l = -normalize(direction);
            return strength * (Diffuse * saturate(dot(n, l)) + 0.12 * pow(saturate(dot(n, normalize(l + v))), 20));
        }
        float4 MeshPS(MeshPixel i) : SV_Target
        {
            float3 v = normalize(Eye.xyz - i.World);
            float3 n = dot(i.Normal, v) < 0 ? -i.Normal : i.Normal; // anche le facce girate al contrario si vedono
            return float4(0.314 * Diffuse + Light(n, v, float3(-0.5, 1, -1), 0.784) + Light(n, v, float3(1, -0.6, 0.4), 0.282), 1);
        }

        struct OverlayVertex { float3 P; float3 N; float3 C; float2 Uv; };
        StructuredBuffer<OverlayVertex> Overlay : register(t0);
        Texture2D Labels : register(t1);
        SamplerState Linear : register(s0);
        struct OverlayPixel { float4 Position : SV_Position; float3 Color : COLOR; float3 Normal : NORMAL; float2 Uv : TEXCOORD0; };
        OverlayPixel OverlayVS(uint id : SV_VertexID)
        {
            OverlayVertex v = Overlay[id];
            OverlayPixel o;
            o.Position = mul(float4(v.P, 1), ViewProjection);
            o.Color = v.C; o.Normal = v.N; o.Uv = v.Uv;
            return o;
        }
        float4 OverlayPS(OverlayPixel i) : SV_Target
        {
            float3 c = i.Uv.x < 0 ? i.Color : Labels.Sample(Linear, i.Uv).rgb;
            return float4(c * (0.6 + 0.4 * saturate(dot(normalize(i.Normal), normalize(Eye.xyz)))), 1);
        }
        """;

    private readonly List<IDisposable> _own = [];
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _meshVs, _overlayVs;
    private readonly ID3D11PixelShader _meshPs, _overlayPs;
    private readonly ID3D11Buffer _constants;
    private readonly ID3D11RasterizerState _raster;
    private readonly ID3D11SamplerState _sampler;
    private readonly ID3D11Query _done;
    private readonly ID3D11ShaderResourceView _axes, _cube, _labels;
    private readonly uint _axesCount, _cubeCount;
    private readonly D9.IDirect3D9Ex? _d9;
    private readonly D9.IDirect3DDevice9Ex? _device9;

    private ID3D11Texture2D? _color, _depth, _shared, _staging;
    private ID3D11RenderTargetView? _target;
    private ID3D11DepthStencilView? _depthView;
    private D9.IDirect3DTexture9? _texture9;
    private D9.IDirect3DSurface9? _surface9;

    private ID3D11Device Device { get; }
    public ID3D11Device HoldDevice() => Device.QueryInterface<ID3D11Device>();
    /// <summary>Senza condivisione con Direct3D 9 (macchine virtuali, rendering software) l'immagine si copia dalla memoria.</summary>
    public bool Shares => _device9 is not null;
    public IntPtr Surface => _surface9?.NativePointer ?? 0;
    public int Width { get; private set; }
    public int Height { get; private set; }

    public ModelScene(OverlayVertex[] axes, OverlayVertex[] cube, (byte[] Pixels, int Width, int Height) labels)
    {
        try
        {
            IDXGIAdapter1? adapter = null;
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory4>();
            if (D9.D3D9.Direct3DCreate9Ex(out var d9).Success)
            {
                // WPF usa Direct3D 9: le due superfici devono stare sulla stessa scheda, anche nei portatili che ne hanno due.
                _d9 = Own(d9!);
                var luid = _d9.GetAdapterLuid(0);
                for (uint i = 0; factory.EnumAdapters1(i, out var candidate).Success; i++)
                {
                    var id = candidate.Description1.Luid;
                    if (id.LowPart == luid.LowPart && id.HighPart == luid.HighPart) { adapter = Own(candidate); break; }
                    candidate.Dispose();
                }
            }
            FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];
            ID3D11Device? device = null;
            if (adapter is null || D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, levels, out device).Failure)
            {
                adapter = null;
                D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Warp, DeviceCreationFlags.BgraSupport, levels, out device).CheckError();
            }
            Device = Own(device!);
            _context = Device.ImmediateContext;
            _own.Add(_context);
            if (adapter is not null)
            {
                var present = new D9.PresentParameters { Windowed = true, SwapEffect = D9.SwapEffect.Discard, BackBufferWidth = 1, BackBufferHeight = 1, BackBufferFormat = D9.Format.Unknown, DeviceWindowHandle = GetDesktopWindow() };
                // Se non riesce (per esempio in un desktop remoto) si passa alla copia dalla memoria.
                try { _device9 = Own(_d9!.CreateDeviceEx(0, D9.DeviceType.Hardware, 0, D9.CreateFlags.HardwareVertexProcessing | D9.CreateFlags.Multithreaded | D9.CreateFlags.FpuPreserve, present)); }
                catch (SharpGenException) { }
            }

            _meshVs = Own(Device.CreateVertexShader(Compile("MeshVS", "vs_5_0")));
            _meshPs = Own(Device.CreatePixelShader(Compile("MeshPS", "ps_5_0")));
            _overlayVs = Own(Device.CreateVertexShader(Compile("OverlayVS", "vs_5_0")));
            _overlayPs = Own(Device.CreatePixelShader(Compile("OverlayPS", "ps_5_0")));
            _constants = Own(Device.CreateBuffer((uint)Marshal.SizeOf<Constants>(), BindFlags.ConstantBuffer, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.None, 0));
            _raster = Own(Device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { MultisampleEnable = true, DepthClipEnable = true }));
            _sampler = Own(Device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp, 0, 1, ComparisonFunction.Never, 0, float.MaxValue)));
            _done = Own(Device.CreateQuery(QueryType.Event));
            (_axes, _axesCount) = (Overlay(axes), (uint)axes.Length);
            (_cube, _cubeCount) = (Overlay(cube), (uint)cube.Length);

            var texture = Own(Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)labels.Width, (uint)labels.Height, 1, 0,
                BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)));
            _context.UpdateSubresource(new ReadOnlySpan<byte>(labels.Pixels), texture, 0, (uint)labels.Width * 4, 0);
            _labels = Own(Device.CreateShaderResourceView(texture));
            _context.GenerateMips(_labels);
        }
        catch { Dispose(); throw; }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDesktopWindow();

    private T Own<T>(T item) where T : IDisposable { _own.Add(item); return item; }

    private static byte[] Compile(string entry, string profile) => Compiler.Compile(Shaders, entry, "viewer.hlsl", profile, ShaderFlags.OptimizationLevel3, EffectFlags.None).ToArray();

    public static ID3D11Buffer Structured<T>(ID3D11Device device, ReadOnlySpan<T> data) where T : unmanaged
    {
        var stride = (uint)Marshal.SizeOf<T>();
        return device.CreateBuffer(data, new BufferDescription(stride * (uint)data.Length, BindFlags.ShaderResource, ResourceUsage.Immutable, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, stride));
    }

    private ID3D11ShaderResourceView Overlay(OverlayVertex[] vertices) =>
        Own(Device.CreateShaderResourceView(Own(Structured<OverlayVertex>(Device, vertices))));

    public void Resize(int width, int height)
    {
        ReleaseTargets();
        (Width, Height) = (width, height);
        var (w, h) = ((uint)width, (uint)height);
        _color = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 4, 0));
        _target = Device.CreateRenderTargetView(_color);
        _depth = Device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, w, h, 1, 1, BindFlags.DepthStencil, ResourceUsage.Default, CpuAccessFlags.None, 4, 0));
        _depthView = Device.CreateDepthStencilView(_depth);
        if (_device9 is null)
        {
            _shared = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget));
            _staging = Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            return;
        }
        IntPtr handle = 0;
        _texture9 = _device9.CreateTexture(w, h, 1, D9.Usage.RenderTarget, D9.Format.A8R8G8B8, D9.Pool.Default, ref handle);
        _surface9 = _texture9.GetSurfaceLevel(0);
        _shared = Device.OpenSharedResource<ID3D11Texture2D>(handle);
    }

    public void Begin(Color4 background)
    {
        _context.OMSetRenderTargets(_target!, _depthView);
        _context.ClearRenderTargetView(_target!, background);
        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 1, 0);
        _context.RSSetState(_raster);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetConstantBuffer(0, _constants);
        _context.PSSetConstantBuffer(0, _constants);
    }

    public void DrawMesh(GpuMesh mesh, in Constants constants)
    {
        _context.RSSetViewport(0, 0, Width, Height, 0, 1);
        _context.UpdateSubresource(in constants, _constants);
        _context.VSSetShader(_meshVs);
        _context.PSSetShader(_meshPs);
        foreach (var (_, view, count) in mesh.Chunks)
        {
            _context.VSSetShaderResource(0, view);
            _context.Draw(count, 0);
        }
    }

    /// <summary>Disegna assi o cubo in un angolo, sopra il modello.</summary>
    public void DrawOverlay(bool cube, float x, float y, float size, in Constants constants)
    {
        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 1, 0);
        _context.RSSetViewport(x, y, size, size, 0, 1);
        _context.UpdateSubresource(in constants, _constants);
        _context.VSSetShader(_overlayVs);
        _context.PSSetShader(_overlayPs);
        _context.VSSetShaderResource(0, cube ? _cube : _axes);
        _context.PSSetShaderResource(1, _labels);
        _context.PSSetSampler(0, _sampler);
        _context.Draw(cube ? _cubeCount : _axesCount, 0);
    }

    /// <summary>Attende la scheda video: WPF non deve mostrare un fotogramma a metà.</summary>
    public void End()
    {
        _context.ResolveSubresource(_shared!, 0, _color!, 0, Format.B8G8R8A8_UNorm);
        _context.End(_done);
        _context.Flush();
        var spin = new SpinWait();
        while (!_context.IsDataAvailable(_done))
        {
            Device.DeviceRemovedReason.CheckError();
            spin.SpinOnce(-1);
        }
    }

    public void Read(Action<IntPtr, int> use)
    {
        _context.CopyResource(_staging!, _shared!);
        var map = _context.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try { use(map.DataPointer, (int)map.RowPitch); }
        finally { _context.Unmap(_staging!, 0); }
    }

    private void ReleaseTargets()
    {
        _context?.OMSetRenderTargets((ID3D11RenderTargetView?)null!, null);
        foreach (var item in new IDisposable?[] { _target, _depthView, _color, _depth, _shared, _staging, _surface9, _texture9 }) item?.Dispose();
        (_target, _depthView, _color, _depth, _shared, _staging, _surface9, _texture9) = (null, null, null, null, null, null, null, null);
    }

    public void Dispose()
    {
        ReleaseTargets();
        for (var i = _own.Count - 1; i >= 0; i--) _own[i].Dispose();
        _own.Clear();
    }
}
