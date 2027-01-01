using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpGen.Runtime;
using ThreeDHelper.Ui.Rendering;
using Vortice.Mathematics;
using Mesh = ThreeDHelper.Core.Geometry.Mesh;

namespace ThreeDHelper.Ui.Views;

/// <summary>Vista 3D: destro ruota, centrale o Maiusc+destro sposta, rotella ingrandisce, clic sul cubo cambia vista.</summary>
public partial class ModelViewer : UserControl
{
    public static readonly DependencyProperty MeshProperty = DependencyProperty.Register(nameof(Mesh), typeof(Mesh), typeof(ModelViewer),
        new PropertyMetadata(null, (d, e) => ((ModelViewer)d).Show((Mesh?)e.NewValue)));

    public static readonly DependencyProperty MatrixProperty = DependencyProperty.Register(nameof(Matrix), typeof(Matrix4x4), typeof(ModelViewer),
        new PropertyMetadata(Matrix4x4.Identity, (d, _) => ((ModelViewer)d).Frame(null)));

    private const float FieldOfView = MathF.PI / 4;
    /// <summary>Lato di cubo e assi: più piccoli in un visore basso, assenti solo dove coprirebbero il modello.</summary>
    private double MarkSize => ActualHeight >= 200 ? 110 : ActualHeight >= 110 ? 72 : 0;
    private static readonly Vector3 Isometric = new(-1, 1, -0.8f);

    private readonly TextBlock[] _axisNames;
    private readonly Color4 _background;
    private ModelScene? _scene;
    private D3DImage? _surface;
    private WriteableBitmap? _bitmap;
    private GpuMesh? _model;
    private bool _dirty = true, _resize = true, _hooked;
    private int _failures;
    private Vector3 _target;
    private float _yaw, _pitch, _distance = 100;
    private System.Windows.Point _last;

    public ModelViewer()
    {
        InitializeComponent();
        _axisNames = [.. AxisNames.Children.Cast<TextBlock>()];
        var color = (System.Windows.Media.Color)FindResource("PreviewColor");
        _background = new(color.R / 255f, color.G / 255f, color.B / 255f, 1);
        SizeChanged += (_, _) => _resize = _dirty = true;
        Loaded += (_, _) => Hook(true);
        Unloaded += (_, _) => Hook(false);
        Dispatcher.ShutdownStarted += (_, _) => { Hook(false); Release(); };
    }

    public Mesh? Mesh { get => (Mesh?)GetValue(MeshProperty); set => SetValue(MeshProperty, value); }
    public Matrix4x4 Matrix { get => (Matrix4x4)GetValue(MatrixProperty); set => SetValue(MatrixProperty, value); }

    private void Hook(bool on)
    {
        if (on == _hooked) return;
        _hooked = on;
        if (on) { _dirty = true; CompositionTarget.Rendering += OnRendering; }
        else CompositionTarget.Rendering -= OnRendering;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { base.OnDpiChanged(oldDpi, newDpi); _resize = _dirty = true; }

    private async void Show(Mesh? mesh)
    {
        _model?.Dispose();
        _model = null;
        _dirty = true;
        if (mesh is null) return;
        try
        {
            var scene = Scene();
            using var device = scene.HoldDevice(); // resta valido anche se nel frattempo la vista viene ricreata
            var model = await Task.Run(() => new GpuMesh(device, mesh.Vertices));
            // Nel frattempo può essere stato scelto un altro modello o ricreato il dispositivo.
            if (!ReferenceEquals(mesh, Mesh) || !ReferenceEquals(scene, _scene)) { model.Dispose(); return; }
            _model?.Dispose();
            _model = model;
            Frame(Isometric);
        }
        catch (Exception e) when (e is SharpGenException or OutOfMemoryException) { Fail(e); }
    }

    private ModelScene Scene()
    {
        if (_scene is not null) return _scene;
        _scene = new ModelScene(OrientationMarks.Axes(), OrientationMarks.Cube(), OrientationMarks.Labels());
        _resize = true;
        return _scene;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_dirty || ActualWidth < 1 || ActualHeight < 1) return;
        try
        {
            var scene = Scene();
            if (_resize) Resize(scene);
            if (_surface is { IsFrontBufferAvailable: false }) return; // schermo bloccato: si ridisegna al ritorno
            _dirty = false;
            Render(scene);
            _failures = 0;
        }
        catch (SharpGenException x) { Fail(x); }
    }

