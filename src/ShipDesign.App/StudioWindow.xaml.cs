using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;
using ShipDesign.App.Rendering;
using ShipDesign.Core.Procedural;
using ShipDesign.Core.Rendering;
using Vector3 = System.Numerics.Vector3;

namespace ShipDesign.App
{
    /// <summary>
    /// A separate, higher-fidelity view of the current ship. It deliberately shares nothing with
    /// the main viewport's pipeline: it builds its own geometry from the voxel grid so it can bake
    /// ambient occlusion, and it lights and composites the scene itself.
    /// </summary>
    public partial class StudioWindow : Window
    {
        private readonly DispatcherTimer _spinTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
        private double _angle;
        private double _radius = 30;
        private double _height = 12;
        private Point3D _target;

        private readonly ShipParameters _parameters;
        private readonly string _designation;

        // Everything the path tracer needs, kept from the build so pressing the button does not
        // have to grow the ship a second time.
        private VoxelScene? _scene;
        private VoxelTint? _tint;

        private CancellationTokenSource? _trace;
        private WriteableBitmap? _traced;

        // Set while a converged pass is waiting on the dispatcher. The tracer finishes a pass every
        // fraction of a second and the UI thread cannot always keep up; without this the queue grows
        // without bound and the window stops answering the mouse.
        private bool _framePending;

        public StudioWindow(ShipParameters parameters, string designation)
        {
            InitializeComponent();

            _parameters = parameters;
            _designation = designation;

            DataContext = new { Designation = designation };
            Render(parameters);

            // Wired here rather than in XAML: setting IsChecked in markup raises Checked while the
            // XAML is still being parsed, before the viewport fields further down the file have
            // been assigned, and the handler would run against nulls.
            GlowToggle.Checked += OnGlowToggled;
            GlowToggle.Unchecked += OnGlowToggled;
            SpinToggle.Checked += OnSpinToggled;
            SpinToggle.Unchecked += OnSpinToggled;

            // The glow passes have their own cameras, and nothing keeps them aligned by themselves.
            // Mirroring on every composition frame rather than only when the spin timer fires is
            // what makes the halo hold its place when the view is dragged by hand -- otherwise the
            // lit scene turns and the halo stays where it was.
            CompositionTarget.Rendering += OnFrame;
            Closed += (_, _) => CompositionTarget.Rendering -= OnFrame;

            // A traced frame belongs to one fixed viewpoint. Any movement invalidates every sample
            // already accumulated, so the trace is dropped the moment the view is touched rather
            // than left running to finish an image of somewhere the camera no longer is.
            MainViewport.PreviewMouseDown += (_, _) => AbandonTraceOnMove();
            MainViewport.PreviewMouseWheel += (_, _) => AbandonTraceOnMove();
            MainViewport.PreviewKeyDown += (_, _) => AbandonTraceOnMove();
            SizeChanged += (_, _) => AbandonTraceOnMove();

            // The tracer holds no dispatcher resources, but it does hold several threads busy; a
            // closed window that is still rendering would keep the process alive doing nothing
            // anyone can see.
            Closed += (_, _) => _trace?.Cancel();

            _spinTimer.Tick += (_, _) => Step();
            _spinTimer.Start();
        }

        private void OnFrame(object? sender, EventArgs e) => MirrorCamera();

        /// <summary>
        /// Builds the scene on a worker thread. The studio pays for ambient occlusion and a traced
        /// shadow on every face on top of the grow itself, so on a large ship this is the slowest
        /// thing in the application -- doing it on the dispatcher would leave a window that has
        /// opened but painted nothing, which is indistinguishable from a hang.
        /// </summary>
        private async void Render(ShipParameters parameters)
        {
            StatusLine.Text = "Génération du rendu studio…";

            var snapshot = parameters.Clone();
            var (grid, result, scene, tint) = await Task.Run(() =>
            {
                var g = ProceduralShipBuilder.BuildVoxels(snapshot);
                return (g,
                    StudioMeshBuilder.Build(g, VoxelShipGrower.VoxelSize, snapshot),
                    new VoxelScene(g, VoxelShipGrower.VoxelSize),
                    VoxelTint.For(g));
            });

            _scene = scene;
            _tint = tint;

            var centre = new Point3D(
                result.Bounds.X + result.Bounds.SizeX / 2,
                result.Bounds.Y + result.Bounds.SizeY / 2,
                result.Bounds.Z + result.Bounds.SizeZ / 2);

            var extent = Math.Max(result.Bounds.SizeX, Math.Max(result.Bounds.SizeY, result.Bounds.SizeZ));
            _target = centre;
            _radius = extent * 1.9;
            _height = extent * 0.42;

            var lit = new Model3DGroup();
            lit.Children.Add(result.Solid);
            AddStudioLights(lit, centre, extent);
            MainViewport.Children.Clear();
            MainViewport.Children.Add(new ModelVisual3D { Content = lit });

            // The glow passes get the emissive geometry only, with no lights at all: an emissive
            // material is self-lit, so what lands in these viewports is the lamps and nothing else,
            // which is exactly the bright-pass a bloom needs.
            SetGlowContent(GlowViewport, result.Emissive);
            SetGlowContent(GlowCoreViewport, result.Emissive);

            var triangles = CountTriangles(result.Solid) + CountTriangles(result.Emissive);
            StatusLine.Text = $"{grid.Voxels.Count:N0} voxels — {triangles:N0} triangles — occlusion ambiante et ombres portées cuites, halo composité";

            SyncCamera();
        }

