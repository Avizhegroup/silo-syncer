using ImageMagick;

internal static class JpegCompression
{
    public static void Write(MagickImage image, Stream output, uint quality)
    {
        if (image.Format != MagickFormat.Jpeg)
            throw new InvalidDataException("File has a JPEG extension but is not a JPEG image.");

        image.Quality = quality;
        image.Write(output, MagickFormat.Jpeg);
    }
}
