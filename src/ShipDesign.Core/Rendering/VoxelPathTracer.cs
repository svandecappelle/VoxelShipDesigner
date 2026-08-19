using System.Numerics;
using ShipDesign.Core.Procedural;

namespace ShipDesign.Core.Rendering;

/// <summary>Where the camera is and what it looks at. Field of view is the vertical angle.</summary>
public readonly record struct RenderCamera(Vector3 Position, Vector3 Target, Vector3 Up, float FieldOfViewDegrees)
{
    /// <summary>
    /// A three-quarter view framed on a scene, for callers that have no camera of their own to offer.
    ///
    /// Fitting the bounding <em>sphere</em> is the obvious version and it is wrong here. These ships are
    /// long and thin: the sphere's radius comes almost entirely from the length, so a cruiser ends up
    /// occupying a few percent of a frame that is mostly sky. Fitting the eight corners of the actual
    /// box, in the camera's own frame, pulls in as close as the widest corner allows and gives a very
    /// different distance for a saucer than for a dagger -- which is the point.
    /// </summary>
    public static RenderCamera FramedOn(VoxelScene scene, float fieldOfView = 34f, float aspect = 1.5f)
    {
        var centre = scene.Centre;
        var forward = Vector3.Normalize(new Vector3(-0.72f, -0.34f, 0.72f));
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var up = Vector3.Cross(right, forward);

        var tanV = MathF.Tan(fieldOfView * 0.5f * MathF.PI / 180f);
        var tanH = tanV * aspect;

        var half = new Vector3(scene.SizeX, scene.SizeY, scene.SizeZ) * (0.5f * scene.VoxelSize);
        var distance = 0f;

        for (var corner = 0; corner < 8; corner++)
        {
            var offset = new Vector3(
                (corner & 1) == 0 ? -half.X : half.X,
                (corner & 2) == 0 ? -half.Y : half.Y,
                (corner & 4) == 0 ? -half.Z : half.Z);

            // Where the corner sits in the camera's frame. A corner deep behind the centre (positive
            // depth) needs less distance to fit than one leaning towards the lens, so depth is
            // subtracted rather than ignored.
            var depth = Vector3.Dot(offset, forward);
            var needed = MathF.Max(
                MathF.Abs(Vector3.Dot(offset, up)) / tanV,
                MathF.Abs(Vector3.Dot(offset, right)) / tanH) - depth;

            distance = MathF.Max(distance, needed);
        }

        // A little air, so the hull does not graze the frame edge.
        distance *= 1.06f;

        return new RenderCamera(centre - forward * distance, centre, Vector3.UnitY, fieldOfView);
    }
}

/// <summary>How hard to work and what the light looks like.</summary>
public sealed record RenderSettings
{
    public int Width { get; init; } = 960;
    public int Height { get; init; } = 640;

    /// <summary>Paths per pixel. Noise falls as one over the square root of this, so each halving
    /// of the grain costs four times the work -- which is the whole economics of a path tracer.</summary>
    public int Samples { get; init; } = 64;

    /// <summary>Diffuse bounces after the first hit. Two is enough to carry colour from the hull
    /// into its own crevices, which is the effect baked occlusion can only approximate.</summary>
    public int Bounces { get; init; } = 3;

    public int Seed { get; init; } = 1;

    /// <summary>Direction the key light travels, matching the studio and sheet rigs so a path-traced
    /// frame and the interactive view are lit from the same place.</summary>
    public Vector3 SunTravel { get; init; } = new(-0.55f, -0.72f, -0.42f);

    public ShipColor SunColour { get; init; } = new(1f, 0.957f, 0.878f);
    public float SunIntensity { get; init; } = 3.1f;

    /// <summary>Angular radius of the sun in degrees. This is the only thing separating a hard
    /// shadow from a soft one: a point light gives a stencil edge, a disc gives a penumbra that
    /// widens with distance from the contact, which is most of what reads as "real".</summary>
    public float SunAngularRadiusDegrees { get; init; } = 2.5f;

