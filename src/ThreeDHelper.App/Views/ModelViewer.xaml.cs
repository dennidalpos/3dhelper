using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using HelixToolkit;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using Mesh = ThreeDHelper.Core.Geometry.Mesh;
using MeshGeometry3D = HelixToolkit.SharpDX.MeshGeometry3D;

namespace ThreeDHelper.Ui.Views;

public partial class ModelViewer : UserControl
{
    public static readonly DependencyProperty MeshProperty = DependencyProperty.Register(nameof(Mesh), typeof(Mesh), typeof(ModelViewer),
        new PropertyMetadata(null, (d, e) => ((ModelViewer)d).Show((Mesh?)e.NewValue)));

    public static readonly DependencyProperty MatrixProperty = DependencyProperty.Register(nameof(Matrix), typeof(Matrix4x4), typeof(ModelViewer),
        new PropertyMetadata(Matrix4x4.Identity, (d, e) => ((ModelViewer)d).Apply((Matrix4x4)e.NewValue)));

    public ModelViewer()
    {
        InitializeComponent();
        // In poco spazio assi e cubo coprirebbero il modello e i pulsanti delle viste.
        SizeChanged += (_, e) => Viewport.ShowCoordinateSystem = Viewport.ShowViewCube = e.NewSize.Height >= 200;
        var effects = new DefaultEffectsManager();
        Viewport.EffectsManager = effects;
        // Chi lo crea deve rilasciarlo: altrimenti, chiudendo la finestra da un'altra scheda, il processo resta attivo.
        Dispatcher.ShutdownStarted += (_, _) => effects.Dispose();
        Model.Material = new PhongMaterial
        {
            DiffuseColor = new Color4(0.36f, 0.63f, 0.87f, 1),
            AmbientColor = new Color4(0.36f, 0.63f, 0.87f, 1),
            SpecularColor = new Color4(0.12f, 0.12f, 0.12f, 1),
            SpecularShininess = 20,
        };
    }

    public Mesh? Mesh
    {
        get => (Mesh?)GetValue(MeshProperty);
        set => SetValue(MeshProperty, value);
    }

    public Matrix4x4 Matrix
    {
        get => (Matrix4x4)GetValue(MatrixProperty);
        set => SetValue(MatrixProperty, value);
    }

    private async void Show(Mesh? mesh)
    {
        Model.Geometry = null;
        if (mesh is null) return;
        var geometry = await Task.Run(() => Build(mesh));
        if (!ReferenceEquals(mesh, Mesh)) return; // nel frattempo è stato scelto un altro modello
        Model.Geometry = geometry;
        Frame(new Vector3D(-1, 1, -0.8));
    }

    private static MeshGeometry3D Build(Mesh mesh)
    {
        var v = mesh.Vertices;
        var normals = new Vector3[v.Length];
        var indices = new int[v.Length];
        for (var i = 0; i < v.Length; i += 3)
        {
            var n = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]);
            n = n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.UnitZ;
            for (var k = 0; k < 3; k++) (normals[i + k], indices[i + k]) = (n, i + k);
        }
        return new MeshGeometry3D { Positions = new Vector3Collection(v), Normals = new Vector3Collection(normals), Indices = new IntCollection(indices) };
    }

    /// <summary>Inquadra il modello così come appare dopo le modifiche, dalla direzione indicata.</summary>
    private void Frame(Vector3D direction)
    {
        if (Mesh is not { } mesh) return;
        var center = Vector3.Transform(mesh.Bounds.Center, Matrix);
        var scale = Vector3.TransformNormal(Vector3.UnitX, Matrix).Length();
        var radius = Math.Max(0.01, mesh.Bounds.Size.Length() * scale / 2);
        direction.Normalize();
        direction *= radius * 3.2;
        Camera.NearPlaneDistance = radius / 100;
        Camera.FarPlaneDistance = radius * 200;
        Camera.LookDirection = direction;
        Camera.UpDirection = new Vector3D(0, 0, 1);
        Camera.Position = new Point3D(center.X, center.Y, center.Z) - direction;
    }

    private void OnView(object sender, RoutedEventArgs e) => Frame(Vector3D.Parse((string)((Button)sender).Tag));

    private void Apply(Matrix4x4 m)
    {
        Model.Transform = new MatrixTransform3D(new Matrix3D(
            m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44));
        // Scala e rotazione avvengono rispetto all'origine: il modello può spostarsi molto, la camera lo segue.
        Frame(Camera.LookDirection);
    }
}