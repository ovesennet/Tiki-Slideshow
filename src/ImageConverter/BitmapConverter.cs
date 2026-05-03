namespace ImageConverter;

public enum ConversionMode
{
    Size256x256_16Colors,
    Size512x256_4Colors,
    Size1024x256_2Colors
}

public struct RGB
{
    public byte R;
    public byte G;
    public byte B;

    public RGB(byte r, byte g, byte b)
    {
        R = r;
        G = g;
        B = b;
    }
}

public class BitmapConverter
{
    private static RGB[]? palette16Color;

    public static RGB[] GetPalette16Color()
    {
        if (palette16Color == null)
        {
            palette16Color = new RGB[]
            {
                new RGB(0, 0, 0),       // Black
                new RGB(0, 0, 170),     // Blue
                new RGB(0, 170, 0),     // Green
                new RGB(0, 170, 170),   // Cyan
                new RGB(170, 0, 0),     // Red
                new RGB(170, 0, 170),   // Magenta
                new RGB(170, 85, 0),    // Brown
                new RGB(170, 170, 170), // Light Gray
                new RGB(85, 85, 85),    // Dark Gray
                new RGB(85, 85, 255),   // Light Blue
                new RGB(85, 255, 85),   // Light Green
                new RGB(85, 255, 255),  // Light Cyan
                new RGB(255, 85, 85),   // Light Red
                new RGB(255, 85, 255),  // Light Magenta
                new RGB(255, 255, 85),  // Yellow
                new RGB(255, 255, 255)  // White
            };
        }
        return palette16Color;
    }

    public static byte[] ConvertImage(byte[] sourcePixels, int sourceWidth, int sourceHeight, ConversionMode mode, out int outputWidth, out int outputHeight)
    {
        switch (mode)
        {
            case ConversionMode.Size256x256_16Colors:
                outputWidth = 256;
                outputHeight = 256;
                return ConvertTo16Colors(sourcePixels, sourceWidth, sourceHeight, outputWidth, outputHeight);
            
            case ConversionMode.Size512x256_4Colors:
                outputWidth = 512;
                outputHeight = 256;
                return ConvertTo4Colors(sourcePixels, sourceWidth, sourceHeight, outputWidth, outputHeight);
            
            case ConversionMode.Size1024x256_2Colors:
                outputWidth = 1024;
                outputHeight = 256;
                return ConvertTo2Colors(sourcePixels, sourceWidth, sourceHeight, outputWidth, outputHeight);
            
            default:
                outputWidth = sourceWidth;
                outputHeight = sourceHeight;
                return sourcePixels;
        }
    }

