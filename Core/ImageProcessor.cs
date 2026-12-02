using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace SpotlightWallpaperChanger.Core;

/// <summary>图片分辨率检查与统一缩放到 1920×1080。</summary>
public static class ImageProcessor
{
    public const int TargetWidth = 1920;
    public const int TargetHeight = 1080;

    /// <summary>读取图片尺寸，失败返回 null。</summary>
    public static (int Width, int Height)? TryGetSize(byte[] data)
    {
        try
        {
            using var ms = new MemoryStream(data, writable: false);
            using Image img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: false);
            return (img.Width, img.Height);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>是否为 16:9（容差 1%）。</summary>
    public static bool IsSixteenByNine(int width, int height)
    {
        if (width <= 0 || height <= 0) return false;
        double ratio = (double)width / height;
        return Math.Abs(ratio - 16.0 / 9.0) < 0.01;
    }

    /// <summary>
    /// 把图片保存为严格的 1920×1080 JPEG。
    /// 源图必须是 16:9 且宽度不小于 1920，否则视为不可用。
    /// 源图正好 1920×1080 时原样保存；更大时按高品质双三次缩放。
    /// </summary>
    public static bool SaveAs1920x1080(byte[] source, string destinationPath, out string reason)
    {
        reason = string.Empty;
        try
        {
            using var ms = new MemoryStream(source, writable: false);
            using Image src = Image.FromStream(ms);

            if (!IsSixteenByNine(src.Width, src.Height))
            {
                reason = $"分辨率 {src.Width}×{src.Height} 不是 16:9，丢弃";
                return false;
            }

            if (src.Width < TargetWidth)
            {
                reason = $"分辨率 {src.Width}×{src.Height} 低于 1920×1080，丢弃";
                return false;
            }

            if (src.Width == TargetWidth && src.Height == TargetHeight)
            {
                File.WriteAllBytes(destinationPath, source);
                reason = "原图即 1920×1080，直接保存";
                return true;
            }

            using var canvas = new Bitmap(TargetWidth, TargetHeight, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, TargetWidth, TargetHeight));
            }

            ImageCodecInfo? jpeg = ImageCodecInfo.GetImageEncoders()
                .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);

            if (jpeg is null)
            {
                canvas.Save(destinationPath, ImageFormat.Jpeg);
            }
            else
            {
                using var parameters = new EncoderParameters(1);
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, 92L);
                canvas.Save(destinationPath, jpeg, parameters);
            }

            reason = $"已由 {src.Width}×{src.Height} 缩放为 1920×1080";
            return true;
        }
        catch (Exception ex)
        {
            reason = $"处理失败：{ex.Message}";
            return false;
        }
    }
}