    /// <summary>Scheda video riavviata o driver aggiornato: si ricrea tutto, ma senza insistere all'infinito.</summary>
    private void Fail(Exception e)
    {
        Release();
        _dirty = _resize = true;
        if (++_failures < 3) { Show(Mesh); return; }
        Hook(false);
        Problem.Text = "Vista 3D non disponibile: " + e.Message;
        Problem.Visibility = Visibility.Visible;
    }

    private void Resize(ModelScene scene)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var (w, h) = (Math.Max(1, (int)Math.Round(ActualWidth * dpi.DpiScaleX)), Math.Max(1, (int)Math.Round(ActualHeight * dpi.DpiScaleY)));
        if (_surface is not null) SetSurface(0);
        scene.Resize(w, h);
        if (scene.Shares)
        {
            if (_surface is null)
            {
                _surface = new D3DImage();
                _surface.IsFrontBufferAvailableChanged += (_, _) =>
                {
                    if (_surface is not { IsFrontBufferAvailable: true } || _scene is null) return;
                    SetSurface(_scene.Surface);
                    _dirty = true;
                };
            }
            SetSurface(scene.Surface);
            Picture.Source = _surface;
        }
        else Picture.Source = _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
        _resize = false;
    }

    private void SetSurface(IntPtr surface)
    {
        _surface!.Lock();
        _surface.SetBackBuffer(D3DResourceType.IDirect3DSurface9, surface, true);
        _surface.Unlock();
    }

    private void Render(ModelScene scene)
    {
        _surface?.Lock();
        try
        {
            var direction = Direction;
            scene.Begin(_background);
            if (_model is not null && Mesh is { } mesh)
            {
                var (center, radius) = Sphere(mesh);
                var eye = _target - direction * _distance;
                var away = Vector3.Distance(eye, center);
                var near = Math.Max(radius * 0.002f, away - radius * 1.5f);
                var projection = Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)scene.Width / scene.Height, near, Math.Max(near * 2, away + radius * 1.5f));
                scene.DrawMesh(_model, new Constants { World = Matrix, ViewProjection = Matrix4x4.CreateLookAt(eye, _target, Vector3.UnitZ) * projection, Eye = new(eye, 1) });
            }
            var size = MarkSize;
            if (size > 0)
            {
                var scale = scene.Width / (float)ActualWidth;
                var constants = new Constants { World = Matrix4x4.Identity, ViewProjection = Corner(), Eye = new(-direction, 0) };
                scene.DrawOverlay(false, 0, scene.Height - (float)size * scale, (float)size * scale, constants);
                scene.DrawOverlay(true, scene.Width - (float)size * scale, scene.Height - (float)size * scale, (float)size * scale, constants);
            }
            PlaceNames(size);
            scene.End();
            var area = new Int32Rect(0, 0, scene.Width, scene.Height);
            if (_surface is not null) _surface.AddDirtyRect(area);
            else scene.Read((data, pitch) => _bitmap!.WritePixels(area, data, pitch * scene.Height, pitch));
        }
        finally { _surface?.Unlock(); }
    }

    private Vector3 Direction => new(MathF.Cos(_pitch) * MathF.Cos(_yaw), MathF.Cos(_pitch) * MathF.Sin(_yaw), MathF.Sin(_pitch));

    private Matrix4x4 Corner() => Matrix4x4.CreateLookAt(-Direction * 5, Vector3.Zero, Vector3.UnitZ) * Matrix4x4.CreateOrthographic(2, 2, 0.1f, 10);

    private void PlaceNames(double size)
    {
        var view = Corner();
        for (var i = 0; i < 3; i++)
        {
            var name = _axisNames[i];
            name.Visibility = size > 0 ? Visibility.Visible : Visibility.Collapsed;
            var p = Vector3.Transform((i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ) * 0.84f, view);
            Canvas.SetLeft(name, (p.X + 1) / 2 * size - 4);
            Canvas.SetTop(name, ActualHeight - size + (1 - p.Y) / 2 * size - 8);
        }
    }

    private (Vector3 Center, float Radius) Sphere(Mesh mesh)
    {
        var scale = Vector3.TransformNormal(Vector3.UnitX, Matrix).Length();
        return (Vector3.Transform(mesh.Bounds.Center, Matrix), Math.Max(0.01f, mesh.Bounds.Size.Length() * scale / 2));
    }

    private void OnView(object sender, RoutedEventArgs e)
    {
        var d = System.Windows.Media.Media3D.Vector3D.Parse((string)((Button)sender).Tag);
        Frame(new Vector3((float)d.X, (float)d.Y, (float)d.Z));
    }

    /// <summary>Inquadra il modello intero, dalla direzione indicata o da quella attuale.</summary>
    private void Frame(Vector3? direction)
    {
        if (direction is { } d)
        {
            d = Vector3.Normalize(d);
            (_yaw, _pitch) = (MathF.Atan2(d.Y, d.X), Math.Clamp(MathF.Asin(d.Z), -1.5698f, 1.5698f));
        }
        if (Mesh is { } mesh) { (_target, var radius) = Sphere(mesh); _distance = radius * 3.2f; }
        _dirty = true;
    }

    private void Orbit(double dx, double dy)
    {
        _yaw = MathF.IEEERemainder(_yaw - (float)dx * 0.008f, MathF.Tau);
        _pitch = Math.Clamp(_pitch - (float)dy * 0.008f, -1.5698f, 1.5698f);
        _dirty = true;
    }

    private void Pan(double dx, double dy)
    {
        var right = Vector3.Normalize(Vector3.Cross(Direction, Vector3.UnitZ));
        var up = Vector3.Cross(right, Direction);
        var unit = 2 * _distance * MathF.Tan(FieldOfView / 2) / (float)ActualHeight;
        _target += (up * (float)dy - right * (float)dx) * unit;
        _dirty = true;
    }

    private void Zoom(double steps)
    {
        var radius = Mesh is { } mesh ? Sphere(mesh).Radius : 100;
        _distance = Math.Clamp(_distance * MathF.Pow(0.85f, (float)steps), radius * 0.02f, radius * 50);
        _dirty = true;
    }

    /// <summary>Se il punto cade su una faccia del cubo, guarda il modello da quella parte.</summary>
    private bool ClickCube(System.Windows.Point p)
    {
        var size = MarkSize;
        var (x, y) = (p.X - (ActualWidth - size), p.Y - (ActualHeight - size));
        if (size == 0 || x < 0 || y < 0 || !Matrix4x4.Invert(Corner(), out var back)) return false;
        var start = Vector3.Transform(new Vector3((float)(x / size * 2 - 1), (float)(1 - y / size * 2), 0), back);
        if (OrientationMarks.Hit(start, Direction) is not { } normal) return false;
        Frame(normal.Z == 0 ? -normal : new Vector3(0, 0.001f, -normal.Z));
        return true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _last = e.GetPosition(this);
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle) { CaptureMouse(); e.Handled = true; }
        else if (e.ChangedButton == MouseButton.Left) e.Handled = ClickCube(_last);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured) return;
        var p = e.GetPosition(this);
        if (e.MiddleButton == MouseButtonState.Pressed || Keyboard.Modifiers == ModifierKeys.Shift) Pan(p.X - _last.X, p.Y - _last.Y);
        else if (e.RightButton == MouseButtonState.Pressed) Orbit(p.X - _last.X, p.Y - _last.Y);
        _last = p;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.RightButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released) ReleaseMouseCapture();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e) { base.OnMouseWheel(e); Zoom(e.Delta / 120.0); e.Handled = true; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: Orbit(-20, 0); break;
            case Key.Right: Orbit(20, 0); break;
            case Key.Up: Orbit(0, -20); break;
            case Key.Down: Orbit(0, 20); break;
            case Key.Add or Key.OemPlus: Zoom(1); break;
            case Key.Subtract or Key.OemMinus: Zoom(-1); break;
            case Key.Home: Frame(Isometric); break;
            default: e.Handled = false; break;
        }
    }

    private void Release()
    {
        if (_surface is not null) SetSurface(0);
        (_surface, _bitmap, Picture.Source) = (null, null, null);
        _model?.Dispose();
        _scene?.Dispose();
        (_model, _scene) = (null, null);
    }
}