        private static void SetGlowContent(HelixToolkit.Wpf.HelixViewport3D viewport, Model3DGroup emissive)
        {
            viewport.Children.Clear();
            if (emissive.Children.Count > 0)
                viewport.Children.Add(new ModelVisual3D { Content = emissive });
        }

        /// <summary>
        /// A three-point rig: a warm key from the upper front-left, a cool fill opposite it to keep
        /// the shadow side readable, and a rim from behind to separate the hull from the backdrop.
        /// The ambient term is deliberately low -- ambient light is what washes baked occlusion out.
        /// </summary>
        private static void AddStudioLights(Model3DGroup group, Point3D centre, double extent)
        {
            group.Children.Add(new AmbientLight(Color.FromRgb(26, 32, 42)));

            group.Children.Add(new DirectionalLight(
                Color.FromRgb(255, 244, 224), new Vector3D(-0.55, -0.72, -0.42)));

            group.Children.Add(new DirectionalLight(
                Color.FromRgb(74, 104, 140), new Vector3D(0.68, -0.24, 0.55)));

            group.Children.Add(new DirectionalLight(
                Color.FromRgb(96, 140, 170), new Vector3D(0.12, 0.55, 0.82)));

            _ = centre;
            _ = extent;
        }

        private static int CountTriangles(Model3DGroup group)
        {
            var count = 0;
            foreach (var child in group.Children)
            {
                switch (child)
                {
                    case GeometryModel3D { Geometry: MeshGeometry3D mesh }:
                        count += mesh.TriangleIndices.Count / 3;
                        break;
                    case Model3DGroup nested:
                        count += CountTriangles(nested);
                        break;
                }
            }
            return count;
        }

        /// <summary>
        /// One tick of the spin.
        ///
        /// The orbit is read back off the camera before it is advanced, rather than accumulated in
        /// <see cref="_angle"/> alone. The camera moves from two places -- this timer and the user's
        /// own dragging -- and a position recomputed from private state would throw the drag away
        /// thirty times a second, so the view would spring back to the orbit under the hand holding
        /// it. Reading first means a drag simply moves where the next tick carries on from.
        /// </summary>
        private void Step()
        {
            if (MainViewport.Camera is PerspectiveCamera camera)
            {
                var offset = camera.Position - _target;
                var radius = Math.Sqrt(offset.X * offset.X + offset.Z * offset.Z);

                // Ignored at the pole: the angle is undefined directly above the ship, and taking it
                // anyway would fling the camera to whatever Atan2 makes of two near-zero numbers.
                if (radius > 0.01)
                {
                    _radius = radius;
                    _height = offset.Y;
                    _angle = Math.Atan2(offset.Z, offset.X);
                }
            }

            _angle += 0.005;
            SyncCamera();
        }

        /// <summary>Places the main camera on its orbit. Only the main one: the glow passes are
        /// mirrored from it every frame, so they follow whether the movement came from the spin or
        /// from the user dragging the view.</summary>
        private void SyncCamera()
        {
            if (MainViewport.Camera is not PerspectiveCamera camera)
                return;

            // Orbit around the model's own centre. The voxel grid starts at z=0 and runs forward,
            // so the origin is at the bow rather than the middle -- orbiting the origin would swing
            // the ship in and out of frame instead of turning it on the spot.
            var position = new Point3D(
                _target.X + _radius * Math.Cos(_angle),
                _target.Y + _height,
                _target.Z + _radius * Math.Sin(_angle));

            camera.Position = position;
            camera.LookDirection = _target - position;
            camera.UpDirection = new Vector3D(0, 1, 0);
            camera.FieldOfView = 42;

            MirrorCamera();
        }