    /// <summary>Sky gradient, which doubles as the ambient light: every ray that escapes returns
    /// one of these, so the fill on the shadow side is the sky rather than a made-up constant.</summary>
    public ShipColor SkyZenith { get; init; } = new(0.055f, 0.105f, 0.170f);
    public ShipColor SkyHorizon { get; init; } = new(0.020f, 0.045f, 0.075f);
    public float SkyIntensity { get; init; } = 1.0f;

    /// <summary>
    /// Stops applied when the linear radiance is turned into pixels.
    ///
    /// The tracer works in absolute light, where a sunlit white panel lands well above one and the
    /// tone curve then compresses everything above that towards white together. Left at unity the
    /// result is a ship with correct shading and no colour left in it -- a navy livery reads as pale
    /// grey. This pulls the exposure down so the mid-tones sit where the eye expects them and the
    /// paint survives.
    /// </summary>
    public float Exposure { get; init; } = 0.34f;

    /// <summary>How much light the lamps actually throw. The window and exhaust materials are
    /// treated as real emitters here, so they light the hull around them -- which no amount of
    /// baking into a fixed-function viewport can do.</summary>
    public float EmissiveIntensity { get; init; } = 6.0f;
}

/// <summary>
/// A path tracer that walks rays straight through the voxel grid.
///
/// The point of it is the light that the interactive view cannot have. WPF's fixed-function viewport
/// takes a handful of directional lights and no shadows, so the studio bakes occlusion and a single
/// hard shadow into per-face brushes; the result is convincing but it is a painting of lighting, not
/// lighting. Here the sun is a disc, so shadows have a penumbra; the sky is an environment, so the
/// shadow side is filled by what is actually above the ship; and the exhausts and windows are real
/// emitters that spill onto the plating around them.
///
/// It is deliberately plain: cosine-weighted diffuse bounces, next-event estimation on the sun, and
/// nothing else. Voxel geometry is all flat facets and sharp edges, so glossy lobes and normal maps
/// would add cost without adding anything the eye reads.
/// </summary>
public static class VoxelPathTracer
{
    /// <summary>Linear RGB, three floats per pixel, row-major from the top-left. Not tone-mapped:
    /// the caller decides exposure, and clamping here would throw away the range the lamps need.</summary>
    public sealed class Frame
    {
        public Frame(int width, int height)
        {
            Width = width;
            Height = height;
            Accumulator = new float[(long)width * height * 3];
            Coverage = new float[(long)width * height];
        }

        public int Width { get; }
        public int Height { get; }
        public float[] Accumulator { get; }

        /// <summary>How many of this pixel's samples landed on the ship. It doubles as the alpha
        /// channel, which is what lets the traced image drop onto the studio's own backdrop instead
        /// of pasting a flat sky over it, and it is a fraction rather than a flag so a silhouette
        /// edge crossing a pixel comes out half covered rather than jagged.</summary>
        public float[] Coverage { get; }

        public int Samples { get; internal set; }
    }

