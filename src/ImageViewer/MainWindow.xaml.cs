using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ImageConverter;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace ImageViewer;

public class SlideshowImage
{
    public string DisplayName { get; set; } = "";
    public string SizeText { get; set; } = "";
    public string ResolutionText { get; set; } = "";
    public byte[] IndexedData { get; set; } = Array.Empty<byte>();
    public byte[] PackedData { get; set; } = Array.Empty<byte>();
    public int Width { get; set; }
    public int Height { get; set; }
    public int ColorCount { get; set; }
}

public partial class MainWindow : Window
{
    private BitmapSource? loadedImage;
    private byte[]? currentConvertedData;
    private int currentWidth;
    private int currentHeight;
    private int currentColorCount;
    private ObservableCollection<SlideshowImage> slideshowImages = new ObservableCollection<SlideshowImage>();

    public MainWindow()
    {
        InitializeComponent();
        SlideshowListBox.ItemsSource = slideshowImages;
    }

    private void LoadImageButton_Click(object sender, RoutedEventArgs e)
    {
        var openFileDialog = new OpenFileDialog
        {
            Filter = "Image Files|*.png;*.jpg;*.jpeg|PNG Files|*.png|JPEG Files|*.jpg;*.jpeg",
            Title = "Select an Image"
        };

        if (openFileDialog.ShowDialog() == true)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(openFileDialog.FileName);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();

                loadedImage = bitmap;
                ImageDisplay.Source = bitmap;
                ConvertButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading image: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ConvertButton_Click(object sender, RoutedEventArgs e)
    {
        if (loadedImage == null)
            return;

        try
        {
            var mode = GetSelectedConversionMode();
            
            var sourcePixels = GetPixelData(loadedImage);
            
            var convertedData = BitmapConverter.ConvertImage(
                sourcePixels, 
                loadedImage.PixelWidth, 
                loadedImage.PixelHeight, 
                mode, 
                out int outputWidth, 
                out int outputHeight);

            int colorCount = mode switch
            {
                ConversionMode.Size256x256_16Colors => 16,
                ConversionMode.Size512x256_4Colors => 4,
                ConversionMode.Size1024x256_2Colors => 2,
                _ => 16
            };

            currentConvertedData = convertedData;
            currentWidth = outputWidth;
            currentHeight = outputHeight;
            currentColorCount = colorCount;

            var displayPixels = BitmapConverter.ConvertToDisplayBitmap(convertedData, outputWidth, outputHeight, colorCount);
            
            var bitmap = BitmapSource.Create(
                outputWidth, 
                outputHeight, 
                96, 
                96, 
                PixelFormats.Bgra32, 
                null, 
                displayPixels, 
                outputWidth * 4);

            BitmapDisplay.Source = bitmap;
            AddToSlideshowButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error converting image: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private ConversionMode GetSelectedConversionMode()
    {
        if (Option256x16.IsChecked == true)
            return ConversionMode.Size256x256_16Colors;
        if (Option512x4.IsChecked == true)
            return ConversionMode.Size512x256_4Colors;
        if (Option1024x2.IsChecked == true)
            return ConversionMode.Size1024x256_2Colors;
        
        return ConversionMode.Size256x256_16Colors;
    }

    private byte[] GetPixelData(BitmapSource bitmap)
    {
        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        
        var pixels = new byte[width * height * 4];
        converted.CopyPixels(pixels, width * 4, 0);
        
        return pixels;
    }

    private void AddToSlideshowButton_Click(object sender, RoutedEventArgs e)
    {
        if (currentConvertedData == null)
            return;

        var packedData = BitmapConverter.PackPixelsForStorage(currentConvertedData, currentWidth, currentHeight, currentColorCount);

        var slideshowImage = new SlideshowImage
        {
            DisplayName = $"Image {slideshowImages.Count + 1}",
            IndexedData = (byte[])currentConvertedData.Clone(),
            PackedData = packedData,
            Width = currentWidth,
            Height = currentHeight,
            ColorCount = currentColorCount,
            ResolutionText = $"{currentWidth}×{currentHeight}",
            SizeText = $"{(packedData.Length / 1024.0):F2} kB"
        };

        slideshowImages.Add(slideshowImage);
        UpdateTotalStorage();
    }

    private void UpdateTotalStorage()
    {
        double totalBytes = slideshowImages.Sum(img => img.PackedData.Length);
        double totalKB = totalBytes / 1024.0;
        StorageSizeText.Text = $"{totalKB:F2} kB";
    }

    private void MakeSlideshowButton_Click(object sender, RoutedEventArgs e)
    {
        if (slideshowImages.Count == 0)
        {
            MessageBox.Show("No images in slideshow. Add some images first.", "No Images", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var folderDialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Select folder to save slideshow files",
            ShowNewFolderButton = true
        };

        if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            try
            {
                var outputFolder = System.IO.Path.Combine(folderDialog.SelectedPath, "output");
                System.IO.Directory.CreateDirectory(outputFolder);

                var palette = BitmapConverter.GetPalette16Color();

                for (int i = 0; i < slideshowImages.Count; i++)
                {
                    var img = slideshowImages[i];
                    var fileName = $"slide{i + 1:D3}.bin";
                    var filePath = System.IO.Path.Combine(outputFolder, fileName);

                    using (var fs = new System.IO.FileStream(filePath, System.IO.FileMode.Create))
                    using (var writer = new System.IO.BinaryWriter(fs))
                    {
                        // Header: Image type (1 byte)
                        byte imageType = img.ColorCount switch
                        {
                            16 => 1,  // 256x256 at 16 colors
                            4 => 2,   // 512x256 at 4 colors
                            2 => 3,   // 1024x256 at 2 colors
                            _ => 1
                        };
                        writer.Write(imageType);

                        // Header: Color count (1 byte)
                        writer.Write((byte)img.ColorCount);

                        // Header: Color palette (only for 16 color mode)
                        if (img.ColorCount == 16)
                        {
                            for (int c = 0; c < 16; c++)
                            {
                                writer.Write(palette[c].R);
                                writer.Write(palette[c].G);
                                writer.Write(palette[c].B);
                            }
                        }

                        // Write packed pixel data
                        writer.Write(img.PackedData);
                    }
                }

                MessageBox.Show($"Slideshow saved successfully!\n\n{slideshowImages.Count} images saved to:\n{outputFolder}", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving slideshow: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void NewSlideshowMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (slideshowImages.Count > 0)
        {
            var result = MessageBox.Show("This will clear the current slideshow list. Continue?", "New Slideshow", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
                return;
        }

        slideshowImages.Clear();
        UpdateTotalStorage();
    }

    private void AboutMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var aboutWindow = new AboutWindow
        {
            Owner = this
        };
        aboutWindow.ShowDialog();
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Application.Current.Shutdown();
    }
}