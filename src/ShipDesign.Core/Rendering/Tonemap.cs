namespace ShipDesign.Core.Rendering;

/// <summary>
/// Turns the tracer's linear radiance into 8-bit sRGB for display.
///
/// Kept apart from the render itself because the two answer different questions. The tracer measures
/// how much light arrives, which is unbounded -- an exhaust nozzle is genuinely many times brighter
/// than the plating beside it. A screen has 256 steps between black and white. Clamping the one into
/// the other is what turns every lamp into the same flat white blob, so the mapping is a curve, and
/// the caller gets to choose the exposure that curve is centred on.
/// </summary>
public static class Tonemap
{
    /// <summary>
    /// Converts an accumulated frame to BGRA bytes, the layout WPF and most blitters want.
    ///
    /// Dividing by the sample count first is what makes a progressive render legible: pass one and
    /// pass two hundred then have the same brightness, and the image visibly loses grain instead of
    /// visibly getting lighter.
    ///
    /// Alpha carries the frame's coverage, so the caller can lay the ship over a background of its
    /// own choosing.
    /// </summary>
    public static byte[] ToBgra(VoxelPathTracer.Frame frame, float exposure = 1f)
    {
        var pixels = new byte[(long)frame.Width * frame.Height * 4];
        var samples = MathF.Max(1, frame.Samples);

        for (long p = 0, i = 0; p < (long)frame.Width * frame.Height; p++, i += 3)
        {
            var covered = frame.Coverage[p];

            // Nothing but sky here. Left fully transparent so the page underneath -- the studio's
            // own lit backdrop -- shows through rather than being replaced by a flat field.
            if (covered <= 0f) continue;

            // Divided by the samples that actually landed on the ship, not by all of them. Using
            // the total would darken every silhouette edge in proportion to how little of the pixel
            // the hull covers, which is the halo that gives a badly composited render away.
            var scale = exposure / covered;

            var o = p * 4;
            pixels[o] = Encode(frame.Accumulator[i + 2] * scale);
            pixels[o + 1] = Encode(frame.Accumulator[i + 1] * scale);
            pixels[o + 2] = Encode(frame.Accumulator[i] * scale);
            pixels[o + 3] = (byte)Math.Clamp((int)MathF.Round(covered / samples * 255f), 0, 255);
        }

        return pixels;
    }

    private static byte Encode(float linear)
    {
        // Reinhard, which never quite reaches one: highlights compress smoothly rather than
        // clipping to a flat patch, so an exhaust keeps some shape in its core instead of becoming
        // a white hole.
        var mapped = linear / (1f + linear);

        // sRGB transfer. Writing linear values straight into an 8-bit image is the single most
        // common way a correct render still looks wrong -- everything comes out far too dark,
        // because the display applies a gamma the image never accounted for.
        var encoded = mapped <= 0.0031308f
            ? mapped * 12.92f
            : 1.055f * MathF.Pow(mapped, 1f / 2.4f) - 0.055f;

        return (byte)Math.Clamp((int)MathF.Round(encoded * 255f), 0, 255);
    }
}