    /// <summary>
    /// Renders in passes of one sample per pixel, calling <paramref name="onPass"/> after each.
    ///
    /// Progressive rather than all-at-once because a path traced frame takes seconds: an image that
    /// refines in front of the user tells them it is working and lets them stop when it is good
    /// enough, whereas a blank panel followed by a finished picture is indistinguishable from a hang.
    /// </summary>
    public static Frame Render(
        VoxelScene scene,
        ShipParameters parameters,
        RenderCamera camera,
        RenderSettings settings,
        VoxelTint? tint = null,
        Action<Frame>? onPass = null,
        CancellationToken cancellation = default)
    {
        var frame = new Frame(settings.Width, settings.Height);
        var palette = new Palette(parameters, settings, tint);
        var basis = new CameraBasis(camera, settings.Width, settings.Height);
        var sun = new Sun(settings);

        for (var pass = 0; pass < settings.Samples; pass++)
        {
            if (cancellation.IsCancellationRequested) break;

            var passIndex = pass;
            Parallel.For(0, settings.Height, new ParallelOptions { CancellationToken = cancellation }, y =>
            {
                // One generator per row per pass, seeded from all three. Sharing one across threads
                // would need a lock in the hottest loop in the program, and seeding from the thread
                // id instead would make the image different every run for no reason.
                var rng = new Rng((uint)HashCode.Combine(settings.Seed, passIndex, y));
                var row = (long)y * settings.Width * 3;

                for (var x = 0; x < settings.Width; x++)
                {
                    // Jitter inside the pixel: this is the anti-aliasing, and it costs nothing
                    // because the samples were being taken anyway.
                    var ray = basis.RayThrough(x + rng.NextFloat(), y + rng.NextFloat());
                    var colour = Trace(scene, palette, sun, settings, ray.Origin, ray.Direction,
                        ref rng, out var hitShip);

                    // A sample that saw only sky contributes nothing at all, not even a dark
                    // colour. Averaging the sky into the hull's colour is what would fringe every
                    // silhouette edge with background once the frame is composited.
                    if (!hitShip) continue;

                    var i = row + x * 3;
                    frame.Accumulator[i] += colour.X;
                    frame.Accumulator[i + 1] += colour.Y;
                    frame.Accumulator[i + 2] += colour.Z;
                    frame.Coverage[(long)y * settings.Width + x] += 1f;
                }
            });

            frame.Samples = passIndex + 1;
            onPass?.Invoke(frame);
        }

        return frame;
    }

    private static Vector3 Trace(
        VoxelScene scene, Palette palette, Sun sun, RenderSettings settings,
        Vector3 origin, Vector3 direction, ref Rng rng, out bool hitShip)
    {
        hitShip = false;
        var radiance = Vector3.Zero;
        var throughput = Vector3.One;
        var maxDistance = scene.Radius * 8f + 1f;

        for (var bounce = 0; bounce <= settings.Bounces; bounce++)
        {
            if (!scene.Trace(origin, direction, maxDistance, out var hit))
            {
                // Only bounces collect the sky. The camera ray deliberately does not: the sky is
                // there to light the ship, not to be the picture behind it.
                if (bounce > 0) radiance += throughput * Sky(settings, direction);
                break;
            }

            hitShip = true;
            var surface = palette.At(hit);
            radiance += throughput * surface.Emission;

            // Offset along the normal before casting anything from this surface, or the new ray
            // starts inside the voxel it just hit and reports an immediate occlusion -- which shows
            // up as a uniformly black model, the classic self-shadowing acne.
            //
            // A hundredth of a voxel, not half of one. The offset only has to beat float precision,
            // which at these coordinates is around a hundred-thousandth of a cell, so this clears it
            // by a wide margin. Pushing out half a cell instead would start every shadow ray beyond
            // the neighbouring voxel, and the contact shadow in a crevice -- the darkening right
            // where two surfaces meet, which is most of what gives voxel work its depth -- is
            // exactly the occluder that would be skipped.
            var point = hit.Position + hit.Normal * (scene.VoxelSize * 0.01f);

            // Next-event estimation on the sun: aim straight at it rather than hoping a random
            // bounce finds it. A 2.5-degree disc occupies about two millionths of the sphere, so
            // relying on chance would need millions of samples per pixel to light the ship at all.
            var toSun = sun.Sample(ref rng);
            var facing = Vector3.Dot(hit.Normal, toSun);
            if (facing > 0f && !scene.Occluded(point, toSun, maxDistance))
                radiance += throughput * surface.Albedo * sun.Radiance * facing;

            throughput *= surface.Albedo;

            // Nothing left to carry: a black surface reflects nothing, and continuing would only
            // add noise to a contribution of zero.
            if (throughput.X + throughput.Y + throughput.Z < 1e-3f) break;

            direction = CosineHemisphere(hit.Normal, ref rng);
            origin = point;
        }

        return radiance;
    }