        /// <summary>Copies the main camera onto the glow passes. A halo rendered from even a
        /// slightly different angle smears away from the lamp it belongs to.</summary>
        private void MirrorCamera()
        {
            if (MainViewport.Camera is not PerspectiveCamera source)
                return;

            foreach (var viewport in new[] { GlowViewport, GlowCoreViewport })
            {
                if (viewport.Camera is not PerspectiveCamera camera)
                    continue;
                camera.Position = source.Position;
                camera.LookDirection = source.LookDirection;
                camera.UpDirection = source.UpDirection;
                camera.FieldOfView = source.FieldOfView;
                camera.NearPlaneDistance = source.NearPlaneDistance;
                camera.FarPlaneDistance = source.FarPlaneDistance;
            }
        }


        /// <summary>
        /// Starts or stops the path traced render. The traced image is laid over the rasterised
        /// scene rather than replacing it, so stopping is instant.
        /// </summary>
        private void OnToggleTrace(object sender, RoutedEventArgs e)
        {
            if (_trace is not null) { StopTrace("Rendu physique interrompu."); return; }
            StartTrace();
        }

        private void StartTrace()
        {
            if (_scene is null) return;
            if (MainViewport.Camera is not PerspectiveCamera source) return;

            // Render at the viewport's real pixels rather than its layout size, so the image is
            // sharp on a scaled display instead of being upsampled by a third.
            var dpi = VisualTreeHelper.GetDpi(this);
            var width = (int)Math.Round(MainViewport.ActualWidth * dpi.DpiScaleX);
            var height = (int)Math.Round(MainViewport.ActualHeight * dpi.DpiScaleY);
            if (width < 16 || height < 16) return;

            // A ceiling on the long side. Cost is strictly per pixel, and a maximised window on a
            // 4K display would otherwise put a single pass into the several-second range, which
            // stops feeling like a render that is converging and starts feeling like one that hung.
            const int longest = 1600;
            if (Math.Max(width, height) > longest)
            {
                var k = longest / (double)Math.Max(width, height);
                width = Math.Max(16, (int)Math.Round(width * k));
                height = Math.Max(16, (int)Math.Round(height * k));
            }

            var camera = ToRenderCamera(source, width / (double)height);

            _traced = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            TracedImage.Source = _traced;
            TracedImage.Visibility = Visibility.Visible;
            SavePngButton.IsEnabled = true;
            TraceButton.Content = "■ ARRÊTER";

            // The orbit has to stop: every pass accumulates from one fixed viewpoint, so a moving
            // camera would average the ship over an arc and smear it.
            _spinTimer.Stop();

            var settings = new RenderSettings
            {
                Width = width,
                Height = height,

                // A ceiling rather than a target. The image is worth looking at within a couple of
                // seconds and keeps cleaning up after that; the user stops it when it is clean
                // enough, which is the honest way to spend time in a progressive renderer.
                Samples = 4096,
            };

            var cts = new CancellationTokenSource();
            _trace = cts;
            var scene = _scene;
            var parameters = _parameters.Clone();
            var tint = _tint;
            var started = DateTime.UtcNow;

            StatusLine.Text = $"Rendu physique {width}×{height} — première passe…";

            Task.Run(() =>
            {
                VoxelPathTracer.Render(scene, parameters, camera, settings, tint,
                    onPass: frame =>
                    {
                        // Tonemapped here, on the worker, between two passes: the accumulator is not
                        // being written at this moment, and doing the conversion on the dispatcher
                        // instead would put a full-frame loop on the UI thread.
                        if (_framePending) return;
                        _framePending = true;

                        var pixels = Tonemap.ToBgra(frame, settings.Exposure);
                        var samples = frame.Samples;
                        var elapsed = DateTime.UtcNow - started;

                        Dispatcher.InvokeAsync(() =>
                        {
                            _framePending = false;
                            if (cts.IsCancellationRequested || !ReferenceEquals(_trace, cts)) return;
                            if (_traced is null) return;

                            _traced.WritePixels(
                                new Int32Rect(0, 0, _traced.PixelWidth, _traced.PixelHeight),
                                pixels, _traced.PixelWidth * 4, 0);

                            StatusLine.Text =
                                $"Rendu physique {settings.Width}×{settings.Height} — {samples} échantillon(s) par pixel, " +
                                $"{elapsed.TotalSeconds:F0} s — le grain décroît en 1/racine(échantillons)";
                        }, DispatcherPriority.Background);
                    },
                    cancellation: cts.Token);
            }, cts.Token).ContinueWith(_ =>
                Dispatcher.InvokeAsync(() =>
                {
                    if (!ReferenceEquals(_trace, cts)) return;
                    _trace = null;
                    TraceButton.Content = "◐ RENDU PHYSIQUE";
                }));
        }

