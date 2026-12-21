#if WINDOWS
using Microsoft.Maui.Handlers;
using global::Barkoder.Windows;
using global::Barkoder.Windows.Config;
using global::Barkoder.Windows.Decoder;
using global::Barkoder.Windows.Models;
using global::Barkoder.Windows.Camera;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Reflection;
using Plugin.Maui.Barkoder.Handlers;
using Plugin.Maui.Barkoder.Interfaces;
using Microsoft.UI.Xaml.Media.Imaging;
using global::Barkoder.Windows.UI;

using CommonBarkoderResolution = Plugin.Maui.Barkoder.Enums.BarkoderResolution;
using WinBarkoderResolution = global::Barkoder.Windows.Models.BarkoderResolution;

using CommonARMode = Plugin.Maui.Barkoder.Enums.BarkoderARMode;
using WinARMode = global::Barkoder.Windows.Models.BarkoderARMode;

using CommonARHeaderShowMode = Plugin.Maui.Barkoder.Enums.BarkoderARHeaderShowMode;
using WinARHeaderShowMode = global::Barkoder.Windows.Models.BarkoderARHeaderShowMode;

using CommonARLocationType = Plugin.Maui.Barkoder.Enums.BarkoderARLocationType;
using WinARLocationType = global::Barkoder.Windows.Models.BarkoderARLocationType;
using CommonRoiCenterMark = Plugin.Maui.Barkoder.Enums.BarkoderRoiCenterMark;
using WinRoiCenterMark = global::Barkoder.Windows.Models.BarkoderRoiCenterMark;

using CommonAROverlayRefresh = Plugin.Maui.Barkoder.Enums.BarkoderAROverlayRefresh;
using WinAROverlayRefresh = global::Barkoder.Windows.Models.BarkoderAROverlayRefresh;

using CommonBarkoderCameraPosition = Plugin.Maui.Barkoder.Enums.BarkoderCameraPosition;
using WinBarkoderCameraPosition = global::Barkoder.Windows.Models.BarkoderCameraPosition;

using CommonDecodingSpeed = Plugin.Maui.Barkoder.Enums.DecodingSpeed;
using WinDecodingSpeed = global::Barkoder.Windows.Models.DecodingSpeed;

using CommonFormattingType = Plugin.Maui.Barkoder.Enums.FormattingType;
using WinFormattingType = global::Barkoder.Windows.Models.FormattingType;

using CommonMsiChecksumType = Plugin.Maui.Barkoder.Enums.MsiChecksumType;
using WinMsiChecksumType = global::Barkoder.Windows.Models.MsiChecksumType;

using CommonCode11ChecksumType = Plugin.Maui.Barkoder.Enums.Code11ChecksumType;
using WinCode11ChecksumType = global::Barkoder.Windows.Models.Code11ChecksumType;

using CommonCode39ChecksumType = Plugin.Maui.Barkoder.Enums.Code39ChecksumType;
using WinCode39ChecksumType = global::Barkoder.Windows.Models.Code39ChecksumType;

using PluginBarcodeResult = Plugin.Maui.Barkoder.Handlers.BarcodeResult;
using PluginImageData = Plugin.Maui.Barkoder.Handlers.ImageData;
using PluginBarcodeLocation = Plugin.Maui.Barkoder.Handlers.BarcodeLocation;
using PluginBarcodePoint = Plugin.Maui.Barkoder.Handlers.BarcodePoint;

using WinBarcodeResult = global::Barkoder.Windows.Models.BarcodeResult;
using WinDecoderType = global::Barkoder.Windows.Models.DecoderType;
using WinBarkoderView = global::Barkoder.Windows.BarkoderView;
using PluginScanLayoutState = Plugin.Maui.Barkoder.Handlers.ScanLayoutState;
using WinScanLayoutState = global::Barkoder.Windows.Models.ScanLayoutState;
using WinScanLayoutAcceptState = global::Barkoder.Windows.Models.ScanLayoutAcceptState;
using WinXaml = Microsoft.UI.Xaml;

namespace Plugin.Maui.Barkoder.Controls;

public partial class BarkoderViewHandler : ViewHandler<BarkoderView, Microsoft.UI.Xaml.FrameworkElement>
{
    private WinBarkoderView? _winBarkoderView;
    private BarkoderConfig? _config;
    private string? _licenseKeyInUse;
    private Microsoft.UI.Xaml.Controls.Image? _previewImage;
    // The platform view: the preview, with the scan layout's buttons over it
    private Microsoft.UI.Xaml.Controls.Grid? _rootGrid;
    private WriteableBitmap? _bitmap;
    private int _bitmapWidth;
    private int _bitmapHeight;
    private long _lastPreviewTick;
    private double _viewWidth;
    private double _viewHeight;

    /// <summary>
    /// Push the current _config to the native decoder so settings take effect during live scanning.
    /// </summary>
    private void ApplyConfigLive()
    {
        if (_winBarkoderView != null && _config != null)
        {
            _winBarkoderView.Config = _config;
        }
    }

