using Expenses.Application.Dtos;
using Expenses.Infrastructure.Receipts;
using ImageMagick;

namespace Expenses.Infrastructure.Extraction;

/// <summary>
/// What the vision engine is actually sent for a stored receipt: its media type, its bytes, and
/// whether it goes as an image block or a document block.
///
/// A phone photograph is routinely 4000x3000 and 5–10 MB, while the Messages API refuses an image
/// over 5 MB and reads nothing past about 1568 px on the long edge anyway; it also accepts no HEIC.
/// So a raster receipt is turned upright, shrunk to that edge and re-encoded as JPEG before it is
/// sent. The stored original is never touched. A PDF is sent as a document, which the API reads
/// natively.
/// </summary>
internal sealed record VisionInput(string BlockType, string MediaType, byte[] Content)
{
    /// <summary>The long edge Claude itself scales an image down to; anything larger costs bytes, not legibility.</summary>
    public const uint MaximumEdgePixels = 1568;

    private const uint JpegQuality = 85;

    public static VisionInput From(ReceiptImageContent image)
    {
        if (image.ContentType == ReceiptContent.Pdf)
        {
            return new VisionInput("document", ReceiptContent.Pdf, image.Content);
        }

        // Pinned to the sniffed format, as FiscalCodeDecoder does, so ImageMagick never picks a
        // coder of its own from user-supplied content.
        MagickFormat? format = image.ContentType switch
        {
            ReceiptContent.Jpeg => MagickFormat.Jpeg,
            ReceiptContent.Png => MagickFormat.Png,
            ReceiptContent.WebP => MagickFormat.WebP,
            ReceiptContent.Heic => MagickFormat.Heic,
            _ => null,
        };

        if (format is null)
        {
            return Original(image);
        }

        try
        {
            using var picture = new MagickImage(image.Content, new MagickReadSettings { Format = format.Value });

            // A phone records rotation as an EXIF tag; stripping metadata without applying it first
            // would send the receipt sideways.
            picture.AutoOrient();

            if (picture.Width > MaximumEdgePixels || picture.Height > MaximumEdgePixels)
            {
                picture.Resize(new MagickGeometry(MaximumEdgePixels, MaximumEdgePixels));
            }

            picture.Strip();
            picture.Format = MagickFormat.Jpeg;
            picture.Quality = JpegQuality;

            return new VisionInput("image", ReceiptContent.Jpeg, picture.ToByteArray());
        }
        catch (MagickException)
        {
            // Bytes that sniffed as an image but do not decode: sent as they are, and the engine's
            // answer decides, exactly as it did before this preparation existed.
            return Original(image);
        }
    }

    private static VisionInput Original(ReceiptImageContent image) => new("image", image.ContentType, image.Content);
}