    /// <summary>Environment radiance for a ray that escaped. A vertical gradient, which is what
    /// makes the top of the hull read cooler than its underside without a second fill light.</summary>
    private static Vector3 Sky(RenderSettings s, Vector3 direction)
    {
        var t = Math.Clamp(direction.Y * 0.5f + 0.5f, 0f, 1f);
        var horizon = new Vector3(s.SkyHorizon.R, s.SkyHorizon.G, s.SkyHorizon.B);
        var zenith = new Vector3(s.SkyZenith.R, s.SkyZenith.G, s.SkyZenith.B);
        return Vector3.Lerp(horizon, zenith, t) * s.SkyIntensity;
    }

    /// <summary>
    /// A direction in the hemisphere around <paramref name="normal"/>, drawn proportionally to the
    /// cosine of its angle. Cosine-weighted rather than uniform because the diffuse term is itself a
    /// cosine: drawing to match it cancels the two, so the estimator needs no weight and carries far
    /// less variance than picking uniformly and multiplying afterwards.
    /// </summary>
    private static Vector3 CosineHemisphere(Vector3 normal, ref Rng rng)
    {
        var u1 = rng.NextFloat();
        var u2 = rng.NextFloat();

        var r = MathF.Sqrt(u1);
        var theta = 2f * MathF.PI * u2;
        var local = new Vector3(r * MathF.Cos(theta), r * MathF.Sin(theta), MathF.Sqrt(MathF.Max(0f, 1f - u1)));

        var (tangent, bitangent) = OrthonormalBasis(normal);
        return Vector3.Normalize(tangent * local.X + bitangent * local.Y + normal * local.Z);
    }

    /// <summary>Two axes perpendicular to the normal and to each other. The branch avoids the
    /// degenerate case where the helper axis is parallel to the normal, which on axis-aligned voxel
    /// faces is not a rare corner case but a third of all faces.</summary>
    private static (Vector3 Tangent, Vector3 Bitangent) OrthonormalBasis(Vector3 n)
    {
        var helper = MathF.Abs(n.X) > 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var tangent = Vector3.Normalize(Vector3.Cross(helper, n));
        return (tangent, Vector3.Cross(n, tangent));
    }

    private readonly struct Sun
    {
        private readonly Vector3 _direction;
        private readonly Vector3 _tangent;
        private readonly Vector3 _bitangent;
        private readonly float _cosRadius;

        public Vector3 Radiance { get; }

        public Sun(RenderSettings s)
        {
            _direction = Vector3.Normalize(-s.SunTravel);
            var helper = MathF.Abs(_direction.X) > 0.9f ? Vector3.UnitY : Vector3.UnitX;
            _tangent = Vector3.Normalize(Vector3.Cross(helper, _direction));
            _bitangent = Vector3.Cross(_direction, _tangent);
            _cosRadius = MathF.Cos(s.SunAngularRadiusDegrees * MathF.PI / 180f);
            Radiance = new Vector3(s.SunColour.R, s.SunColour.G, s.SunColour.B) * s.SunIntensity;
        }

        /// <summary>A direction within the sun's disc. Sampling the disc rather than its centre is
        /// what gives shadows a soft edge.</summary>
        public Vector3 Sample(ref Rng rng)
        {
            var cosTheta = 1f - rng.NextFloat() * (1f - _cosRadius);
            var sinTheta = MathF.Sqrt(MathF.Max(0f, 1f - cosTheta * cosTheta));
            var phi = 2f * MathF.PI * rng.NextFloat();

            return Vector3.Normalize(
                _tangent * (MathF.Cos(phi) * sinTheta) +
                _bitangent * (MathF.Sin(phi) * sinTheta) +
                _direction * cosTheta);
        }
    }