        private void StopTrace(string status)
        {
            _trace?.Cancel();
            _trace = null;
            TraceButton.Content = "◐ RENDU PHYSIQUE";
            if (status.Length > 0) StatusLine.Text = status;
            if (SpinToggle.IsChecked == true) _spinTimer.Start();
        }

        /// <summary>
        /// Converts the viewport's camera into the tracer's own. The one trap is the angle: WPF's
        /// <see cref="PerspectiveCamera.FieldOfView"/> is measured horizontally and the tracer's is
        /// measured vertically, so passing it straight through would frame a wide window far too
        /// tightly and a tall one far too loosely.
        /// </summary>
        private static RenderCamera ToRenderCamera(PerspectiveCamera camera, double aspect)
        {
            var horizontal = Math.Tan(camera.FieldOfView * 0.5 * Math.PI / 180.0);
            var vertical = Math.Atan(horizontal / aspect) * 2.0 * 180.0 / Math.PI;

            var position = camera.Position;
            var target = position + camera.LookDirection;
            var up = camera.UpDirection;

            return new RenderCamera(
                new Vector3((float)position.X, (float)position.Y, (float)position.Z),
                new Vector3((float)target.X, (float)target.Y, (float)target.Z),
                new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                (float)vertical);
        }

        private void OnSaveTraced(object sender, RoutedEventArgs e)
        {
            if (_traced is null) return;

            var dialog = new SaveFileDialog
            {
                Title = "Enregistrer le rendu",
                FileName = _designation + ".png",
                Filter = "Image PNG|*.png",
                DefaultExt = ".png",
            };

            if (dialog.ShowDialog(this) != true) return;

            try
            {
                var encoder = new PngBitmapEncoder();

                // A snapshot, not the live bitmap: the tracer keeps writing into it, and encoding a
                // surface that is still being painted would save a half-updated frame.
                encoder.Frames.Add(BitmapFrame.Create(_traced.Clone()));

                using var file = File.Create(dialog.FileName);
                encoder.Save(file);
                StatusLine.Text = $"Rendu enregistré dans {dialog.FileName}";
            }
            catch (Exception ex)
            {
                StatusLine.Text = $"Échec de l'enregistrement : {ex.Message}";
            }
        }

        private void OnGlowToggled(object sender, RoutedEventArgs e)
        {
            var visible = GlowToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            GlowViewport.Visibility = visible;
            GlowCoreViewport.Visibility = visible;
        }

        private void OnOpenSheet(object sender, RoutedEventArgs e) =>
            new SheetWindow(_parameters, _designation) { Owner = this }.Show();

        private void OnExportBundle(object sender, RoutedEventArgs e)
        {
            // A folder rather than a file: the point of the bundle is that the mesh arrives with
            // the shader that makes its baked occlusion visible, so they have to stay together.
            var dialog = new SaveFileDialog
            {
                Title = "Dossier du bundle Unity",
                FileName = _designation,
                Filter = "Dossier de bundle|*.",
                OverwritePrompt = false,
            };

            if (dialog.ShowDialog(this) != true)
                return;

            var folder = Path.Combine(
                Path.GetDirectoryName(dialog.FileName) ?? ".",
                Path.GetFileNameWithoutExtension(dialog.FileName));

            try
            {
                var result = UnityBundleExporter.Export(_parameters, folder, _designation);
                StatusLine.Text = $"Bundle écrit dans {result.Folder} — {string.Join(", ", result.Files)} ({result.Triangles:N0} triangles)";
            }
            catch (Exception ex)
            {
                StatusLine.Text = $"Échec de l'export : {ex.Message}";
            }
        }

        private void OnSpinToggled(object sender, RoutedEventArgs e)
        {
            if (SpinToggle.IsChecked == true)
            {
                AbandonTraceOnMove();
                _spinTimer.Start();
            }
            else
            {
                _spinTimer.Stop();
            }
        }

        /// <summary>Drops a running trace and takes its image down, because the viewpoint it was
        /// accumulating is about to stop being the one on screen.</summary>
        private void AbandonTraceOnMove()
        {
            if (_trace is null && TracedImage.Visibility != Visibility.Visible) return;

            var wasRunning = _trace is not null;
            StopTrace(wasRunning ? "Rendu physique abandonné : le point de vue a changé." : string.Empty);

            TracedImage.Visibility = Visibility.Collapsed;
            TracedImage.Source = null;
            _traced = null;
            SavePngButton.IsEnabled = false;
        }
    }
}