    public static byte[] PackPixelsForStorage(byte[] indexedData, int width, int height, int colorCount)
    {
        int bitsPerPixel = colorCount switch
        {
            16 => 4,
            4 => 2,
            2 => 1,
            _ => 8
        };

        int pixelsPerByte = 8 / bitsPerPixel;
        int bytesPerRow = width / pixelsPerByte;
        byte[] packed = new byte[bytesPerRow * height];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int pixelIndex = y * width + x;
                int byteIndex = y * bytesPerRow + (x / pixelsPerByte);
                int bitShift = (x % pixelsPerByte) * bitsPerPixel;
                
                packed[byteIndex] |= (byte)(indexedData[pixelIndex] << bitShift);
            }
        }

        return packed;
    }

    public static byte[] UnpackPixelsFromStorage(byte[] packedData, int width, int height, int colorCount)
    {
        int bitsPerPixel = colorCount switch
        {
            16 => 4,
            4 => 2,
            2 => 1,
            _ => 8
        };

        int pixelsPerByte = 8 / bitsPerPixel;
        int bytesPerRow = width / pixelsPerByte;
        byte[] unpacked = new byte[width * height];
        byte mask = (byte)((1 << bitsPerPixel) - 1);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int byteIndex = y * bytesPerRow + (x / pixelsPerByte);
                int bitShift = (x % pixelsPerByte) * bitsPerPixel;
                
                unpacked[y * width + x] = (byte)((packedData[byteIndex] >> bitShift) & mask);
            }
        }

        return unpacked;
    }

    private static byte[] ConvertTo16Colors(byte[] sourcePixels, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        var resized = ResizeImageWithAspectRatio(sourcePixels, sourceWidth, sourceHeight, targetWidth, targetHeight, out int actualWidth, out int actualHeight, out int offsetX, out int offsetY);
        var output = new byte[targetWidth * targetHeight];
        var palette = GetPalette16Color();

        for (int y = 0; y < targetHeight; y++)
        {
            for (int x = 0; x < targetWidth; x++)
            {
                if (x >= offsetX && x < offsetX + actualWidth && y >= offsetY && y < offsetY + actualHeight)
                {
                    int srcX = x - offsetX;
                    int srcY = y - offsetY;
                    int i = (srcY * actualWidth + srcX) * 4;
                    byte b = resized[i];
                    byte g = resized[i + 1];
                    byte r = resized[i + 2];

                    int closestIndex = FindClosestColorIndex(r, g, b, palette);
                    output[y * targetWidth + x] = (byte)closestIndex;
                }
                else
                {
                    output[y * targetWidth + x] = 0; // Black
                }
            }
        }

        return output;
    }

    private static int FindClosestColorIndex(byte r, byte g, byte b, RGB[] palette)
    {
        int closestIndex = 0;
        int minDistance = int.MaxValue;

        for (int i = 0; i < palette.Length; i++)
        {
            int dr = r - palette[i].R;
            int dg = g - palette[i].G;
            int db = b - palette[i].B;
            int distance = dr * dr + dg * dg + db * db;

            if (distance < minDistance)
            {
                minDistance = distance;
                closestIndex = i;
            }
        }

        return closestIndex;
    }

    private static byte[] ConvertTo4Colors(byte[] sourcePixels, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        var resized = ResizeImageWithAspectRatio(sourcePixels, sourceWidth, sourceHeight, targetWidth, targetHeight, out int actualWidth, out int actualHeight, out int offsetX, out int offsetY);
        var output = new byte[targetWidth * targetHeight];
        var grayLevels = new byte[] { 0, 85, 170, 255 };

        for (int y = 0; y < targetHeight; y++)
        {
            for (int x = 0; x < targetWidth; x++)
            {
                if (x >= offsetX && x < offsetX + actualWidth && y >= offsetY && y < offsetY + actualHeight)
                {
                    int srcX = x - offsetX;
                    int srcY = y - offsetY;
                    int i = (srcY * actualWidth + srcX) * 4;
                    byte r = resized[i + 2];
                    byte g = resized[i + 1];
                    byte b = resized[i];
                    
                    int gray = (r + g + b) / 3;
                    int oldPixel = gray;
                    int newPixel = FindClosestGrayLevel(gray, grayLevels);
                    int quantError = oldPixel - newPixel;
                    
                    output[y * targetWidth + x] = (byte)Array.IndexOf(grayLevels, (byte)newPixel);
                    
                    // Floyd-Steinberg dithering
                    if (x + 1 < offsetX + actualWidth)
                    {
                        int idx = (srcY * actualWidth + srcX + 1) * 4;
                        ApplyError(resized, idx, quantError, 7.0 / 16.0);
                    }
                    if (y + 1 < offsetY + actualHeight)
                    {
                        if (x > offsetX)
                        {
                            int idx = ((srcY + 1) * actualWidth + srcX - 1) * 4;
                            ApplyError(resized, idx, quantError, 3.0 / 16.0);
                        }
                        int idx2 = ((srcY + 1) * actualWidth + srcX) * 4;
                        ApplyError(resized, idx2, quantError, 5.0 / 16.0);
                        if (x + 1 < offsetX + actualWidth)
                        {
                            int idx3 = ((srcY + 1) * actualWidth + srcX + 1) * 4;
                            ApplyError(resized, idx3, quantError, 1.0 / 16.0);
                        }
                    }
                }
                else
                {
                    output[y * targetWidth + x] = 0; // Black
                }
            }
        }

        return output;
    }

    private static int FindClosestGrayLevel(int gray, byte[] levels)
    {
        int closest = levels[0];
        int minDist = Math.Abs(gray - closest);

        for (int i = 1; i < levels.Length; i++)
        {
            int dist = Math.Abs(gray - levels[i]);
            if (dist < minDist)
            {
                minDist = dist;
                closest = levels[i];
            }
        }

        return closest;
    }

    private static void ApplyError(byte[] pixels, int index, int error, double factor)
    {
        int adjustment = (int)(error * factor);
        pixels[index] = ClampByte(pixels[index] + adjustment);
        pixels[index + 1] = ClampByte(pixels[index + 1] + adjustment);
        pixels[index + 2] = ClampByte(pixels[index + 2] + adjustment);
    }

    private static byte ClampByte(int value)
    {
        if (value < 0) return 0;
        if (value > 255) return 255;
        return (byte)value;
    }

    private static byte[] ConvertTo2Colors(byte[] sourcePixels, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        var resized = ResizeImageWithAspectRatio(sourcePixels, sourceWidth, sourceHeight, targetWidth, targetHeight, out int actualWidth, out int actualHeight, out int offsetX, out int offsetY);
        var output = new byte[targetWidth * targetHeight];

        for (int y = 0; y < targetHeight; y++)
        {
            for (int x = 0; x < targetWidth; x++)
            {
                if (x >= offsetX && x < offsetX + actualWidth && y >= offsetY && y < offsetY + actualHeight)
                {
                    int srcX = x - offsetX;
                    int srcY = y - offsetY;
                    int i = (srcY * actualWidth + srcX) * 4;
                    byte r = resized[i + 2];
                    byte g = resized[i + 1];
                    byte b = resized[i];
                    
                    int gray = (r + g + b) / 3;
                    int oldPixel = gray;
                    int newPixel = gray > 127 ? 255 : 0;
                    int quantError = oldPixel - newPixel;
                    
                    output[y * targetWidth + x] = (byte)(newPixel == 255 ? 1 : 0);
                    
                    // Floyd-Steinberg dithering
                    if (x + 1 < offsetX + actualWidth)
                    {
                        int idx = (srcY * actualWidth + srcX + 1) * 4;
                        ApplyError(resized, idx, quantError, 7.0 / 16.0);
                    }
                    if (y + 1 < offsetY + actualHeight)
                    {
                        if (x > offsetX)
                        {
                            int idx = ((srcY + 1) * actualWidth + srcX - 1) * 4;
                            ApplyError(resized, idx, quantError, 3.0 / 16.0);
                        }
                        int idx2 = ((srcY + 1) * actualWidth + srcX) * 4;
                        ApplyError(resized, idx2, quantError, 5.0 / 16.0);
                        if (x + 1 < offsetX + actualWidth)
                        {
                            int idx3 = ((srcY + 1) * actualWidth + srcX + 1) * 4;
                            ApplyError(resized, idx3, quantError, 1.0 / 16.0);
                        }
                    }
                }
                else
                {
                    output[y * targetWidth + x] = 0; // Black
                }
            }
        }

        return output;
    }

    private static byte[] ResizeImage(byte[] sourcePixels, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        var output = new byte[targetWidth * targetHeight * 4];

        for (int y = 0; y < targetHeight; y++)
        {
            for (int x = 0; x < targetWidth; x++)
            {
                int srcX = (x * sourceWidth) / targetWidth;
                int srcY = (y * sourceHeight) / targetHeight;
                
                int srcIndex = (srcY * sourceWidth + srcX) * 4;
                int dstIndex = (y * targetWidth + x) * 4;

                output[dstIndex] = sourcePixels[srcIndex];
                output[dstIndex + 1] = sourcePixels[srcIndex + 1];
                output[dstIndex + 2] = sourcePixels[srcIndex + 2];
                output[dstIndex + 3] = sourcePixels[srcIndex + 3];
            }
        }

        return output;
    }

    private static byte[] ResizeImageWithAspectRatio(byte[] sourcePixels, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight, out int actualWidth, out int actualHeight, out int offsetX, out int offsetY)
    {
        double sourceAspect = (double)sourceWidth / sourceHeight;
        double targetAspect = (double)targetWidth / targetHeight;

        if (sourceAspect > targetAspect)
        {
            actualWidth = targetWidth;
            actualHeight = (int)(targetWidth / sourceAspect);
            offsetX = 0;
            offsetY = (targetHeight - actualHeight) / 2;
        }
        else
        {
            actualHeight = targetHeight;
            actualWidth = (int)(targetHeight * sourceAspect);
            offsetX = (targetWidth - actualWidth) / 2;
            offsetY = 0;
        }

        var output = new byte[actualWidth * actualHeight * 4];

        for (int y = 0; y < actualHeight; y++)
        {
            for (int x = 0; x < actualWidth; x++)
            {
                int srcX = (x * sourceWidth) / actualWidth;
                int srcY = (y * sourceHeight) / actualHeight;
                
                int srcIndex = (srcY * sourceWidth + srcX) * 4;
                int dstIndex = (y * actualWidth + x) * 4;

                output[dstIndex] = sourcePixels[srcIndex];
                output[dstIndex + 1] = sourcePixels[srcIndex + 1];
                output[dstIndex + 2] = sourcePixels[srcIndex + 2];
                output[dstIndex + 3] = sourcePixels[srcIndex + 3];
            }
        }

        return output;
    }

    public static byte[] ConvertToDisplayBitmap(byte[] indexedData, int width, int height, int colorCount)
    {
        var output = new byte[width * height * 4];

        if (colorCount == 16)
        {
            var palette = GetPalette16Color();
            for (int i = 0; i < indexedData.Length; i++)
            {
                var color = palette[indexedData[i]];
                output[i * 4] = color.B;
                output[i * 4 + 1] = color.G;
                output[i * 4 + 2] = color.R;
                output[i * 4 + 3] = 255;
            }
        }
        else
        {
            for (int i = 0; i < indexedData.Length; i++)
            {
                int value = (indexedData[i] * 255) / (colorCount - 1);
                
                output[i * 4] = (byte)value;
                output[i * 4 + 1] = (byte)value;
                output[i * 4 + 2] = (byte)value;
                output[i * 4 + 3] = 255;
            }
        }

        return output;
    }
}