    /// <summary>Albedo and emission per voxel, taken from the same table the meshers and the Unity
    /// exporter read, so a traced frame and an exported model cannot disagree about what colour the
    /// ship is.</summary>
    private sealed class Palette
    {
        private readonly Vector3[] _albedo = new Vector3[16];
        private readonly Vector3[] _emission = new Vector3[16];
        private readonly VoxelTint? _tint;
        private readonly ShipColor[] _base = new ShipColor[16];

        public Palette(ShipParameters p, RenderSettings settings, VoxelTint? tint)
        {
            _tint = tint;

            foreach (var (material, colour) in VoxelMesher.BaseColours(p))
            {
                var i = (int)material;
                _base[i] = colour;
                _albedo[i] = new Vector3(colour.R, colour.G, colour.B);

                if (material is VoxelMaterial.Glow or VoxelMaterial.Window)
                {
                    _emission[i] = _albedo[i] * settings.EmissiveIntensity;

                    // A lamp reflects almost nothing: its own light dwarfs anything bouncing off it,
                    // and leaving it fully reflective would let paths carry that brightness onward
                    // and blow out whatever they touched next.
                    _albedo[i] *= 0.12f;
                }
            }
        }

        public readonly record struct Shading(Vector3 Albedo, Vector3 Emission);

        public Shading At(VoxelScene.Hit hit)
        {
            var i = (int)hit.Material;
            var albedo = _albedo[i];

            // The same per-block tint the studio and the exporter apply, so two neighbouring hull
            // voxels are not pixel-identical here either.
            if (_tint is { } t && _emission[i] == Vector3.Zero)
            {
                var (r, g, b) = VoxelTint.Multiplier(_base[i], t.VariantFor(hit.VoxelX, hit.VoxelY, hit.VoxelZ));
                albedo = new Vector3(albedo.X * r, albedo.Y * g, albedo.Z * b);
            }

            return new Shading(albedo, _emission[i]);
        }
    }

    private readonly struct CameraBasis
    {
        private readonly Vector3 _origin;
        private readonly Vector3 _forward;
        private readonly Vector3 _right;
        private readonly Vector3 _up;
        private readonly float _halfWidth;
        private readonly float _halfHeight;
        private readonly float _pixelWidth;
        private readonly float _pixelHeight;

        public CameraBasis(RenderCamera camera, int width, int height)
        {
            _origin = camera.Position;
            _forward = Vector3.Normalize(camera.Target - camera.Position);
            _right = Vector3.Normalize(Vector3.Cross(_forward, camera.Up));
            _up = Vector3.Cross(_right, _forward);

            _halfHeight = MathF.Tan(camera.FieldOfViewDegrees * 0.5f * MathF.PI / 180f);
            _halfWidth = _halfHeight * width / height;
            _pixelWidth = 2f * _halfWidth / width;
            _pixelHeight = 2f * _halfHeight / height;
        }

        public (Vector3 Origin, Vector3 Direction) RayThrough(float px, float py)
        {
            var sx = -_halfWidth + px * _pixelWidth;
            // Screen y grows downward while the camera's up axis grows upward.
            var sy = _halfHeight - py * _pixelHeight;
            return (_origin, Vector3.Normalize(_forward + _right * sx + _up * sy));
        }
    }

    /// <summary>
    /// A small xorshift generator. System.Random is not usable here: it allocates, it is not a
    /// struct so every ray would chase a reference, and it cannot be cheaply seeded per row. This is
    /// a handful of instructions and can live on the stack.
    /// </summary>
    private struct Rng
    {
        private uint _state;

        public Rng(uint seed) => _state = seed == 0 ? 0x9E3779B9u : seed;

        public float NextFloat()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (_state >> 8) * (1f / 16777216f);
        }
    }
}
