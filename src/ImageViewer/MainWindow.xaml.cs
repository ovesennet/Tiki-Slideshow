using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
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

    private byte[] BuildSlideData(SlideshowImage img)
    {
        var palette = BitmapConverter.GetPalette16Color();
        using var ms = new System.IO.MemoryStream();
        using var writer = new System.IO.BinaryWriter(ms);

        byte imageType = img.ColorCount switch
        {
            16 => 1,
            4 => 2,
            2 => 3,
            _ => 1
        };
        writer.Write(imageType);
        writer.Write((byte)img.ColorCount);

        if (img.ColorCount == 16)
        {
            for (int c = 0; c < 16; c++)
            {
                writer.Write(palette[c].R);
                writer.Write(palette[c].G);
                writer.Write(palette[c].B);
            }
        }

        writer.Write(img.PackedData);
        return ms.ToArray();
    }

    private void MakeSlideshowButton_Click(object sender, RoutedEventArgs e)
    {
        if (slideshowImages.Count == 0)
        {
            MessageBox.Show("No images in slideshow. Add some images first.", "No Images", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dskPath = DskPathTextBox.Text;
        if (string.IsNullOrWhiteSpace(dskPath) || !System.IO.File.Exists(dskPath))
        {
            MessageBox.Show("Please select a valid TIKI DSK file first.", "No DSK File", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                var outputFolder = folderDialog.SelectedPath;
                System.IO.Directory.CreateDirectory(outputFolder);

                // Find slides.com relative to DSK file or in known locations
                string? slidesComPath = FindSlidesCom(dskPath);
                if (slidesComPath == null)
                {
                    MessageBox.Show("Could not find slides.com. Please build it first (run build.ps1).",
                        "Missing slides.com", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Build list of files to add to disk
                var diskFiles = new System.Collections.Generic.List<DiskFile>();
                diskFiles.Add(DiskFile.FromPath(slidesComPath));

                for (int i = 0; i < slideshowImages.Count; i++)
                {
                    var slideData = BuildSlideData(slideshowImages[i]);
                    diskFiles.Add(new DiskFile($"SLIDE{i + 1:D3}", "BIN", slideData));
                }

                // Create the DSK
                var outputDskPath = System.IO.Path.Combine(outputFolder, "TIKI Slideshow.dsk");
                var writer = new CpmDiskWriter();
                writer.CreateDisk(dskPath, outputDskPath, diskFiles);

                MessageBox.Show(
                    $"Slideshow created successfully!\n\n{slideshowImages.Count} images written to:\n{outputDskPath}",
                    "Success", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error creating slideshow: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private string? FindSlidesCom(string dskPath)
    {
        // Search relative to DSK file, then up the directory tree
        var searchDirs = new System.Collections.Generic.List<string>();
        var dskDir = System.IO.Path.GetDirectoryName(dskPath);
        if (dskDir != null)
        {
            searchDirs.Add(dskDir);
            var parent = System.IO.Path.GetDirectoryName(dskDir);
            if (parent != null)
            {
                searchDirs.Add(parent);
                searchDirs.Add(System.IO.Path.Combine(parent, "tiki", "build"));
            }
        }

        // Also search relative to the executable
        var exeDir = AppContext.BaseDirectory;
        searchDirs.Add(exeDir);
        // Walk up from bin/Debug/net9.0-windows to project root
        var projectRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(exeDir, "..", "..", "..", "..", ".."));
        searchDirs.Add(System.IO.Path.Combine(projectRoot, "tiki", "build"));

        foreach (var dir in searchDirs)
        {
            var path = System.IO.Path.Combine(dir, "slides.com");
            if (System.IO.File.Exists(path))
                return path;
        }

        return null;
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

    private void SelectDskButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select TIKI-100 DSK file",
            Filter = "DSK files (*.dsk)|*.dsk|All files (*.*)|*.*",
            DefaultExt = ".dsk"
        };

        if (dialog.ShowDialog() == true)
        {
            DskPathTextBox.Text = dialog.FileName;
        }
    }
}