    /// <summary>
    /// Clear the camera preview to black.
    /// </summary>
    private void ClearPreviewToBlack()
    {
        if (_previewImage == null) return;
        _previewImage.DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                _previewImage.Source = null;
                _bitmap = null;
                _bitmapWidth = 0;
                _bitmapHeight = 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] ClearPreviewToBlack error: {ex.Message}");
            }
        });
    }

    protected override Microsoft.UI.Xaml.FrameworkElement CreatePlatformView()
    {
        var grid = new Microsoft.UI.Xaml.Controls.Grid();
        _rootGrid = grid;
        _previewImage = new Microsoft.UI.Xaml.Controls.Image
        {
            Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
            HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center,
            VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center
        };
        grid.Children.Add(_previewImage);

        // Clip the grid to its bounds so the camera image is cropped, not stretched
        // Also track view dimensions for ROI coordinate mapping
        grid.SizeChanged += (s, e) =>
        {
            _viewWidth = e.NewSize.Width;
            _viewHeight = e.NewSize.Height;
            // The SDK maps the region of interest (percent of the view) to the part of the frame shown, for the
            // decoder and the overlay, and sizes the AR tap targets
            _winBarkoderView?.SetPreviewViewport(_viewWidth, _viewHeight);
            grid.Clip = new Microsoft.UI.Xaml.Media.RectangleGeometry
            {
                Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height)
            };
        };

        // Handle taps for AR barcode selection; double taps freeze (ARConfig.DoubleTapToFreezeEnabled)
        grid.Tapped += OnGridTapped;
        grid.DoubleTapped += OnGridDoubleTapped;
        grid.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            Microsoft.UI.Colors.Transparent); // Needed for hit testing

        // Configured before the platform view was made: the buttons go over the preview now
        if (_scanLayoutButtons != null)
        {
            (_scanLayoutButtons.Panel.Parent as Microsoft.UI.Xaml.Controls.Panel)?.Children.Remove(_scanLayoutButtons.Panel);
            grid.Children.Add(_scanLayoutButtons.Panel);
        }

        return grid;
    }

    private void OnGridTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        if (_winBarkoderView == null || _config?.ARConfig.ARMode == WinARMode.Off)
            return;

        var arMode = _config?.ARConfig.ARMode;
        const int matchFilterModeValue = 4;
        if (arMode == WinARMode.NonInteractive || (int?)arMode == matchFilterModeValue)
            return;

        if (!TryTapToFrame(sender, e.GetPosition(_previewImage), out float frameX, out float frameY))
            return;

        try
        {
            _winBarkoderView.ARToggleSelectionAt(frameX, frameY);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Barkoder] ARToggleSelectionAt error: {ex.Message}");
        }
    }

    /// <summary>A point on the preview (its own coordinates) in frame pixels: the preview fills the view (UniformToFill).</summary>
    private bool TryTapToFrame(object sender, Windows.Foundation.Point position, out float frameX, out float frameY)
    {
        frameX = frameY = 0;
        if (sender is not Microsoft.UI.Xaml.Controls.Grid || _previewImage == null || _winBarkoderView == null)
            return false;

        float tapX = (float)position.X;
        float tapY = (float)position.Y;

        // Convert view coordinates to frame pixel coordinates
        float viewWidth = (float)_previewImage.ActualWidth;
        float viewHeight = (float)_previewImage.ActualHeight;
        int frameW = _winBarkoderView.LastFrameWidth;
        int frameH = _winBarkoderView.LastFrameHeight;

        if (viewWidth <= 0 || viewHeight <= 0 || frameW <= 0 || frameH <= 0)
            return false;

        // Compute mapping for UniformToFill (account for cropping)
        float scale = Math.Max(viewWidth / frameW, viewHeight / frameH);
        float visibleW = viewWidth / scale;
        float visibleH = viewHeight / scale;
        float cropX = (frameW - visibleW) / 2f;
        float cropY = (frameH - visibleH) / 2f;
        frameX = Math.Clamp(cropX + tapX / viewWidth * visibleW, 0, frameW - 1);
        frameY = Math.Clamp(cropY + tapY / viewHeight * visibleH, 0, frameH - 1);
        return true;
    }

    private void OnGridDoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
    {
        if (_winBarkoderView == null || _previewImage == null)
            return;
        if (!TryTapToFrame(sender, e.GetPosition(_previewImage), out float frameX, out float frameY))
            return;
        try
        {
            _winBarkoderView.HandleARDoubleTap(frameX, frameY);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Barkoder] HandleARDoubleTap error: {ex.Message}");
        }
    }

    private void RenderFrame(byte[] bgra8Data, int width, int height)
    {
        if (_previewImage == null) return;

        // Throttle to ~30fps
        var now = Environment.TickCount64;
        if (now - _lastPreviewTick < 33) return;
        _lastPreviewTick = now;

        // Get overlay data (ROI, locations, AR) from the Windows SDK. Its region of interest is in percent of the frame
        // already (the SDK maps the view's to the part of the frame shown: SetPreviewViewport)
        var overlay = _winBarkoderView?.BuildOverlay();

        // Frozen (AR double tap, FreezeScanning): the frozen frame stays on the screen, its boxes drawn on it
        if (_winBarkoderView?.FrozenFrame is { } frozen && frozen.Width == width && frozen.Height == height)
            bgra8Data = frozen.Data;

        var pixels = CameraPreviewHandler.ApplyOverlay(bgra8Data, width, height, overlay);

        // Must run on UI thread
        _previewImage.DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (_bitmap == null || _bitmapWidth != width || _bitmapHeight != height)
                {
                    _bitmapWidth = width;
                    _bitmapHeight = height;
                    _bitmap = new WriteableBitmap(width, height);
                    _previewImage.Source = _bitmap;
                }

                using var stream = _bitmap.PixelBuffer.AsStream();
                stream.Position = 0;
                stream.Write(pixels, 0, Math.Min(pixels.Length, width * height * 4));
                _bitmap.Invalidate();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] RenderFrame error: {ex.Message}");
            }
        });
    }

    public float GetCurrentZoomFactor()
    {
        return _winBarkoderView?.GetCurrentZoomFactor() ?? -1f;
    }

    private void EnsureBarkoderView()
    {
        if (_winBarkoderView == null)
        {
            _winBarkoderView = new global::Barkoder.Windows.BarkoderView();
            _winBarkoderView.SetPreviewViewport(_viewWidth, _viewHeight);
            _winBarkoderView.ScanLayoutStateChanged += OnWinScanLayoutStateChanged;
            _winBarkoderView.ScanLayoutActiveChanged += OnWinScanLayoutActiveChanged;
        }
    }

    // One camera provider for the view: a new one on every start would leave the old one holding the camera (and
    // the SDK's camera calls on one that never opened), and lose the camera chosen by ID
    private void EnsureCameraProvider()
    {
        EnsureBarkoderView();
        if (_winBarkoderView!.CameraProvider == null)
            _winBarkoderView.SetCameraProvider(new MediaCaptureCameraProvider());
    }

    private void EnsureConfig(BarkoderView view)
    {
        if (_config == null && !string.IsNullOrEmpty(view.EffectiveLicenseKey))
        {
            _config = new BarkoderConfig(view.EffectiveLicenseKey);
            EnsureBarkoderView();
            _winBarkoderView!.Config = _config;
        }
    }

    // ---- Property Mappers ----

    private static void MapLicenseKey(BarkoderViewHandler handler, BarkoderView view)
    {
        // the effective key (1092): the view's own, else the app's from UseBarkoder; an empty one is skipped, and the
        // same key mapped again does not set the SDK up again
        var licenseKey = view.EffectiveLicenseKey;
        if (!string.IsNullOrEmpty(licenseKey) && !(licenseKey == handler._licenseKeyInUse && handler._config != null))
        {
            handler._licenseKeyInUse = licenseKey;
            handler._config = new BarkoderConfig(licenseKey);
            handler.EnsureBarkoderView();
            handler._winBarkoderView!.Config = handler._config;

            // Set DeviceId now that config is initialized
            try
            {
                view.DeviceId = handler._winBarkoderView.GetDeviceId() ?? "";
            }
            catch (Exception ex)
            {
                System.Console.WriteLine($"DeviceId error: {ex.Message}");
            }
        }
    }

    private static void MapRegionOfInterestVisible(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            handler._config.RegionOfInterestVisible = true;
        }
    }

    private static void MapIsFlashAvailable(BarkoderViewHandler handler, BarkoderView view) { }

    private static void MapMaxZoomFactor(BarkoderViewHandler handler, BarkoderView view) { }

    private static void MapInitCameraProperties(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.EnsureBarkoderView();
        handler._winBarkoderView?.IsFlashAvailable((available) =>
        {
            view.IsFlashAvailable = available;
        });
        handler._winBarkoderView?.GetMaxZoomFactor((maxZoom) =>
        {
            view.MaxZoomFactor = maxZoom;
        });
    }

    private static void MapRoiLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.RoiLineColorHex = handler._config.RoiLineColor;
        }
    }

    private static void MapLocationLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.LocationLineColorHex = handler._config.LocationLineColor;
        }
    }

    private static void MapARNonSelectedLocationLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARNonSelectedLocationLineColorHex = handler._config.ARConfig.NonSelectedLocationColor;
        }
    }

    private static void MapARImageResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARImageResultEnabled = handler._config.ARConfig.ImageResultEnabled;
        }
    }

    private static void MapARBarcodeThumbnailOnResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARBarcodeThumbnailOnResultEnabled = handler._config.ARConfig.BarcodeThumbnailOnResult;
        }
    }

    private static void MapARSelectedLocationLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARSelectedLocationLineColorHex = handler._config.ARConfig.SelectedLocationColor;
        }
    }

    private static void MapARSelectedHeaderTextColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARSelectedHeaderTextColorHex = handler._config.ARConfig.HeaderTextColorSelected;
        }
    }

    private static void MapARNonSelectedHeaderTextColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARNonSelectedHeaderTextColorHex = handler._config.ARConfig.HeaderTextColorNonSelected;
        }
    }

    private static void MapRoiOverlayBackgroundColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config == null)
        {
            return;
        }

        // A color the app gave goes to the SDK; otherwise the view takes the SDK's own, as on Android and iOS
        if (view.IsSet(BarkoderView.RoiOverlayBackgroundColorHexProperty) && !string.IsNullOrEmpty(view.RoiOverlayBackgroundColorHex))
        {
            handler._config.RoiOverlayBackgroundColor = NormalizeHexColor(view.RoiOverlayBackgroundColorHex);
        }
        else
        {
            view.RoiOverlayBackgroundColorHex = handler._config.RoiOverlayBackgroundColor;
        }
    }

    private static void MapEncodingCharacterSet(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.EncodingCharacterSet = handler._config.DecoderConfig.EncodingCharacterSet;
        }
    }

    private static void MapARHeaderTextFormat(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARHeaderTextFormat = handler._config.ARConfig.HeaderTextFormat;
        }
    }

    private static void MapLocationLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.LocationLineWidth = handler._config.LocationLineWidth;
        }
    }

    private static void MapRoiLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.RoiLineWidth = handler._config.RoiLineWidth;
        }
    }

    private static void MapARSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARSelectedLocationLineWidth = handler._config.ARConfig.SelectedLocationLineWidth;
        }
    }

    private static void MapARNonSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARNonSelectedLocationLineWidth = handler._config.ARConfig.NonSelectedLocationLineWidth;
        }
    }

    private static void MapARLocationTransitionSpeed(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARLocationTransitionSpeed = handler._config.ARConfig.LocationTransitionSpeed;
        }
    }

    private static void MapImageResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ImageResultEnabled = handler._config.ImageResultEnabled;
        }
    }

    private static void MapLocationInImageResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.LocationInImageResultEnabled = handler._config.LocationInImageResultEnabled;
        }
    }

    private static void MapLocationInPreviewEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.LocationInPreviewEnabled = handler._config.LocationInPreviewEnabled;
        }
    }

    private static void MapPinchToZoomEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.PinchToZoomEnabled = handler._config.PinchToZoomEnabled;
        }
    }

    private static void MapBeepOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.BeepOnSuccessEnabled = handler._config.BeepOnSuccessEnabled;
        }
    }

    private static void MapVibrateOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.VibrateOnSuccessEnabled = handler._config.VibrateOnSuccessEnabled;
        }
    }

    private static void MapCloseSessionOnResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            handler._config.CloseSessionOnResultEnabled = view.CloseSessionOnResultEnabled;
        }
    }

    private static void MapARContinueScanningOnLimit(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARContinueScanningOnLimit = handler._config.ARConfig.ContinueScanningOnLimit;
        }
    }

    private static void MapAREmitResultsAtSessionEndOnly(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.AREmitResultsAtSessionEndOnly = handler._config.ARConfig.EmitResultsAtSessionEndOnly;
        }
    }

    private static void MapVersion(BarkoderViewHandler handler, BarkoderView view)
    {
        view.Version = "Windows-1.0.0";
    }

    private static void MapLibVersion(BarkoderViewHandler handler, BarkoderView view)
    {
        view.LibVersion = global::Barkoder.Windows.BarkoderView.GetLibVersion();
    }

    private static void MapDeviceId(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._winBarkoderView != null)
        {
            try
            {
                view.DeviceId = handler._winBarkoderView.GetDeviceId() ?? "";
            }
            catch (Exception ex)
            {
                System.Console.WriteLine($"MapDeviceId error: {ex.Message}");
                view.DeviceId = "";
            }
        }
    }

    private static void MapBarkoderResolution(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.BarkoderResolution = handler._config.BarkoderResolution switch
            {
                WinBarkoderResolution.HD => CommonBarkoderResolution.HD,
                WinBarkoderResolution.FHD => CommonBarkoderResolution.FHD,
                WinBarkoderResolution.UHD => CommonBarkoderResolution.UHD,
                _ => CommonBarkoderResolution.HD
            };
        }
    }

    private static void MapBarkoderARMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            var mode = (int)handler._config.ARConfig.ARMode;
            view.BarkoderARMode = mode switch
            {
                0 => CommonARMode.OFF,
                1 => CommonARMode.InteractiveDisabled,
                2 => CommonARMode.InteractiveEnabled,
                3 => CommonARMode.NonInteractive,
                4 => CommonARMode.MatchFilter,
                _ => CommonARMode.OFF
            };
        }
    }

    private static void MapBarkoderARHeaderShowMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.BarkoderARHeaderShowMode = handler._config.ARConfig.HeaderShowMode switch
            {
                WinARHeaderShowMode.Never => CommonARHeaderShowMode.NEVER,
                WinARHeaderShowMode.Always => CommonARHeaderShowMode.ALWAYS,
                WinARHeaderShowMode.OnSelected => CommonARHeaderShowMode.ONSELECTED,
                _ => CommonARHeaderShowMode.NEVER
            };
        }
    }

    private static void MapBarkoderARLocationType(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.BarkoderARLocationType = handler._config.ARConfig.LocationType switch
            {
                WinARLocationType.None => CommonARLocationType.NONE,
                WinARLocationType.Tight => CommonARLocationType.TIGHT,
                WinARLocationType.BoundingBox => CommonARLocationType.BOUNDINGBOX,
                _ => CommonARLocationType.NONE
            };
        }
    }

    private static void MapDecodingSpeed(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.DecodingSpeed = handler._config.DecoderConfig.DecodingSpeed switch
            {
                WinDecodingSpeed.Fast => CommonDecodingSpeed.Fast,
                WinDecodingSpeed.Normal => CommonDecodingSpeed.Normal,
                WinDecodingSpeed.Slow => CommonDecodingSpeed.Slow,
                WinDecodingSpeed.Rigorous => CommonDecodingSpeed.Rigorous,
                _ => CommonDecodingSpeed.Normal
            };
        }
    }

    private static void MapBarkoderRoiCenterMark(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.BarkoderRoiCenterMark = handler._config.DecoderConfig.RoiCenterMark switch
            {
                WinRoiCenterMark.None => CommonRoiCenterMark.NONE,
                WinRoiCenterMark.Point => CommonRoiCenterMark.POINT,
                WinRoiCenterMark.Crosshair => CommonRoiCenterMark.CROSSHAIR,
                _ => CommonRoiCenterMark.NONE
            };
        }
    }

    private static void MapFormattingType(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.FormattingType = ((int)handler._config.DecoderConfig.Formatting) switch
            {
                0 => CommonFormattingType.Disabled,
                1 => CommonFormattingType.Automatic,
                2 => CommonFormattingType.GS1,
                3 => CommonFormattingType.AAMVA,
                4 => CommonFormattingType.SADL,
                5 => CommonFormattingType.BCBP,
                _ => CommonFormattingType.Automatic
            };
        }
    }

    private static void MapCode39ChecksumType(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.Code39ChecksumType = handler._config.DecoderConfig.Code39Checksum switch
            {
                WinCode39ChecksumType.Disabled => CommonCode39ChecksumType.Disabled,
                WinCode39ChecksumType.Enabled => CommonCode39ChecksumType.Enabled,
                _ => CommonCode39ChecksumType.Disabled
            };
        }
    }

    private static void MapCode11ChecksumType(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.Code11ChecksumType = handler._config.DecoderConfig.Code11Checksum switch
            {
                WinCode11ChecksumType.Disabled => CommonCode11ChecksumType.Disabled,
                WinCode11ChecksumType.Single => CommonCode11ChecksumType.Single,
                WinCode11ChecksumType.Double => CommonCode11ChecksumType.Double,
                _ => CommonCode11ChecksumType.Disabled
            };
        }
    }

    private static void MapMsiChecksumType(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.MsiChecksumType = handler._config.DecoderConfig.MsiChecksum switch
            {
                WinMsiChecksumType.Disabled => CommonMsiChecksumType.Disabled,
                WinMsiChecksumType.Mod10 => CommonMsiChecksumType.Mod10,
                WinMsiChecksumType.Mod11 => CommonMsiChecksumType.Mod11,
                WinMsiChecksumType.Mod1010 => CommonMsiChecksumType.Mod1010,
                WinMsiChecksumType.Mod1110 => CommonMsiChecksumType.Mod1110,
                WinMsiChecksumType.Mod11IBM => CommonMsiChecksumType.Mod11IBM,
                WinMsiChecksumType.Mod1110IBM => CommonMsiChecksumType.Mod1110IBM,
                _ => CommonMsiChecksumType.Disabled
            };
        }
    }

    private static void MapIdDocumentMasterChecksumEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config?.DecoderConfig.IdDocumentMasterChecksum is bool enabled)
            view.IsIdDocumentMasterChecksumEnabled = enabled;
    }

    private static void MapDatamatrixDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.DatamatrixDpmModeEnabled = handler._config.DecoderConfig.DataMatrixDpmMode != 0;
        }
    }

    private static void MapQRDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.QRDpmModeEnabled = handler._config.DecoderConfig.QrDpmMode != 0;
        }
    }

    private static void MapQRMicroDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.QRMIcroDpmModeEnabled = handler._config.DecoderConfig.QrMicroDpmMode != 0;
        }
    }

    private static void MapUpcEanDeblurEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.UpcEanDeblurEnabled = handler._config.DecoderConfig.UpcEanDeblur;
        }
    }

    private static void MapEnableMisshaped1DEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.EnableMisshaped1DEnabled = handler._config.DecoderConfig.EnableMisshaped1D;
        }
    }

    private static void MapBarcodeThumbnailOnResultEnabledProperty(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.BarcodeThumbnailOnResultEnabled = handler._config.BarcodeThumbnailOnResult;
        }
    }

    private static void MapMaximumResultsCount(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.MaximumResultsCount = handler._config.DecoderConfig.MaximumResultsCount;
        }
    }

    private static void MapARResultLimit(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARResultLimit = handler._config.ARConfig.ResultLimit;
        }
    }

    private static void MapResultDisappearanceDelayMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ResultDisappearanceDelayMs = handler._config.ARConfig.ResultDisappearanceDelayMs;
        }
    }

    private static void MapARHeaderVerticalTextMargin(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.HeaderARVerticalTextMargin = handler._config.ARConfig.HeaderVerticalTextMargin;
        }
    }

    private static void MapARHeaderHorizontalTextMargin(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.HeaderARHorizontalTextMargin = handler._config.ARConfig.HeaderHorizontalTextMargin;
        }
    }

    private static void MapARHeaderHeight(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARHeaderHeight = handler._config.ARConfig.HeaderHeight;
        }
    }

    private static void MapARHeaderMaxTextHeight(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARHeaderMaxTextHeight = handler._config.ARConfig.HeaderMaxTextHeight;
        }
    }

    private static void MapARHeaderMinTextHeight(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARHeaderMinTextHeight = handler._config.ARConfig.HeaderMinTextHeight;
        }
    }

    private static void MapDuplicatesDelayMs(BarkoderViewHandler handler, BarkoderView view)
    {
    }

    private static void MapScanningIndicatorAlwaysVisibleEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ScanningIndicatorAlwaysVisibleEnabled = handler._config.ScanningIndicatorAlwaysVisible;
        }
    }

    private static void MapScanningIndicatorAnimationMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ScanningIndicatorAnimationMode = (int)handler._config.ScanningIndicatorAnimation;
        }
    }

    private static void MapScanningIndicatorColor(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ScanningIndicatorLineColorHex = handler._config.ScanningIndicatorColor;
        }
    }

    private static void MapScanningIndicatorWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ScanningIndicatorLineWidth = handler._config.ScanningIndicatorWidth;
        }
    }

    private static void MapEnableComposite(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.EnableComposite = handler._config.DecoderConfig.CompositeCodesEnabled ? 1 : 0;
        }
    }

    private static void MapVINRestrictionsEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.VINRestrictionsEnabled = handler._config.DecoderConfig.EnableVINRestrictions;
        }
    }

    private static void MapARDoubleTapToFreezeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARDoubleTapToFreezeEnabled = handler._config.ARConfig.DoubleTapToFreezeEnabled;
        }
    }

    private static void MapARReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            SetBoolPropertyIfAvailable(handler._config.ARConfig, "ReturnOnlyMatchedResults", view.ARReturnOnlyMatchedResults);
        }
    }

    private static void MapARDisplayOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.ARDisplayOnlyMatchedResults = GetBoolProperty(handler._config.ARConfig, "DisplayOnlyMatchedResults", false);
        }
    }

    private static void MapDecoderMatchFilter(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.DecoderMatchFilter = GetStringProperty(handler._config.DecoderConfig, "MatchFilter", string.Empty);
        }
    }

    private static void MapDecoderReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.DecoderReturnOnlyMatchedResults = GetBoolProperty(handler._config.DecoderConfig, "ReturnOnlyMatchedResults", false);
        }
    }

    private static void MapThresholdBetweenDuplicatesScans(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            handler._config.ThresholdBetweenDuplicatesScans = view.ThresholdBetweenDuplicatesScans;
        }
    }

    private static void MapPowerSavingMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            view.PowerSavingMode = handler._config.PowerSavingMode;
        }
    }

    private static void MapRegionOfInterest(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
        {
            var roi = view.RegionOfInterest;
            try
            {
                handler._config.SetRegionOfInterest(roi.Item1, roi.Item2, roi.Item3, roi.Item4);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] MapRegionOfInterest ignored invalid ROI {roi}: {ex.Message}");
            }
        }
    }

    // ---- Command Mappers ----

    private static void MapStartCamera(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.EnsureBarkoderView();
        handler.EnsureConfig(view);
        if (handler._winBarkoderView != null)
        {
            handler.EnsureCameraProvider();
            handler._winBarkoderView.SetPreviewFramesCallback((frameData, width, height) =>
            {
                handler.RenderFrame(frameData, width, height);
            });
            _ = handler._winBarkoderView.StartCameraAsync();
        }
    }

    private static void MapStartScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is IBarkoderDelegate barkoderDelegate)
        {
            handler.EnsureBarkoderView();
            handler.EnsureConfig(view);
            if (handler._winBarkoderView != null && handler._config != null)
            {
                System.Diagnostics.Debug.WriteLine("[Barkoder] MapStartScanning: starting...");

                // Re-apply config so the native decoder picks up all enabled barcode types
                // (settings like SetBarcodeTypeEnabled are applied to _config after initial creation)
                handler._winBarkoderView.Config = handler._config;

                handler.EnsureCameraProvider();

                // Set preview frames callback to render camera feed into the platform Image
                handler._winBarkoderView.SetPreviewFramesCallback((frameData, width, height) =>
                {
                    handler.RenderFrame(frameData, width, height);
                });

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await handler._winBarkoderView.StartScanning((results, thumbnails, resultImage) =>
                        {
                            System.Diagnostics.Debug.WriteLine($"[Barkoder] Got {results?.Length ?? 0} results");
                            MainThread.BeginInvokeOnMainThread(() =>
                            {
                                var pluginResults = ConvertResults(results);
                                var pluginThumbnails = thumbnails ?? Array.Empty<ImageSource>();
                                barkoderDelegate.DidFinishScanning(pluginResults, pluginThumbnails, resultImage);
                            });
                        });
                        System.Diagnostics.Debug.WriteLine("[Barkoder] StartScanning completed successfully");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Barkoder] StartScanning FAILED: {ex}");
                        MainThread.BeginInvokeOnMainThread(async () =>
                        {
                            await Application.Current!.MainPage!.DisplayAlert(
                                "Barkoder Error",
                                $"Failed to start scanning: {ex.Message}",
                                "OK");
                        });
                    }
                });
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] MapStartScanning: winBarkoderView={handler._winBarkoderView != null}, config={handler._config != null}");
            }
        }
        else
        {
            System.Diagnostics.Debug.WriteLine($"[Barkoder] MapStartScanning: arg3 is not IBarkoderDelegate, arg3={arg3?.GetType().Name ?? "null"}");
        }
    }

    private static void MapScanImage(BarkoderViewHandler handler, BarkoderView view, object? arg)
    {
        var arguments = (dynamic)arg;
        string base64Image = arguments.base64Image;
        IBarkoderDelegate barkoderDelegate = arguments.barkoderDelegate;

        handler.EnsureBarkoderView();
        handler.EnsureConfig(view);

        if (handler._config != null && !string.IsNullOrEmpty(base64Image))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    // Decode the image to raw BGRA8 pixels
                    var (bgra8, width, height) = await DecodeBase64ToBgra8Async(base64Image);

                    // Call ScanImage on the main thread so it captures a valid
                    // SynchronizationContext — otherwise DeliverScanImageResults
                    // falls through to the null-context branch that discards
                    // thumbnails and resultImage.
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        try
                        {
                            await global::Barkoder.Windows.BarkoderView.ScanImage(bgra8, width, height, handler._config,
                                (results, thumbnails, resultImage) =>
                                {
                                    var pluginResults = ConvertResults(results);
                                    var pluginThumbnails = thumbnails ?? Array.Empty<ImageSource>();
                                    barkoderDelegate.DidFinishScanning(pluginResults, pluginThumbnails, resultImage);
                                });
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage error: {ex.Message}");
                            barkoderDelegate.DidFinishScanning(Array.Empty<PluginBarcodeResult>(), Array.Empty<ImageSource>(), null);
                        }
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage error: {ex.Message}");
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        barkoderDelegate.DidFinishScanning(Array.Empty<PluginBarcodeResult>(), Array.Empty<ImageSource>(), null);
                    });
                }
            });
        }
    }

    /// <summary>
    /// A base64 JPEG / PNG (or any format Windows decodes) as BGRA8 pixels, upright (its EXIF rotation applied).
    /// </summary>
    private static async Task<(byte[] Bgra8, int Width, int Height)> DecodeBase64ToBgra8Async(string base64Image)
    {
        byte[] imageBytes = Convert.FromBase64String(base64Image);
        using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        await stream.WriteAsync(imageBytes.AsBuffer());
        stream.Seek(0);

        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        var pixelData = await decoder.GetPixelDataAsync(
            Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
            Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
            new Windows.Graphics.Imaging.BitmapTransform(),
            Windows.Graphics.Imaging.ExifOrientationMode.RespectExifOrientation,
            Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
        // With the EXIF rotation applied, the pixels are the oriented image's
        return (pixelData.DetachPixelData(), (int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight);
    }

    private static void MapStopScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (handler._winBarkoderView != null)
        {
            _ = Task.Run(async () =>
            {
                await handler._winBarkoderView.StopScanning();
                handler.ClearPreviewToBlack();
            });
        }
    }

    private static void MapSelectVisibleBarcodes(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // AR with tracking: every barcode shown now is selected (up to the result limit)
        handler._winBarkoderView?.SelectVisibleBarcodes();
    }

    private static void MapConfigureCloseButton(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Button configuration is UI-level; Windows SDK handles this differently
    }

    private static void MapConfigureFlashButton(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Button configuration is UI-level; Windows SDK handles this differently
    }

    private static void MapConfigureZoomButton(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Button configuration is UI-level; Windows SDK handles this differently
    }

    private static void MapCaptureImage(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (handler._winBarkoderView != null)
        {
            _ = handler._winBarkoderView.CaptureImageAsync();
        }
    }

    private static void MapPauseScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (handler._winBarkoderView != null)
        {
            _ = handler._winBarkoderView.PauseScanning();
        }
    }

    private static void MapFreezeScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler._winBarkoderView?.FreezeScanning();
    }

    private static void MapUnfreezeScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler._winBarkoderView?.UnfreezeScanning();
    }

    private static void MapResetARCache(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler._winBarkoderView?.ResetARSession();
    }

    private static void MapFlashEnable(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler._winBarkoderView?.SetFlashEnabled(enabled);
        }
    }

    private static void MapSetZoomFactor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is float zoomFactor)
        {
            handler._winBarkoderView?.SetZoomFactor(zoomFactor);
        }
    }

    private static void MapSetPinchToZoomEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.PinchToZoomEnabled = enabled;
        }
    }

    private static void MapSetRegionOfInterestVisible(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool visible && handler._config != null)
        {
            handler._config.RegionOfInterestVisible = visible;
        }
    }

    private static void MapSetRoiLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (AsFloat(arg3) is float width && handler._config != null)
        {
            handler._config.RoiLineWidth = width;
        }
    }

    private static void MapSetVibrateOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.VibrateOnSuccessEnabled = enabled;
        }
    }

    private static void MapSetBeepOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.BeepOnSuccessEnabled = enabled;
        }
    }

    private static void MapSetLocationInImageResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.LocationInImageResultEnabled = enabled;
        }
    }

    private static void MapSetLocationInPreviewEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.LocationInPreviewEnabled = enabled;
        }
    }

    private static void MapSetImageResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ImageResultEnabled = enabled;
        }
    }

    private static void MapSetCloseSessionOnResult(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.CloseSessionOnResultEnabled = enabled;
            handler.RefreshScanLayoutButtons();
        }
    }

    private static void MapSetARContinueScanningOnLimit(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ARConfig.ContinueScanningOnLimit = enabled;
        }
    }

    private static void MapSetAREmitResultsAtSessionEndOnly(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ARConfig.EmitResultsAtSessionEndOnly = enabled;
        }
    }

    private static void MapSetRoiLineColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.RoiLineColor = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetLocationLineColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.LocationLineColor = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetARNonSelectedLocationColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.ARConfig.NonSelectedLocationColor = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetARImageResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ARConfig.ImageResultEnabled = enabled;
        }
    }

    private static void MapSetARBarcodeThumbnailOnResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ARConfig.BarcodeThumbnailOnResult = enabled;
        }
    }

    private static void MapSetARSelectedLocationColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.ARConfig.SelectedLocationColor = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetARSelectedHeaderTextColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.ARConfig.HeaderTextColorSelected = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetARNonSelectedHeaderTextColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.ARConfig.HeaderTextColorNonSelected = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetARSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double width && handler._config != null)
        {
            handler._config.ARConfig.SelectedLocationLineWidth = (float)width;
        }
    }

    private static void MapSetARNonSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double width && handler._config != null)
        {
            handler._config.ARConfig.NonSelectedLocationLineWidth = (float)width;
        }
    }

    private static void MapSetARLocationTransitionSpeed(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double speed && handler._config != null)
        {
            handler._config.ARConfig.LocationTransitionSpeed = (float)speed;
        }
    }

    private static void MapSetRoiOverlayBackgroundColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.RoiOverlayBackgroundColor = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetLocationLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (AsFloat(arg3) is float width && handler._config != null)
        {
            handler._config.LocationLineWidth = width;
        }
    }

    private static void MapSetRegionOfInterest(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int[] roi && handler._config != null)
        {
            try
            {
                handler._config.SetRegionOfInterest(roi[0], roi[1], roi[2], roi[3]);
                handler.ApplyConfigLive();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] SetRegionOfInterest ignored invalid ROI: {ex.Message}");
            }
        }
    }

    private static void MapSetBarkoderResolution(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonBarkoderResolution res && handler._config != null)
        {
            handler._config.BarkoderResolution = res switch
            {
                CommonBarkoderResolution.HD => WinBarkoderResolution.HD,
                CommonBarkoderResolution.FHD => WinBarkoderResolution.FHD,
                CommonBarkoderResolution.UHD => WinBarkoderResolution.UHD,
                _ => WinBarkoderResolution.HD
            };
        }
    }

    private static void MapSetBarkoderARMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonARMode mode && handler._config != null)
        {
            handler._config.ARConfig.ARMode = mode switch
            {
                CommonARMode.OFF => WinARMode.Off,
                CommonARMode.InteractiveDisabled => WinARMode.InteractiveDisabled,
                CommonARMode.InteractiveEnabled => WinARMode.InteractiveEnabled,
                CommonARMode.NonInteractive => WinARMode.NonInteractive,
                CommonARMode.MatchFilter => (WinARMode)4,
                _ => WinARMode.Off
            };
            handler.RefreshScanLayoutButtons();
        }
    }

    private static void MapSetBarkoderARHeaderShowMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonARHeaderShowMode mode && handler._config != null)
        {
            handler._config.ARConfig.HeaderShowMode = mode switch
            {
                CommonARHeaderShowMode.NEVER => WinARHeaderShowMode.Never,
                CommonARHeaderShowMode.ALWAYS => WinARHeaderShowMode.Always,
                CommonARHeaderShowMode.ONSELECTED => WinARHeaderShowMode.OnSelected,
                _ => WinARHeaderShowMode.Never
            };
        }
    }

    private static void MapSetBarkoderARLocationType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonARLocationType type && handler._config != null)
        {
            handler._config.ARConfig.LocationType = type switch
            {
                CommonARLocationType.NONE => WinARLocationType.None,
                CommonARLocationType.TIGHT => WinARLocationType.Tight,
                CommonARLocationType.BOUNDINGBOX => WinARLocationType.BoundingBox,
                _ => WinARLocationType.None
            };
        }
    }

    private static void MapSetBarkoderARoverlayRefresh(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonAROverlayRefresh refresh && handler._config != null)
        {
            handler._config.ARConfig.OverlayRefresh = refresh switch
            {
                CommonAROverlayRefresh.SMOOTH => WinAROverlayRefresh.Smooth,
                CommonAROverlayRefresh.NORMAL => WinAROverlayRefresh.Normal,
                _ => WinAROverlayRefresh.Smooth
            };
        }
    }

    private static void MapSetDecodingSpeed(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonDecodingSpeed speed && handler._config != null)
        {
            handler._config.DecoderConfig.DecodingSpeed = speed switch
            {
                CommonDecodingSpeed.Fast => WinDecodingSpeed.Fast,
                CommonDecodingSpeed.Normal => WinDecodingSpeed.Normal,
                CommonDecodingSpeed.Slow => WinDecodingSpeed.Slow,
                CommonDecodingSpeed.Rigorous => WinDecodingSpeed.Rigorous,
                _ => WinDecodingSpeed.Normal
            };
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetBarkoderRoiCenterMark(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonRoiCenterMark roiCenterMark && handler._config != null)
        {
            handler._config.DecoderConfig.RoiCenterMark = roiCenterMark switch
            {
                CommonRoiCenterMark.NONE => WinRoiCenterMark.None,
                CommonRoiCenterMark.POINT => WinRoiCenterMark.Point,
                CommonRoiCenterMark.CROSSHAIR => WinRoiCenterMark.Crosshair,
                _ => WinRoiCenterMark.None
            };
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetFormattingType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonFormattingType fmt && handler._config != null)
        {
            handler._config.DecoderConfig.Formatting = (WinFormattingType)(fmt switch
            {
                CommonFormattingType.Disabled => 0,
                CommonFormattingType.Automatic => 1,
                CommonFormattingType.GS1 => 2,
                CommonFormattingType.AAMVA => 3,
                CommonFormattingType.SADL => 4,
                CommonFormattingType.BCBP => 5,
                _ => 1
            });
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetCode39ChecksumType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonCode39ChecksumType cst && handler._config != null)
        {
            handler._config.DecoderConfig.Code39Checksum = cst switch
            {
                CommonCode39ChecksumType.Disabled => WinCode39ChecksumType.Disabled,
                CommonCode39ChecksumType.Enabled => WinCode39ChecksumType.Enabled,
                _ => WinCode39ChecksumType.Disabled
            };
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetCode11ChecksumType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonCode11ChecksumType cst && handler._config != null)
        {
            handler._config.DecoderConfig.Code11Checksum = cst switch
            {
                CommonCode11ChecksumType.Disabled => WinCode11ChecksumType.Disabled,
                CommonCode11ChecksumType.Single => WinCode11ChecksumType.Single,
                CommonCode11ChecksumType.Double => WinCode11ChecksumType.Double,
                _ => WinCode11ChecksumType.Disabled
            };
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetMsiChecksumType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonMsiChecksumType cst && handler._config != null)
        {
            handler._config.DecoderConfig.MsiChecksum = cst switch
            {
                CommonMsiChecksumType.Disabled => WinMsiChecksumType.Disabled,
                CommonMsiChecksumType.Mod10 => WinMsiChecksumType.Mod10,
                CommonMsiChecksumType.Mod11 => WinMsiChecksumType.Mod11,
                CommonMsiChecksumType.Mod1010 => WinMsiChecksumType.Mod1010,
                CommonMsiChecksumType.Mod1110 => WinMsiChecksumType.Mod1110,
                CommonMsiChecksumType.Mod11IBM => WinMsiChecksumType.Mod11IBM,
                CommonMsiChecksumType.Mod1110IBM => WinMsiChecksumType.Mod1110IBM,
                _ => WinMsiChecksumType.Disabled
            };
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetEncodingCharacterSet(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string charset && handler._config != null)
        {
            handler._config.DecoderConfig.EncodingCharacterSet = charset;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetARHeaderTextFormat(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string format && handler._config != null)
        {
            handler._config.ARConfig.HeaderTextFormat = format;
        }
    }

    private static void MapSetIdDocumentMasterChecksumEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.IdDocumentMasterChecksum = enabled;
            view.IsIdDocumentMasterChecksumEnabled = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetDatamatrixDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.DataMatrixDpmMode = enabled ? 1 : 0;
            view.IsDatamatrixDpmModeEnabled = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetQRDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.QrDpmMode = enabled ? 1 : 0;
            view.IsQRDpmModeEnabled = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetShowDuplicatesLocation(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ShowDuplicateLocations = enabled;
        }
    }

    private static void MapSetQRMicroDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.QrMicroDpmMode = enabled ? 1 : 0;
            view.IsQRMicroDpmModeEnabled = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetUpcEanDeblurEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.UpcEanDeblur = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetEnableMisshaped1DEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.EnableMisshaped1D = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetBarcodeThumbnailOnResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.BarcodeThumbnailOnResult = enabled;
        }
    }

    private static void MapSetMaximumResultsCount(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int count && handler._config != null)
        {
            handler._config.DecoderConfig.MaximumResultsCount = count;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetARResultLimit(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int limit && handler._config != null)
        {
            handler._config.ARConfig.ResultLimit = limit;
        }
    }

    private static void MapSetResultDisappearanceDelayMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int delay && handler._config != null)
        {
            handler._config.ARConfig.ResultDisappearanceDelayMs = delay;
        }
    }

    private static void MapSetARHeaderVerticalTextMargin(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double margin && handler._config != null)
        {
            handler._config.ARConfig.HeaderVerticalTextMargin = (float)margin;
        }
    }

    private static void MapSetARHeaderHorizontalTextMargin(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double margin && handler._config != null)
        {
            handler._config.ARConfig.HeaderHorizontalTextMargin = (float)margin;
        }
    }

    private static void MapSetARHeaderHeight(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double height && handler._config != null)
        {
            handler._config.ARConfig.HeaderHeight = (float)height;
        }
    }

    private static void MapSetARHeaderMaxTextHeight(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double height && handler._config != null)
        {
            handler._config.ARConfig.HeaderMaxTextHeight = (float)height;
        }
    }

    private static void MapSetARHeaderMinTextHeight(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double height && handler._config != null)
        {
            handler._config.ARConfig.HeaderMinTextHeight = (float)height;
        }
    }

    private static void MapSetDuplicatesDelayMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int delay && handler._config != null)
        {
            handler._config.DecoderConfig.DuplicatesDelayMs = delay;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetScanningIndicatorAnimationMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int mode && handler._config != null)
        {
            handler._config.ScanningIndicatorAnimation = (global::Barkoder.Windows.Models.ScanningIndicatorAnimation)mode;
        }
    }

    private static void MapSetDynamicExposure(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Not supported on Windows
    }

    private static void MapSetCamera(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is CommonBarkoderCameraPosition pos && handler._winBarkoderView != null)
        {
            var winPos = pos switch
            {
                CommonBarkoderCameraPosition.BACK => WinBarkoderCameraPosition.Back,
                CommonBarkoderCameraPosition.FRONT => WinBarkoderCameraPosition.Front,
                _ => WinBarkoderCameraPosition.Back
            };
            _ = handler._winBarkoderView.SetCamera(winPos);
        }
    }

    private static void MapSetCentricFocusAndExposure(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Not supported on Windows
    }

    private static void MapSetUPCE1expandToUPCA(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.UpcE1ExpandToUPCA = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetUPCEexpandToUPCA(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.UpcEExpandToUPCA = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetVideoStabilization(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Not supported on Windows
    }

    private static void MapSetScanningIndicatorAlwaysVisibleEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ScanningIndicatorAlwaysVisible = enabled;
        }
    }

    private static void MapSetScanningIndicatorColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor && handler._config != null)
        {
            handler._config.ScanningIndicatorColor = NormalizeHexColor(hexColor);
        }
    }

    private static void MapSetScanningIndicatorWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (AsFloat(arg3) is float width && handler._config != null)
        {
            handler._config.ScanningIndicatorWidth = width;
        }
    }

    private static void MapSetEnableComposite(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int val && handler._config != null)
        {
            handler._config.DecoderConfig.CompositeCodesEnabled = val != 0;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetBarcodeTypeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is BarcodeTypeEventArgs args && handler._config != null)
        {
            var winType = MapBarcodeTypeToWin(args.BarcodeType);
            if (winType != null)
            {
                if (args.Enabled)
                    handler._config.DecoderConfig.EnableDecoder(winType.Value);
                else
                    handler._config.DecoderConfig.DisableDecoder(winType.Value);
                handler.ApplyConfigLive();
            }
        }
    }

    private static void MapSetEnableVINRestrictions(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.DecoderConfig.EnableVINRestrictions = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetDoubleTapToFreezeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.ARConfig.DoubleTapToFreezeEnabled = enabled;
        }
    }

    private static void MapSetARReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            SetBoolPropertyIfAvailable(handler._config.ARConfig, "ReturnOnlyMatchedResults", enabled);
        }
    }

    private static void MapSetARDisplayOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            SetBoolPropertyIfAvailable(handler._config.ARConfig, "DisplayOnlyMatchedResults", enabled);
        }
    }

    private static void MapSetDecoderMatchFilter(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string matchFilter && handler._config != null)
        {
            SetStringPropertyIfAvailable(handler._config.DecoderConfig, "MatchFilter", matchFilter);
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetDecoderReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            SetBoolPropertyIfAvailable(handler._config.DecoderConfig, "ReturnOnlyMatchedResults", enabled);
            handler.ApplyConfigLive();
        }
    }

    private static bool GetBoolProperty(object target, string propertyName, bool fallback)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (prop == null)
            return fallback;

        var value = prop.GetValue(target);
        if (value is bool b)
            return b;
        if (value is int i)
            return i != 0;
        if (value is nint ni)
            return ni != 0;

        return fallback;
    }

    private static string GetStringProperty(object target, string propertyName, string fallback)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (prop == null)
            return fallback;

        return prop.GetValue(target) as string ?? fallback;
    }

    private static void SetBoolPropertyIfAvailable(object target, string propertyName, bool value)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (prop == null || !prop.CanWrite)
            return;

        if (prop.PropertyType == typeof(bool))
        {
            prop.SetValue(target, value);
            return;
        }

        if (prop.PropertyType == typeof(int))
        {
            prop.SetValue(target, value ? 1 : 0);
            return;
        }

        if (prop.PropertyType == typeof(nint))
        {
            prop.SetValue(target, (nint)(value ? 1 : 0));
        }
    }

    private static void SetStringPropertyIfAvailable(object target, string propertyName, string value)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (prop == null || !prop.CanWrite || prop.PropertyType != typeof(string))
            return;

        prop.SetValue(target, value ?? string.Empty);
    }

    private static void MapSetThresholdBetweenDuplicatesScans(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int threshold && handler._config != null)
        {
            handler._config.ThresholdBetweenDuplicatesScans = threshold;
        }
    }

    private static void MapSetPowerSavingMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int mode && handler._config != null)
        {
            handler._config.PowerSavingMode = mode;
        }
    }

    private static void MapSetBarcodeTypeLengthRange(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is BarcodeRangeEventArg range && handler._config != null
            && MapBarcodeTypeToWin(range.BarcodeType) is { } winType)
        {
            handler._config.DecoderConfig.SetLengthRange(winType, range.Min, range.Max);
            handler.ApplyConfigLive();
        }
    }

    private static void MapConfigureBarkoder(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string configAsJsonString && handler._config != null)
        {
            try
            {
                global::Barkoder.Windows.Utils.BarkoderHelper.ApplyConfigSettingsFromJson(handler._config, configAsJsonString);
                handler.EnsureBarkoderView();
                handler._winBarkoderView!.Config = handler._config;
            }
            catch (Exception ex)
            {
                // the settings read before the error stay applied; say which import failed instead of hiding it
                System.Diagnostics.Debug.WriteLine($"[Barkoder] ConfigureBarkoder failed: {ex.Message}");
            }
        }
    }

    public static void MapSetCustomOption(BarkoderViewHandler handler, BarkoderView view, object? argument)
    {
        if (handler._winBarkoderView != null && argument is ValueTuple<string, int> customOption)
        {
            var (optionName, optionValue) = customOption;
            handler._winBarkoderView.SetCustomOption(optionName, optionValue);
        }
    }

    // ---- Helpers ----

    private static WinDecoderType? MapBarcodeTypeToWin(Enums.BarcodeType type) => type switch
    {
        Enums.BarcodeType.Aztec => WinDecoderType.Aztec,
        Enums.BarcodeType.AztecCompact => WinDecoderType.AztecCompact,
        Enums.BarcodeType.QR => WinDecoderType.QR,
        Enums.BarcodeType.QRMicro => WinDecoderType.QRMicro,
        Enums.BarcodeType.Code128 => WinDecoderType.Code128,
        Enums.BarcodeType.Code93 => WinDecoderType.Code93,
        Enums.BarcodeType.Code39 => WinDecoderType.Code39,
        Enums.BarcodeType.Codabar => WinDecoderType.Codabar,
        Enums.BarcodeType.Code11 => WinDecoderType.Code11,
        Enums.BarcodeType.Msi => WinDecoderType.Msi,
        Enums.BarcodeType.UpcA => WinDecoderType.UPCa,
        Enums.BarcodeType.UpcE => WinDecoderType.UPCe,
        Enums.BarcodeType.UpcE1 => WinDecoderType.UPCe1,
        Enums.BarcodeType.Ean13 => WinDecoderType.EAN13,
        Enums.BarcodeType.Ean8 => WinDecoderType.EAN8,
        Enums.BarcodeType.PDF417 => WinDecoderType.PDF417,
        Enums.BarcodeType.PDF417Micro => WinDecoderType.PDF417Micro,
        Enums.BarcodeType.Datamatrix => WinDecoderType.DataMatrix,
        Enums.BarcodeType.Code25 => WinDecoderType.Code25,
        Enums.BarcodeType.Interleaved25 => WinDecoderType.Interleaved2of5,
        Enums.BarcodeType.Itf14 => WinDecoderType.ITF14,
        Enums.BarcodeType.Uata25 => WinDecoderType.IATA25,
        Enums.BarcodeType.Matrix25 => WinDecoderType.Matrix25,
        Enums.BarcodeType.Datalogic25 => WinDecoderType.Datalogic25,
        Enums.BarcodeType.Coop25 => WinDecoderType.COOP25,
        Enums.BarcodeType.Code32 => WinDecoderType.Code32,
        Enums.BarcodeType.Telepen => WinDecoderType.Telepen,
        Enums.BarcodeType.Dotcode => WinDecoderType.DotCode,
        Enums.BarcodeType.IDDocument => WinDecoderType.IDDocument,
        Enums.BarcodeType.Databar14 => WinDecoderType.Databar14,
        Enums.BarcodeType.DatabarLimited => WinDecoderType.DatabarLimited,
        Enums.BarcodeType.DatabarExpanded => WinDecoderType.DatabarExpanded,
        Enums.BarcodeType.PostalIMB => WinDecoderType.PostalIMB,
        Enums.BarcodeType.Postnet => WinDecoderType.Postnet,
        Enums.BarcodeType.Planet => WinDecoderType.Planet,
        Enums.BarcodeType.AustralianPost => WinDecoderType.AustralianPost,
        Enums.BarcodeType.RoyalMail => WinDecoderType.RoyalMail,
        Enums.BarcodeType.KIX => WinDecoderType.KIX,
        Enums.BarcodeType.JapanesePost => WinDecoderType.JapanesePost,
        Enums.BarcodeType.Maxicode => WinDecoderType.MaxiCode,
        Enums.BarcodeType.OCRText => WinDecoderType.OCRText,
        Enums.BarcodeType.RMQR => WinDecoderType.RMQR,
        Enums.BarcodeType.Pharmacode => WinDecoderType.Pharmacode,
        Enums.BarcodeType.PharmacodeTwoTrack => WinDecoderType.PharmacodeTwoTrack,
        Enums.BarcodeType.UPU4State => WinDecoderType.UPU4State,
        Enums.BarcodeType.CanadaPost => WinDecoderType.CanadaPost,
        Enums.BarcodeType.HanXin => WinDecoderType.HanXin,
        Enums.BarcodeType.Mailmark => WinDecoderType.Mailmark,
        Enums.BarcodeType.CEPNet => WinDecoderType.CEPNet,
        // Layout: a scan layout's result type, not a decoder (DecoderConfig.ScanLayout turns it on)
        _ => null
    };

    /// <summary>
    /// Convert Windows SDK BarcodeResult[] to Plugin BarcodeResult[]
    /// </summary>
    private static PluginBarcodeResult[] ConvertResults(WinBarcodeResult[] winResults)
    {
        if (winResults == null || winResults.Length == 0)
            return Array.Empty<PluginBarcodeResult>();

        var results = new PluginBarcodeResult[winResults.Length];
        for (int i = 0; i < winResults.Length; i++)
        {
            var wr = winResults[i];

            // Convert extras
            Dictionary<string, object>? extra = null;
            if (wr.Extra != null && wr.Extra.Count > 0)
            {
                extra = new Dictionary<string, object>();
                foreach (var kvp in wr.Extra)
                    extra[kvp.Key] = kvp.Value;
            }

            // Convert MRZ images (BKImageDescriptor -> ImageData)
            var mrzImages = new List<PluginImageData>();
            if (wr.Images != null)
            {
                foreach (var img in wr.Images)
                {
                    if (img.Image != null)
                        mrzImages.Add(new PluginImageData(img.Name, img.Image));
                }
            }

            // Convert location (always provide a non-null object for plugin model)
            var location = new PluginBarcodeLocation
            {
                LocationName = string.Empty,
                Points = new List<PluginBarcodePoint>()
            };
            if (wr.Location != null)
            {
                location.Points = new List<PluginBarcodePoint>
                {
                    new PluginBarcodePoint(wr.Location.TopLeft.X, wr.Location.TopLeft.Y),
                    new PluginBarcodePoint(wr.Location.TopRight.X, wr.Location.TopRight.Y),
                    new PluginBarcodePoint(wr.Location.BottomRight.X, wr.Location.BottomRight.Y),
                    new PluginBarcodePoint(wr.Location.BottomLeft.X, wr.Location.BottomLeft.Y)
                };
            }

            // Convert binary data to base64
            string binaryDataAsBase64 = wr.BinaryData != null
                ? Convert.ToBase64String(wr.BinaryData)
                : string.Empty;

            // Compatibility: older Windows SDK result models may not expose IsMatched.
            bool isMatched = GetBoolProperty(wr, "IsMatched", false);

            results[i] = new PluginBarcodeResult(
                wr.TextualData ?? string.Empty,
                wr.BarcodeTypeName ?? string.Empty,
                extra,
                wr.CharacterSet ?? string.Empty,
                mrzImages,
                location,
                binaryDataAsBase64,
                string.Empty, // SADL image handled via extras
                isMatched
            );
        }

        return results;
    }

    /// <summary>
    /// Normalize a hex color string to include # prefix
    /// </summary>
    private static string NormalizeHexColor(string hex)
    {
        if (string.IsNullOrEmpty(hex)) return "#FF000000";
        return hex.StartsWith("#") ? hex : "#" + hex;
    }

    public List<Dictionary<string, string>> GetAvailableCameras()
    {
        var result = new List<Dictionary<string, string>>();
        try
        {
            var cameras = Task.Run(() => MediaCaptureCameraProvider.GetAvailableCameras()).GetAwaiter().GetResult();
            foreach (var cam in cameras)
            {
                result.Add(new Dictionary<string, string>
                {
                    { "id", cam.Id },
                    { "name", cam.DisplayName }
                });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Barkoder] GetAvailableCameras error: {ex.Message}");
        }
        return result;
    }

    private static void MapSetCameraById(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string cameraId)
        {
            // Also before the camera starts: it opens this one
            handler.EnsureCameraProvider();
            handler._winBarkoderView!.CameraProvider!.SetCameraById(cameraId);
        }
    }

    // ---- SDK 1.7.3 settings (Android parity) ----
    // The Map* methods read the SDK's value into the view when the handler connects, the MapSet* methods write the
    // view's value to the SDK. Decoder settings are applied to the native decoder at once (ApplyConfigLive); the
    // others are read by the SDK on every frame.

    private DecoderConfig? WinDecoderConfig => _config?.DecoderConfig;
    private BarkoderARConfig? WinARConfig => _config?.ARConfig;

    private void SetDecoderSetting(Action<DecoderConfig> apply)
    {
        if (_config == null) return;
        apply(_config.DecoderConfig);
        ApplyConfigLive();
    }

    // Scan layouts (BarkoderNET 2.0.35.157 and later). The decoder reads DecoderConfig.ScanLayout. In AR mode, with
    // close session on result off, the SDK's view collects each label over the frames, as Android's does, and hands it
    // to the result callback when it is accepted: by AcceptScanLayout, the Accept button or ARScanLayoutAutoAccept.

    private static void MapScanLayout(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig is { } decoderConfig)
            view.ScanLayout = decoderConfig.ScanLayout ?? string.Empty;
    }

    private static void MapSetScanLayout(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string scanLayout)
        {
            handler.SetDecoderSetting(d => d.ScanLayout = scanLayout);
            handler.RefreshScanLayoutButtons();
        }
    }

    // The view's reset, not the decoder's straight from here: the SDK's view forgets its label and has the decoder
    // forget its own before the next frame, so a frame being read is not reset under it (as on Android)
    private static void MapResetScanLayout(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler._winBarkoderView?.ResetScanLayout();
    }

    private static void MapAcceptScanLayout(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler._winBarkoderView?.AcceptScanLayout();
    }

    // The scan layout's Reset / Accept buttons over the preview; null until ConfigureScanLayoutButtons is called
    private ScanLayoutButtons? _scanLayoutButtons;

    private static void MapConfigureScanLayoutButtons(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is not ScanLayoutButtonsEventArgs args)
            return;
        handler.EnsureBarkoderView();

        if (handler._scanLayoutButtons == null)
        {
            handler._scanLayoutButtons = new ScanLayoutButtons(
                () => handler._winBarkoderView?.ResetScanLayout(),
                () => handler._winBarkoderView?.AcceptScanLayout());
            handler._rootGrid?.Children.Add(handler._scanLayoutButtons.Panel);
        }
        handler._scanLayoutButtons.Configure(args);
        handler.UpdateScanLayoutButtons();
    }

    // The SDK reports on its frame thread (or the thread that reset, accepted or started scanning): the state is read
    // there and goes to the app, and to the buttons, on the UI thread, in the order it came
    private void OnWinScanLayoutStateChanged(WinScanLayoutState state)
    {
        var pluginState = ToPluginScanLayoutState(state);
        PostToUi(() =>
        {
            UpdateScanLayoutButtons();
            // As on Android, the app hears of it once ConfigureScanLayoutButtons has been called
            if (_scanLayoutButtons != null && VirtualView is { } view)
                view.RaiseScanLayoutStateChanged(pluginState);
        });
    }

    private void OnWinScanLayoutActiveChanged(bool active) => PostToUi(UpdateScanLayoutButtons);

    private void RefreshScanLayoutButtons()
    {
        if (_scanLayoutButtons != null)
            PostToUi(UpdateScanLayoutButtons);
    }

    // Always queued, never run in place (not even on the UI thread): the app gets the states in the order the SDK
    // reported them, whichever thread reported them
    private void PostToUi(Action action)
    {
        if (_rootGrid?.DispatcherQueue is { } queue)
            queue.TryEnqueue(() => action());
        else if (Microsoft.Maui.Controls.Application.Current?.Dispatcher is { } dispatcher)
            dispatcher.Dispatch(action);
        else
            MainThread.BeginInvokeOnMainThread(action);
    }

    // On the UI thread. Shown as Android's: while labels can be collected (a scan layout, AR mode, close session on
    // result off) and not accepted by themselves (ARScanLayoutAutoAccept); usable only while scanning
    private void UpdateScanLayoutButtons()
    {
        if (_scanLayoutButtons is not { } buttons)
            return;
        var config = _config;
        bool collecting = config != null
            && config.ARConfig.ARMode != WinARMode.Off
            && !config.CloseSessionOnResultEnabled
            && !string.IsNullOrEmpty(config.DecoderConfig.ScanLayout);
        bool shown = buttons.Requested && collecting && !config!.ARConfig.ScanLayoutAutoAccept;
        var winView = _winBarkoderView;
        buttons.Update(shown, winView?.IsScanLayoutActive == true, winView?.ScanLayoutState ?? WinScanLayoutState.Empty);
    }

    private static PluginScanLayoutState ToPluginScanLayoutState(WinScanLayoutState state) => new()
    {
        AcceptState = state.AcceptState switch
        {
            WinScanLayoutAcceptState.Complete => Enums.ScanLayoutAcceptState.Complete,
            WinScanLayoutAcceptState.Required => Enums.ScanLayoutAcceptState.Required,
            _ => Enums.ScanLayoutAcceptState.Waiting,
        },
        CanReset = state.CanReset,
        FieldsRead = state.FieldsRead,
        FieldCount = state.FieldCount,
        Missing = state.Missing.ToList(),
        Label = state.Label is { } label ? ConvertResults(new[] { label })[0] : null,
    };

    /// <summary>
    /// The scan layout's Reset and Accept buttons, drawn over the preview as Android's BarkoderView draws them: side by
    /// side, Reset red, Accept grey while the label can't be accepted, orange when it can, green when every field is
    /// read. A button that can't be used is dimmed and ignores taps; both are while not scanning.
    /// </summary>
    private sealed class ScanLayoutButtons
    {
        // Android's colors (#AARRGGBB)
        private static readonly Windows.UI.Color DefaultResetColor = Windows.UI.Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A);
        private static readonly Windows.UI.Color DefaultAcceptWaitingColor = Windows.UI.Color.FromArgb(0x96, 0x2C, 0x2C, 0x2E);
        private static readonly Windows.UI.Color DefaultAcceptRequiredColor = Windows.UI.Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A);
        private static readonly Windows.UI.Color DefaultAcceptCompleteColor = Windows.UI.Color.FromArgb(0xFF, 0x30, 0xD1, 0x58);
        private static readonly Windows.UI.Color DefaultTextColor = Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
        private const double DefaultCornerRadius = 12;
        private const double DefaultHeight = 48;
        private const double DefaultMargin = 16;
        private const double TextSize = 16;
        private const double IconSize = 24;

        private readonly WinXaml.Controls.Border _reset;
        private readonly WinXaml.Controls.Border _accept;
        private readonly WinXaml.Controls.TextBlock _resetTitle;
        private readonly WinXaml.Controls.TextBlock _acceptTitle;
        private readonly WinXaml.Controls.Image _resetIcon;
        private readonly WinXaml.Controls.Image _acceptIcon;
        private Windows.UI.Color _resetColor = DefaultResetColor;
        private Windows.UI.Color _acceptWaitingColor = DefaultAcceptWaitingColor;
        private Windows.UI.Color _acceptRequiredColor = DefaultAcceptRequiredColor;
        private Windows.UI.Color _acceptCompleteColor = DefaultAcceptCompleteColor;
        private bool _resetEnabled;
        private bool _acceptEnabled;
        private int _iconsVersion;

        public WinXaml.Controls.Grid Panel { get; } = new()
        {
            ColumnSpacing = 12,
            Visibility = WinXaml.Visibility.Collapsed,
        };

        /// <summary>Whether the app asked for the buttons (ConfigureScanLayoutButtons' visible).</summary>
        public bool Requested { get; private set; }

        public ScanLayoutButtons(Action onReset, Action onAccept)
        {
            Panel.ColumnDefinitions.Add(new WinXaml.Controls.ColumnDefinition { Width = new WinXaml.GridLength(1, WinXaml.GridUnitType.Star) });
            Panel.ColumnDefinitions.Add(new WinXaml.Controls.ColumnDefinition { Width = new WinXaml.GridLength(1, WinXaml.GridUnitType.Star) });
            (_reset, _resetTitle, _resetIcon) = CreateButton(() => { if (_resetEnabled) onReset(); });
            (_accept, _acceptTitle, _acceptIcon) = CreateButton(() => { if (_acceptEnabled) onAccept(); });
            WinXaml.Controls.Grid.SetColumn(_accept, 1);
            Panel.Children.Add(_reset);
            Panel.Children.Add(_accept);
        }

        private static (WinXaml.Controls.Border, WinXaml.Controls.TextBlock, WinXaml.Controls.Image) CreateButton(Action onTap)
        {
            var icon = new WinXaml.Controls.Image
            {
                Width = IconSize,
                Height = IconSize,
                Margin = new WinXaml.Thickness(0, 0, 8, 0),
                VerticalAlignment = WinXaml.VerticalAlignment.Center,
                Visibility = WinXaml.Visibility.Collapsed,
            };
            var title = new WinXaml.Controls.TextBlock
            {
                FontSize = TextSize,
                VerticalAlignment = WinXaml.VerticalAlignment.Center,
                TextTrimming = WinXaml.TextTrimming.CharacterEllipsis,
            };
            var content = new WinXaml.Controls.StackPanel
            {
                Orientation = WinXaml.Controls.Orientation.Horizontal,
                HorizontalAlignment = WinXaml.HorizontalAlignment.Center,
                VerticalAlignment = WinXaml.VerticalAlignment.Center,
            };
            content.Children.Add(icon);
            content.Children.Add(title);
            var button = new WinXaml.Controls.Border
            {
                Child = content,
                Padding = new WinXaml.Thickness(12, 0, 12, 0),
            };
            // Handled: a tap on a button is not an AR tap or double tap on the preview under it
            button.Tapped += (s, e) =>
            {
                e.Handled = true;
                onTap();
            };
            button.DoubleTapped += (s, e) => e.Handled = true;
            return (button, title, icon);
        }

        // On the UI thread. Every setting left out keeps Android's look.
        public void Configure(ScanLayoutButtonsEventArgs args)
        {
            Requested = args.Visible;

            // [x, y, width, height] in the view's units (DIPs); anything else puts them at the bottom
            if (args.Frame is { Length: 4 } f && f[2] > 0 && f[3] > 0)
            {
                Panel.HorizontalAlignment = WinXaml.HorizontalAlignment.Left;
                Panel.VerticalAlignment = WinXaml.VerticalAlignment.Top;
                Panel.Margin = new WinXaml.Thickness(f[0], f[1], 0, 0);
                Panel.Width = f[2];
                Panel.Height = f[3];
            }
            else
            {
                Panel.HorizontalAlignment = WinXaml.HorizontalAlignment.Stretch;
                Panel.VerticalAlignment = WinXaml.VerticalAlignment.Bottom;
                Panel.Margin = new WinXaml.Thickness(DefaultMargin, 0, DefaultMargin, DefaultMargin + 8);
                Panel.Width = double.NaN;
                Panel.Height = DefaultHeight;
            }

            string resetTitle = Entry(args.Titles, 0) ?? "Reset";
            string acceptTitle = Entry(args.Titles, 1) ?? "Accept";
            _resetTitle.Text = resetTitle;
            _acceptTitle.Text = acceptTitle;
            _resetTitle.Visibility = resetTitle.Length > 0 ? WinXaml.Visibility.Visible : WinXaml.Visibility.Collapsed;
            _acceptTitle.Visibility = acceptTitle.Length > 0 ? WinXaml.Visibility.Visible : WinXaml.Visibility.Collapsed;
            WinXaml.Automation.AutomationProperties.SetName(_reset, resetTitle.Length > 0 ? resetTitle : "Reset");
            WinXaml.Automation.AutomationProperties.SetName(_accept, acceptTitle.Length > 0 ? acceptTitle : "Accept");

            var textColor = ParseColor(args.TextColor) ?? DefaultTextColor;
            var textBrush = new WinXaml.Media.SolidColorBrush(textColor);
            _resetTitle.Foreground = textBrush;
            _acceptTitle.Foreground = textBrush;

            _resetColor = ParseColor(Entry(args.BackgroundColors, 0)) ?? DefaultResetColor;
            _acceptWaitingColor = ParseColor(Entry(args.BackgroundColors, 1)) ?? DefaultAcceptWaitingColor;
            _acceptRequiredColor = ParseColor(Entry(args.BackgroundColors, 2)) ?? DefaultAcceptRequiredColor;
            _acceptCompleteColor = ParseColor(Entry(args.BackgroundColors, 3)) ?? DefaultAcceptCompleteColor;

            var radius = new WinXaml.CornerRadius(args.CornerRadius >= 0 ? args.CornerRadius : DefaultCornerRadius);
            _reset.CornerRadius = radius;
            _accept.CornerRadius = radius;

            _ = LoadIconsAsync(Entry(args.IconsBase64, 0), Entry(args.IconsBase64, 1), textColor);
        }

        // On the UI thread
        public void Update(bool shown, bool scanning, WinScanLayoutState state)
        {
            Panel.Visibility = shown ? WinXaml.Visibility.Visible : WinXaml.Visibility.Collapsed;
            _resetEnabled = shown && scanning && state.CanReset;
            _acceptEnabled = shown && scanning && state.AcceptState != WinScanLayoutAcceptState.Waiting;
            if (!shown)
                return;

            var acceptColor = state.AcceptState switch
            {
                WinScanLayoutAcceptState.Complete => _acceptCompleteColor,
                WinScanLayoutAcceptState.Required => _acceptRequiredColor,
                _ => _acceptWaitingColor,
            };
            _reset.Background = new WinXaml.Media.SolidColorBrush(_resetEnabled ? _resetColor : Dimmed(_resetColor));
            _accept.Background = new WinXaml.Media.SolidColorBrush(acceptColor);
            _reset.Opacity = !scanning ? 0.45 : _resetEnabled ? 1 : 0.7;
            _accept.Opacity = !scanning ? 0.45 : _acceptEnabled ? 1 : 0.7;
        }

        // A Reset that can't be used, as Android's: its color at 45%, no more than 200 opaque
        private static Windows.UI.Color Dimmed(Windows.UI.Color color) => Windows.UI.Color.FromArgb(
            Math.Min(color.A, (byte)200), (byte)(color.R * 0.45), (byte)(color.G * 0.45), (byte)(color.B * 0.45));

        private static string? Entry(string[]? values, int index) =>
            values != null && index < values.Length ? values[index] : null;

        // #RGB, #ARGB, #RRGGBB or #AARRGGBB; null when empty or not a color (the default is kept)
        private static Windows.UI.Color? ParseColor(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return null;
            try
            {
                var color = Microsoft.Maui.Graphics.Color.FromArgb(hex.Trim());
                if (color == null)
                    return null;
                color.ToRgba(out byte r, out byte g, out byte b, out byte a);
                return Windows.UI.Color.FromArgb(a, r, g, b);
            }
            catch
            {
                return null;
            }
        }

        // The icons are drawn in the titles' color, as Android's: each pixel keeps its alpha
        private async Task LoadIconsAsync(string? resetIconBase64, string? acceptIconBase64, Windows.UI.Color tint)
        {
            int version = ++_iconsVersion;
            var resetIcon = await LoadIconAsync(resetIconBase64, tint);
            var acceptIcon = await LoadIconAsync(acceptIconBase64, tint);
            if (version != _iconsVersion)
                return;
            ShowIcon(_resetIcon, resetIcon);
            ShowIcon(_acceptIcon, acceptIcon);
        }

        private static void ShowIcon(WinXaml.Controls.Image image, WriteableBitmap? icon)
        {
            image.Source = icon;
            image.Visibility = icon != null ? WinXaml.Visibility.Visible : WinXaml.Visibility.Collapsed;
        }

        // Read off the UI thread, made into a bitmap back on it (where this was called)
        private static async Task<WriteableBitmap?> LoadIconAsync(string? base64, Windows.UI.Color tint)
        {
            if (string.IsNullOrWhiteSpace(base64))
                return null;
            try
            {
                var (pixels, width, height) = await Task.Run(async () =>
                {
                    var decoded = await DecodeBase64ToBgra8Async(base64);
                    // Premultiplied BGRA: the tint's color times each pixel's alpha
                    var data = decoded.Bgra8;
                    for (int i = 0; i + 3 < data.Length; i += 4)
                    {
                        int alpha = data[i + 3];
                        data[i] = (byte)(tint.B * alpha / 255);
                        data[i + 1] = (byte)(tint.G * alpha / 255);
                        data[i + 2] = (byte)(tint.R * alpha / 255);
                    }
                    return decoded;
                });
                if (width <= 0 || height <= 0)
                    return null;
                var bitmap = new WriteableBitmap(width, height);
                using (var stream = bitmap.PixelBuffer.AsStream())
                    stream.Write(pixels, 0, Math.Min(pixels.Length, width * height * 4));
                bitmap.Invalidate();
                return bitmap;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] Scan layout button icon: {ex.Message}");
                return null;
            }
        }
    }

    private static void MapARScanLayoutAutoAccept(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARScanLayoutAutoAccept = ar.ScanLayoutAutoAccept;
    }

    private static void MapSetARScanLayoutAutoAccept(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
        {
            ar.ScanLayoutAutoAccept = value;
            // Accepted by itself: no buttons
            handler.RefreshScanLayoutButtons();
        }
    }

    private static void MapARScanLayoutTextInside(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARScanLayoutTextInside = ar.ScanLayoutTextInside;
    }

    private static void MapSetARScanLayoutTextInside(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
            ar.ScanLayoutTextInside = value;
    }

    // Per-symbology settings: unset ones keep the native library's default, which the view's default matches

    private static void MapCode128Deblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.Code128Deblur is int value)
            view.Code128Deblur = value;
    }

    private static void MapSetCode128Deblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.Code128Deblur = value);
    }

    private static void MapQRDeblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.QrDeblur is int value)
            view.QRDeblur = value;
    }

    private static void MapSetQRDeblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.QrDeblur = value);
    }

    private static void MapQREffort(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.QrEffort is int value)
            view.QREffort = value;
    }

    private static void MapSetQREffort(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.QrEffort = value);
    }

    private static void MapQRSmartGrid(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.QrSmartGrid is int value)
            view.QRSmartGrid = value;
    }

    private static void MapSetQRSmartGrid(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.QrSmartGrid = value);
    }

    private static void MapDatamatrixDeblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.DataMatrixDeblur is int value)
            view.DatamatrixDeblur = value;
    }

    private static void MapSetDatamatrixDeblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.DataMatrixDeblur = value);
    }

    private static void MapDatamatrixEffort(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.DataMatrixEffort is int value)
            view.DatamatrixEffort = value;
    }

    private static void MapSetDatamatrixEffort(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.DataMatrixEffort = value);
    }

    private static void MapDatamatrixSmartGrid(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.DataMatrixSmartGrid is int value)
            view.DatamatrixSmartGrid = value;
    }

    private static void MapSetDatamatrixSmartGrid(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.DataMatrixSmartGrid = value);
    }

    private static void MapAztecDeblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.AztecDeblur is int value)
            view.AztecDeblur = value;
    }

    private static void MapSetAztecDeblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.AztecDeblur = value);
    }

    private static void MapAztecSmartGrid(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.AztecSmartGrid is int value)
            view.AztecSmartGrid = value;
    }

    private static void MapSetAztecSmartGrid(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.AztecSmartGrid = value);
    }

    private static void MapPDF417Deblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.Pdf417Deblur is int value)
            view.PDF417Deblur = value;
    }

    private static void MapSetPDF417Deblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.Pdf417Deblur = value);
    }

    private static void MapPDF417Effort(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.Pdf417Effort is int value)
            view.PDF417Effort = value;
    }

    private static void MapSetPDF417Effort(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.Pdf417Effort = value);
    }

    private static void MapOCRTextLanguages(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig?.OcrTextLanguages is { } languages)
            view.OCRTextLanguages = languages.ToArray();
    }

    private static void MapSetOCRTextLanguages(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string[] languages)
            handler.SetDecoderSetting(d => d.OcrTextLanguages = languages.ToArray());
    }

    private static void MapDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinDecoderConfig is { } decoderConfig)
            view.DecodingTimeoutMs = decoderConfig.DecodingTimeoutMs;
    }

    // A decoder setting: applied to the native decoder at once (its Config.DecodingTimeoutMs, outside AR mode or with
    // a scan layout)
    private static void MapSetDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
            handler.SetDecoderSetting(d => d.DecodingTimeoutMs = value);
    }

    // The SDK's value now (DecoderConfig.DecodingTimeoutMs); null before the SDK has its config
    public int? GetDecodingTimeoutMs() => WinDecoderConfig?.DecodingTimeoutMs;

    private static void MapSetBarcodeTypeDecodingMethod(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is BarcodeDecodingMethodEventArgs args && MapBarcodeTypeToWin(args.BarcodeType) is { } winType)
        {
            var method = args.DecodingMethod switch
            {
                Enums.DecodingMethod.Segmented => global::Barkoder.Windows.Models.DecodingMethod.Segmented,
                Enums.DecodingMethod.Line => global::Barkoder.Windows.Models.DecodingMethod.Line,
                Enums.DecodingMethod.LineAndSegmented => global::Barkoder.Windows.Models.DecodingMethod.LineAndSegmented,
                _ => global::Barkoder.Windows.Models.DecodingMethod.Default,
            };
            handler.SetDecoderSetting(d => d.SetDecodingMethod(winType, method));
        }
    }

    // The SDK's value now (DecoderConfig's decoding methods; a type never set has the native default, Default); null
    // before the SDK has its config or for Layout
    public Enums.DecodingMethod? GetBarcodeTypeDecodingMethod(Enums.BarcodeType barcodeType)
    {
        if ((WinDecoderConfig is not { } decoderConfig) || (MapBarcodeTypeToWin(barcodeType) is not { } winType))
            return null;
        if (!decoderConfig.GetDecodingMethods().TryGetValue(winType, out var method))
            return Enums.DecodingMethod.Default;
        return method switch
        {
            global::Barkoder.Windows.Models.DecodingMethod.Segmented => Enums.DecodingMethod.Segmented,
            global::Barkoder.Windows.Models.DecodingMethod.Line => Enums.DecodingMethod.Line,
            global::Barkoder.Windows.Models.DecodingMethod.LineAndSegmented => Enums.DecodingMethod.LineAndSegmented,
            _ => Enums.DecodingMethod.Default,
        };
    }

    public bool IsShowFrameCandidatesEnabled() => _config?.FrameCandidatesEnabled ?? false;

    private static void MapSetShowFrameCandidates(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled && handler._config != null)
        {
            handler._config.FrameCandidatesEnabled = enabled;
            handler.ApplyConfigLive();
        }
    }

    private static void MapSetCustomOptionString(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is ValueTuple<string, string> option && handler._winBarkoderView != null)
        {
            try
            {
                handler._winBarkoderView.SetCustomOptionString(option.Item1, option.Item2);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] SetCustomOptionString error: {ex.Message}");
            }
        }
    }

    public string GetCustomOptionString(string optionName)
    {
        try
        {
            return _winBarkoderView?.GetCustomOptionString(optionName) ?? string.Empty;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Barkoder] GetCustomOptionString error: {ex.Message}");
            return string.Empty;
        }
    }

    // Location and result confirmation

    private static void MapLocationCornerRadius(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
            view.LocationCornerRadius = handler._config.LocationCornerRadius;
    }

    private static void MapSetLocationCornerRadius(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler._config != null)
            handler._config.LocationCornerRadius = (float)value;
    }

    private static void MapResultConfirmationCount(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
            view.ResultConfirmationCount = handler._config.ResultConfirmationCount;
    }

    private static void MapSetResultConfirmationCount(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler._config != null)
            handler._config.ResultConfirmationCount = value;
    }

    private static void MapResultConfirmationMinDurationMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
            view.ResultConfirmationMinDurationMs = handler._config.ResultConfirmationMinDurationMs;
    }

    private static void MapSetResultConfirmationMinDurationMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler._config != null)
            handler._config.ResultConfirmationMinDurationMs = value;
    }

    private static void MapResultConfirmationTimeoutMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
            view.ResultConfirmationTimeoutMs = handler._config.ResultConfirmationTimeoutMs;
    }

    private static void MapSetResultConfirmationTimeoutMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler._config != null)
            handler._config.ResultConfirmationTimeoutMs = value;
    }

    // AR

    private static void MapARLocationTransitionAcceleration(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARLocationTransitionAcceleration = ar.LocationTransitionAcceleration;
    }

    private static void MapSetARLocationTransitionAcceleration(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler.WinARConfig is { } ar)
            ar.LocationTransitionAcceleration = (float)value;
    }

    private static void MapARLocationTransitionDeceleration(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARLocationTransitionDeceleration = ar.LocationTransitionDeceleration;
    }

    private static void MapSetARLocationTransitionDeceleration(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler.WinARConfig is { } ar)
            ar.LocationTransitionDeceleration = (float)value;
    }

    private static void MapARUseGyroscope(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARUseGyroscope = ar.UseGyroscope;
    }

    private static void MapSetARUseGyroscope(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
            ar.UseGyroscope = value;
    }

    private static void MapARHideOutsideScanArea(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARHideOutsideScanArea = ar.HideOutsideScanArea;
    }

    private static void MapSetARHideOutsideScanArea(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
            ar.HideOutsideScanArea = value;
    }

    private static void MapARSkipTrackedRegions(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARSkipTrackedRegions = ar.SkipTrackedRegions;
    }

    private static void MapSetARSkipTrackedRegions(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
            ar.SkipTrackedRegions = value;
    }

    private static void MapARSkipRefreshMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARSkipRefreshMs = ar.SkipRefreshMs;
    }

    private static void MapSetARSkipRefreshMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
            ar.SkipRefreshMs = value;
    }

    private static void MapARSkipMaxResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARSkipMaxResults = ar.SkipMaxResults;
    }

    private static void MapSetARSkipMaxResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
            ar.SkipMaxResults = value;
    }

    private static void MapARSkipMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARSkipMaxSpeedPercent = ar.SkipMaxSpeedPercent;
    }

    private static void MapSetARSkipMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler.WinARConfig is { } ar)
            ar.SkipMaxSpeedPercent = (float)value;
    }

    private static void MapARSkipLookWhileMoving(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARSkipLookWhileMoving = ar.SkipLookWhileMoving;
    }

    private static void MapSetARSkipLookWhileMoving(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
            ar.SkipLookWhileMoving = value;
    }

    private static void MapARShowSkippedShade(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARShowSkippedShade = ar.ShowSkippedShade;
    }

    private static void MapSetARShowSkippedShade(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool value && handler.WinARConfig is { } ar)
            ar.ShowSkippedShade = value;
    }

    private static void MapARAppearDurationMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARAppearDurationMs = ar.AppearDurationMs;
    }

    private static void MapSetARAppearDurationMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
            ar.AppearDurationMs = value;
    }

    private static void MapARAppearStartPercent(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARAppearStartPercent = ar.AppearStartPercent;
    }

    private static void MapSetARAppearStartPercent(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
            ar.AppearStartPercent = value;
    }

    private static void MapARAppearCurve(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARAppearCurve = ar.AppearCurve;
    }

    private static void MapSetARAppearCurve(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
            ar.AppearCurve = value;
    }

    private static void MapARCornerRadius(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARCornerRadius = ar.CornerRadius;
    }

    private static void MapSetARCornerRadius(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler.WinARConfig is { } ar)
            ar.CornerRadius = (float)value;
    }

    private static void MapARRevealMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARRevealMaxSpeedPercent = ar.RevealMaxSpeedPercent;
    }

    private static void MapSetARRevealMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler.WinARConfig is { } ar)
            ar.RevealMaxSpeedPercent = (float)value;
    }

    private static void MapARGlideMaxJump(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARGlideMaxJump = ar.GlideMaxJump;
    }

    private static void MapSetARGlideMaxJump(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is double value && handler.WinARConfig is { } ar)
            ar.GlideMaxJump = (float)value;
    }

    private static void MapARPredictionMaxMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARPredictionMaxMs = ar.PredictionMaxMs;
    }

    private static void MapSetARPredictionMaxMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
            ar.PredictionMaxMs = value;
    }

    private static void MapARDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.WinARConfig is { } ar)
            view.ARDecodingTimeoutMs = ar.DecodingTimeoutMs;
    }

    // A decoder setting: applied to the native decoder at once (its Config.DecodingTimeoutMs, in AR mode)
    private static void MapSetARDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler.WinARConfig is { } ar)
        {
            ar.DecodingTimeoutMs = value;
            handler.ApplyConfigLive();
        }
    }

    // The SDK's value now (BarkoderARConfig.DecodingTimeoutMs); null before the SDK has its config
    public int? GetARDecodingTimeoutMs() => WinARConfig?.DecodingTimeoutMs;

    // Camera exposure

    private static void MapROIExposureMetering(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._winBarkoderView != null)
            view.ROIExposureMetering = handler._winBarkoderView.ROIExposureMetering;
    }

    private static void MapSetROIExposureMetering(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value)
        {
            handler.EnsureBarkoderView();
            handler._winBarkoderView!.ROIExposureMetering = value;
        }
    }

    private static void MapSetExposureCompensationSequence(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is float[] sequence)
        {
            handler.EnsureBarkoderView();
            handler._winBarkoderView!.SetExposureCompensationSequence(sequence);
        }
    }

    // Result confirmation reset on a new barcode (read by the SDK on every frame)

    private static void MapResultConfirmationResetOnNewBarcodeMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler._config != null)
            view.ResultConfirmationResetOnNewBarcodeMs = handler._config.ResultConfirmationResetOnNewBarcodeMs;
    }

    private static void MapSetResultConfirmationResetOnNewBarcodeMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is int value && handler._config != null)
            handler._config.ResultConfirmationResetOnNewBarcodeMs = value;
    }
}

#endif
