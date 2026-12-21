using System;
using Plugin.Maui.Barkoder.Enums;
using Plugin.Maui.Barkoder.Handlers;
using Plugin.Maui.Barkoder.Interfaces;
using Barkoder;
using System.Text.RegularExpressions;
using System.Xml;
using Newtonsoft.Json;

namespace Plugin.Maui.Barkoder.Controls;

// This static class provides the extension methods for VisualElement
public static class ViewReadyExtensions
{
    // The implementation for WhenLoadedAsync, WhenHandlerReadyAsync, WhenSizedAsync, 
    // and WhenReadyAsync goes here, exactly as you have it.

    public static Task WhenLoadedAsync(this VisualElement v, CancellationToken ct = default)
    {
        // ... (implementation from your code)
        if (v.IsLoaded) return Task.CompletedTask;

        var tcs = new TaskCompletionSource();
        EventHandler handler = null!;
        handler = (_, __) =>
        {
            v.Loaded -= handler;
            tcs.TrySetResult();
        };
        v.Loaded += handler;

        if (ct.CanBeCanceled)
            ct.Register(() =>
            {
                v.Loaded -= handler;
                tcs.TrySetCanceled(ct);
            });

        return tcs.Task;
    }

    public static Task WhenHandlerReadyAsync(this VisualElement v, CancellationToken ct = default)
    {
        // ... (implementation from your code)
        if (v.Handler is not null) return Task.CompletedTask;

        var tcs = new TaskCompletionSource();
        EventHandler handler = null!;
        handler = (_, __) =>
        {
            if (v.Handler is null) return;
            v.HandlerChanged -= handler;
            tcs.TrySetResult();
        };
        v.HandlerChanged += handler;

        if (ct.CanBeCanceled)
            ct.Register(() =>
            {
                v.HandlerChanged -= handler;
                tcs.TrySetCanceled(ct);
            });

        return tcs.Task;
    }

    public static Task WhenSizedAsync(this VisualElement v, CancellationToken ct = default)
    {
        // ... (implementation from your code)
        if (v.Width > 0 && v.Height > 0 && v.IsLoaded) return Task.CompletedTask;

        var tcs = new TaskCompletionSource();
        EventHandler handler = null!;
        handler = (_, __) =>
        {
            if (!v.IsLoaded) return;
            if (v.Width <= 0 || v.Height <= 0) return;
            v.SizeChanged -= handler;
            tcs.TrySetResult();
        };
        v.SizeChanged += handler;

        if (ct.CanBeCanceled)
            ct.Register(() =>
            {
                v.SizeChanged -= handler;
                tcs.TrySetCanceled(ct);
            });

        return tcs.Task;
    }

    /// <summary> 
    /// "Ready" for controls that need the native view + a real size. 
    /// </summary> 
    public static async Task whenScannerReady(this VisualElement v, CancellationToken ct = default)
    {
        await v.WhenLoadedAsync(ct);
        await v.WhenHandlerReadyAsync(ct);
        await v.WhenSizedAsync(ct);
    }
}

public class BarkoderView : View
{
    private List<BarcodeTypeEventArgs> BarcodeTypes;

    /// <summary>
    /// Initializes a new instance of the BarkoderView class.
    /// </summary>
    public BarkoderView()
    {
        BarcodeTypes = new List<BarcodeTypeEventArgs>();

        foreach (BarcodeType barcodeType in Enum.GetValues(typeof(BarcodeType)))
        {
            BarcodeTypes.Add(new BarcodeTypeEventArgs(barcodeType, false));
        }
    }

    public void SetCustomOption(string optionName, int optionValue)
    {
        Handler?.Invoke(nameof(SetCustomOption), (optionName, optionValue));
    }

    /// <summary>
    /// Sets a custom decoder option that takes a string value. Android, iOS and Windows.
    /// </summary>
    public void SetCustomOptionString(string optionName, string optionValue)
    {
        Handler?.Invoke(nameof(SetCustomOptionString), (optionName, optionValue));
    }

    /// <summary>
    /// The string value of a custom decoder option. Android, iOS and Windows (an empty string elsewhere).
    /// </summary>
    public string GetCustomOptionString(string optionName)
    {
#if ANDROID || WINDOWS || IOS || MACCATALYST
        if (Handler is Controls.BarkoderViewHandler handler)
            return handler.GetCustomOptionString(optionName);
#endif
        return string.Empty;
    }

  
    public void SetDynamicExposure(int dynamicExposure)
    {
        Handler?.Invoke(nameof(SetDynamicExposure), dynamicExposure);
    }

    public void SetCamera(BarkoderCameraPosition position)
    {
        Handler?.Invoke(nameof(SetCamera), position);
    }

    /// <summary>
    /// Gets a list of available cameras on the device. Available on Mac Catalyst and Windows.
    /// Returns a list of dictionaries, each containing "id" and "name" keys.
    /// </summary>
    public List<Dictionary<string, string>> GetAvailableCameras()
    {
        if (Handler is Controls.BarkoderViewHandler handler)
            return handler.GetAvailableCameras();

        return new List<Dictionary<string, string>>();
    }

    /// <summary>
    /// Sets the active camera by its device ID (obtained from GetAvailableCameras).
    /// Available on Mac Catalyst and Windows.
    /// </summary>
    public void SetCameraById(string cameraId)
    {
        Handler?.Invoke(nameof(BarkoderView.SetCameraByIdRequested), cameraId);
    }

    public void SetCentricFocusAndExposure(bool enabled)
    {
        Handler?.Invoke(nameof(SetCentricFocusAndExposure), enabled);
    }

    public void SetUPCE1expandToUPCA(bool enabled)
    {
        Handler?.Invoke(nameof(SetUPCE1expandToUPCA), enabled);
    }

    public void SetUPCEexpandToUPCA(bool enabled)
    {
        Handler?.Invoke(nameof(SetUPCEexpandToUPCA), enabled);
    }

    public void SetVideoStabilization(bool enabled)
    {
        Handler?.Invoke(nameof(SetVideoStabilization), enabled);
    }

    public void InitCameraProperties()
    {
        Handler?.Invoke(nameof(InitCameraProperties), null);
    }

    public void SetShowDuplicatesLocation(bool enabled)
    {
        Handler?.Invoke(nameof(SetShowDuplicatesLocation), enabled);
    }

    public float GetCurrentZoomFactor()
    {
        if (Handler is Controls.BarkoderViewHandler handler)
            return handler.GetCurrentZoomFactor();

        return -1f;
    }

    public event EventHandler? StartCameraRequested;
    public event EventHandler<IBarkoderDelegate>? StartScanningRequested;
    public event EventHandler<IBarkoderDelegate>? ScanImageRequest;
    public event EventHandler? StopScanningRequested;
    public event EventHandler? SelectVisibleBarcodesRequested;
    public event EventHandler? ConfigureCloseButtonRequested;
    public event EventHandler? ConfigureFlashButtonRequested;
    public event EventHandler? ConfigureZoomButtonRequested;
    public event EventHandler? CaptureImageRequested;
    public event EventHandler? PauseScanningRequested;
    public event EventHandler? FreezeScanningRequested;
    public event EventHandler? UnfreezeScanningRequested;
    public event EventHandler? ResetARCacheRequested;
    public event EventHandler<bool>? FlashEnableRequested;
    public event EventHandler<float>? SetZoomFactorRequested;
    public event EventHandler<bool>? SetPinchToZoomEnabledRequested;
    public event EventHandler<bool>? SetRegionOfInterestVisibleRequested;
    public event EventHandler<float>? SetRoiLineWidthRequested;
    public event EventHandler<bool>? SetCloseSessionOnResultEnabledRequested;
    public event EventHandler<bool>? SetARContinueScanningOnLimitRequested;
    public event EventHandler<bool>? SetAREmitResultsAtSessionEndOnlyRequested;
    public event EventHandler<bool>? SetImageResultEnabledRequested;
    public event EventHandler<bool>? SetARImageResultEnabledRequested;
    public event EventHandler<bool>? SetLocationInPreviewEnabledRequested;
    public event EventHandler<bool>? SetLocationInImageResultEnabledRequested;
    public event EventHandler<bool>? SetBeepOnSuccessEnabledRequested;
    public event EventHandler<bool>? SetScanningIndicatorAlwaysVisibleRequested;
    public event EventHandler<bool>? SetVibrateOnSuccessEnabledRequested;
    public event EventHandler<string>? SetLocationLineColorRequested;
    public event EventHandler<string>? SetARSelectedLocationLineColorRequested;
    public event EventHandler<string>? SetARNonSelectedLocationLineColorRequested;
    public event EventHandler<string>? SetARNonSelectedHeaderTextColorRequested;
    public event EventHandler<string>? SetARSelectedHeaderTextColorRequested;
    public event EventHandler<double>? SetARHeaderVerticalTextMarginRequested;
    public event EventHandler<double>? SetARHeaderHorizontalTextMarginRequested;
    public event EventHandler<string>? SetRoiLineColorRequested;
    public event EventHandler<string>? SetRoiOverlayBackgroundColorRequested;
    public event EventHandler<string>? SetScanningIndicatorColorHexRequested;
    public event EventHandler<double>? SetLocationLineWidthRequested;
    public event EventHandler<double>? SetARSelectedLocationLineWidthRequested;
    public event EventHandler<double>? SetARNonSelectedLocationLineWidthRequested;
    public event EventHandler<double>? SetARLocationTransitionSpeedRequested;
    public event EventHandler<double>? SetScanningIndicatorLineWidthRequested;
    public event EventHandler<int[]>? SetRegionOfInterestRequested;
    public event EventHandler<BarkoderResolution>? SetBarkoderResolutionRequested;
    public event EventHandler<BarkoderARMode>? SetBarkoderARModeRequested;
    public event EventHandler<BarkoderARHeaderShowMode>? SetBarkoderARHeaderShowModeRequested;
    public event EventHandler<BarkoderARLocationType>? SetBarkoderARLocationTypeRequested;
    public event EventHandler<BarkoderAROverlayRefresh>? SetBarkoderARoverlayRefreshRequested;
    public event EventHandler<BarkoderRoiCenterMark>? SetBarkoderRoiCenterMarkRequested;
    public event EventHandler<DecodingSpeed>? SetDecodingSpeedRequested;
    public event EventHandler<FormattingType>? SetFormattingTypeRequested;
    public event EventHandler<MsiChecksumType>? SetMsiChecksumTypeRequested;
    public event EventHandler<MsiChecksumType>? SetCode11ChecksumTypeRequested;
    public event EventHandler<MsiChecksumType>? SetCode39ChecksumTypeRequested;
    public event EventHandler<bool>? SetIdDocumentMasterChecksumEnabledRequested;
    public event EventHandler<string>? SetEncodingCharacterSetRequested;
    public event EventHandler<string>? SetARHeaderTextFormatRequested;
    public event EventHandler<bool>? SetDatamatrixDpmModeEnabledRequested;
    public event EventHandler<bool>? SetQRDpmModeEnabledRequested;
    public event EventHandler<bool>? SetQRMicroDpmModeEnabledRequested;
    public event EventHandler<bool>? SetUpcEanDeblurEnabledRequested;
    public event EventHandler<bool>? SetEnableMisshaped1DEnabledRequested;
    public event EventHandler<bool>? SetBarcodeThumbnailOnResultEnabledRequested;
    public event EventHandler<bool>? SetARBarcodeThumbnailOnResultEnabledRequested;
    public event EventHandler<int>? SetMaximumResultsCountRequested;
    public event EventHandler<int>? SetARResultLimitRequested;
    public event EventHandler<int>? SetResultDisappearanceDelayMsRequested;
    public event EventHandler<double>? SetARHeaderHeightRequested;
    public event EventHandler<double>? SetARHeaderMaxTextHeightRequested;
    public event EventHandler<double>? SetARHeaderMinTextHeightRequested;
    public event EventHandler<int>? SetScanningIndicatorAnimationModeRequested;
    public event EventHandler<int>? SetDuplicatesDelayMsRequested;
    public event EventHandler<BarcodeTypeEventArgs>? SetBarcodeTypeEnabledRequested;
    public event EventHandler<bool>? SetEnableVINRestrictionsRequested;
    public event EventHandler<bool>? SetARDoubleTapToFreezeEnabledRequested;
    public event EventHandler<bool>? SetARReturnOnlyMatchedResultsRequested;
    public event EventHandler<bool>? SetARDisplayOnlyMatchedResultsRequested;
    public event EventHandler<string>? SetDecoderMatchFilterRequested;
    public event EventHandler<bool>? SetDecoderReturnOnlyMatchedResultsRequested;
    public event EventHandler<int>? SetThresholdBetweenDuplicatesScansRequested;
    public event EventHandler<int>? SetPowerSavingModeRequested;
    public event EventHandler<int>? SetEnableCompositeRequested;
    public event EventHandler<BarcodeRangeEventArg>? SetBarcodeTypeLengthRangeRequested;
    public event EventHandler<string>? ConfigureBarkoderRequested;
    public event EventHandler<string>? SetCameraByIdRequested;

    // SDK 1.7.3 decoder settings. Android, iOS and Windows.
    public event EventHandler<string>? SetScanLayoutRequested;
    public event EventHandler<int>? SetCode128DeblurRequested;
    public event EventHandler<int>? SetQRDeblurRequested;
    public event EventHandler<int>? SetQREffortRequested;
    public event EventHandler<int>? SetQRSmartGridRequested;
    public event EventHandler<int>? SetDatamatrixDeblurRequested;
    public event EventHandler<int>? SetDatamatrixEffortRequested;
    public event EventHandler<int>? SetDatamatrixSmartGridRequested;
    public event EventHandler<int>? SetAztecDeblurRequested;
    public event EventHandler<int>? SetAztecSmartGridRequested;
    public event EventHandler<int>? SetPDF417DeblurRequested;
    public event EventHandler<int>? SetPDF417EffortRequested;
    public event EventHandler<string[]>? SetOCRTextLanguagesRequested;
    public event EventHandler<int>? SetDecodingTimeoutMsRequested;
    public event EventHandler<BarcodeDecodingMethodEventArgs>? SetBarcodeTypeDecodingMethodRequested;
    public event EventHandler<bool>? SetShowFrameCandidatesRequested;
    public event EventHandler? ResetScanLayoutRequested;
    public event EventHandler<float[]>? SetExposureCompensationSequenceRequested;
    public event EventHandler? AcceptScanLayoutRequested;
    public event EventHandler<ScanLayoutButtonsEventArgs>? ConfigureScanLayoutButtonsRequested;

    /// <summary>
    /// Raised on the main thread when the scan layout's state changes: fields read, missing, whether it can be
    /// accepted or reset. Raised once ConfigureScanLayoutButtons has been called. Android, iOS and Windows.
    /// </summary>
    public event EventHandler<ScanLayoutState>? ScanLayoutStateChanged;

    internal void RaiseScanLayoutStateChanged(ScanLayoutState state)
    {
        ScanLayoutStateChanged?.Invoke(this, state);
    }

    // SDK 1.7.3 settings: Android, iOS and Windows
    public event EventHandler<double>? SetLocationCornerRadiusRequested;
    public event EventHandler<int>? SetResultConfirmationCountRequested;
    public event EventHandler<int>? SetResultConfirmationMinDurationMsRequested;
    public event EventHandler<int>? SetResultConfirmationTimeoutMsRequested;
    public event EventHandler<double>? SetARLocationTransitionAccelerationRequested;
    public event EventHandler<double>? SetARLocationTransitionDecelerationRequested;
    public event EventHandler<bool>? SetARUseGyroscopeRequested;
    public event EventHandler<bool>? SetARHideOutsideScanAreaRequested;
    public event EventHandler<bool>? SetARSkipTrackedRegionsRequested;
    public event EventHandler<int>? SetARSkipRefreshMsRequested;
    public event EventHandler<int>? SetARSkipMaxResultsRequested;
    public event EventHandler<double>? SetARSkipMaxSpeedPercentRequested;
    public event EventHandler<bool>? SetARSkipLookWhileMovingRequested;
    public event EventHandler<bool>? SetARShowSkippedShadeRequested;
    public event EventHandler<int>? SetARAppearDurationMsRequested;
    public event EventHandler<int>? SetARAppearStartPercentRequested;
    public event EventHandler<int>? SetARAppearCurveRequested;
    public event EventHandler<double>? SetARCornerRadiusRequested;
    public event EventHandler<double>? SetARRevealMaxSpeedPercentRequested;
    public event EventHandler<double>? SetARGlideMaxJumpRequested;
    public event EventHandler<int>? SetARPredictionMaxMsRequested;
    public event EventHandler<int>? SetARDecodingTimeoutMsRequested;
    public event EventHandler<bool>? SetARScanLayoutAutoAcceptRequested;
    public event EventHandler<bool>? SetARScanLayoutTextInsideRequested;
    public event EventHandler<int>? SetROIExposureMeteringRequested;

    // SDK 1.7.3 settings: Android, iOS and Windows
    public event EventHandler<int>? SetResultConfirmationResetOnNewBarcodeMsRequested;

    // Bindable properties


   
  

public static BindableProperty RegionOfInterestVisibleProperty = BindableProperty.Create(nameof(RegionOfInterestVisible)
    , typeof(bool)
    , typeof(BarkoderView)
    , true
    , defaultBindingMode: BindingMode.TwoWay);

    // No default key (was "Default_License_key"): a view mapped before its key arrived set the SDK up with that
    // placeholder first, and the SDK then called home on every scanner screen. Give the key once with UseBarkoder.
    public static BindableProperty LicenseKeyProperty = BindableProperty.Create(nameof(LicenseKey)
    , typeof(string)
    , typeof(BarkoderView)
    , null);

    public static BindableProperty VersionProperty = BindableProperty.Create(nameof(Version)
    , typeof(string)
    , typeof(BarkoderView)
    , "1.0");

    public static BindableProperty LibVersionProperty = BindableProperty.Create(nameof(LibVersion)
   , typeof(string)
   , typeof(BarkoderView)
   , "1.0");

    public static BindableProperty DeviceIdProperty = BindableProperty.Create(nameof(DeviceId)
   , typeof(string)
   , typeof(BarkoderView)
   , "");

    public static BindableProperty IsFlashAvailableProperty = BindableProperty.Create(nameof(RegionOfInterestVisible)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty MaxZoomFactorProperty = BindableProperty.Create(nameof(MaxZoomFactor)
    , typeof(double)
    , typeof(BarkoderView)
    , 0.0);

    public static BindableProperty LocationLineColorHexProperty = BindableProperty.Create(nameof(LocationLineColorHex)
    , typeof(string)
    , typeof(BarkoderView)
    , "#000000");

    public static BindableProperty ARNonSelectedLocationLineColorHexProperty = BindableProperty.Create(nameof(ARNonSelectedLocationLineColorHex)
  , typeof(string)
  , typeof(BarkoderView)
  , "#000000");

    public static BindableProperty ARSelectedLocationLineColorHexProperty = BindableProperty.Create(nameof(ARSelectedLocationLineColorHex)
 , typeof(string)
 , typeof(BarkoderView)
 , "#000000");

    public static BindableProperty ARSelectedHeaderTextColorHexProperty = BindableProperty.Create(nameof(ARSelectedHeaderTextColorHex)
, typeof(string)
, typeof(BarkoderView)
, "#000000");

    public static BindableProperty ARNonSelectedHeaderTextColorHexProperty = BindableProperty.Create(nameof(ARNonSelectedHeaderTextColorHex)
, typeof(string)
, typeof(BarkoderView)
, "#000000");

    public static BindableProperty RoiLineColorHexProperty = BindableProperty.Create(nameof(RoiLineColorHex)
    , typeof(string)
    , typeof(BarkoderView)
    , "#000000");

    public static BindableProperty ScanningIndicatorColorHexProperty = BindableProperty.Create(nameof(ScanningIndicatorLineColorHex)
   , typeof(string)
   , typeof(BarkoderView)
   , "#000000");

    public static BindableProperty RoiOverlayBackgroundColorHexProperty = BindableProperty.Create(nameof(RoiOverlayBackgroundColorHex)
    , typeof(string)
    , typeof(BarkoderView)
    , "#80000000");

    public static BindableProperty EncodingCharacterSetProperty = BindableProperty.Create(nameof(EncodingCharacterSet)
    , typeof(string)
    , typeof(BarkoderView)
    , "N/A");

    public static BindableProperty ARHeaderTextFormatProperty = BindableProperty.Create(nameof(ARHeaderTextFormat)
  , typeof(string)
  , typeof(BarkoderView)
  , "N/A");

    public static BindableProperty LocationLineWidthProperty = BindableProperty.Create(nameof(LocationLineWidth)
    , typeof(double)
    , typeof(BarkoderView)
    , 0.0);

    public static BindableProperty ARSelectedLocationLineWidthProperty = BindableProperty.Create(nameof(ARSelectedLocationLineWidth)
   , typeof(double)
   , typeof(BarkoderView)
   , 0.0);

    public static BindableProperty ARNonSelectedLocationLineWidthProperty = BindableProperty.Create(nameof(ARNonSelectedLocationLineWidth)
  , typeof(double)
  , typeof(BarkoderView)
  , 0.0);

    public static BindableProperty ARLocationTransitionSpeedProperty = BindableProperty.Create(nameof(ARLocationTransitionSpeed)
, typeof(double)
, typeof(BarkoderView)
, 0.0);

    public static BindableProperty ScanningIndicatorLineWidthProperty = BindableProperty.Create(nameof(ScanningIndicatorLineWidth)
    , typeof(double)
    , typeof(BarkoderView)
    , 0.0);

    public static BindableProperty RoiLineWidthProperty = BindableProperty.Create(nameof(RoiLineWidth)
    , typeof(double)
    , typeof(BarkoderView)
    , 0.0);

    public static BindableProperty ImageResultEnabledProperty = BindableProperty.Create(nameof(ImageResultEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty ARImageResultEnabledProperty = BindableProperty.Create(nameof(ARImageResultEnabled)
   , typeof(bool)
   , typeof(BarkoderView)
   , false);

    public static BindableProperty LocationInImageResultEnabledProperty = BindableProperty.Create(nameof(LocationInImageResultEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty LocationInPreviewEnabledProperty = BindableProperty.Create(nameof(LocationInPreviewEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty PinchToZoomEnabledProperty = BindableProperty.Create(nameof(PinchToZoomEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty BeepOnSuccessEnabledProperty = BindableProperty.Create(nameof(BeepOnSuccessEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty ScanningIndicatorAlwaysVisibleProperty = BindableProperty.Create(nameof(ScanningIndicatorAlwaysVisibleEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty VibrateOnSuccessEnabledProperty = BindableProperty.Create(nameof(VibrateOnSuccessEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty CloseSessionOnResultEnabledProperty = BindableProperty.Create(nameof(CloseSessionOnResultEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty ARContinueScanningOnLimitProperty = BindableProperty.Create(nameof(ARContinueScanningOnLimit)
   , typeof(bool)
   , typeof(BarkoderView)
   , false);

    public static BindableProperty AREmitResultsAtSessionEndOnlyProperty = BindableProperty.Create(nameof(AREmitResultsAtSessionEndOnly)
, typeof(bool)
, typeof(BarkoderView)
, false);

    public static BindableProperty BarkoderResolutionProperty = BindableProperty.Create(nameof(BarkoderResolution)
    , typeof(BarkoderResolution)
    , typeof(BarkoderView)
    , BarkoderResolution.HD);

    public static BindableProperty BarkoderARModeProperty = BindableProperty.Create(nameof(BarkoderARMode)
   , typeof(BarkoderARMode)
   , typeof(BarkoderView)
   , BarkoderARMode.OFF);

    public static BindableProperty BarkoderARHeaderShowModeProperty = BindableProperty.Create(nameof(BarkoderARHeaderShowMode)
, typeof(BarkoderARHeaderShowMode)
, typeof(BarkoderView)
, BarkoderARHeaderShowMode.ONSELECTED);

    public static BindableProperty BarkoderARLocationTypeProperty = BindableProperty.Create(nameof(BarkoderARLocationType)
, typeof(BarkoderARLocationType)
, typeof(BarkoderView)
, BarkoderARLocationType.TIGHT);

    public static BindableProperty BarkoderARoverlayRefreshProperty = BindableProperty.Create(nameof(BarkoderAROverlayRefresh)
, typeof(BarkoderAROverlayRefresh)
, typeof(BarkoderView)
, BarkoderAROverlayRefresh.NORMAL);

    public static BindableProperty BarkoderRoiCenterMarkProperty = BindableProperty.Create(nameof(BarkoderRoiCenterMark)
    , typeof(BarkoderRoiCenterMark)
    , typeof(BarkoderView)
    , BarkoderRoiCenterMark.NONE);

    public static BindableProperty DecodingSpeedProperty = BindableProperty.Create(nameof(DecodingSpeed)
    , typeof(DecodingSpeed)
    , typeof(BarkoderView)
    , DecodingSpeed.Normal);

    public static BindableProperty FormattingTypeProperty = BindableProperty.Create(nameof(FormattingType)
    , typeof(FormattingType)
    , typeof(BarkoderView)
    , FormattingType.Automatic);

    public static BindableProperty MsiChecksumTypeProperty = BindableProperty.Create(nameof(MsiChecksumType)
    , typeof(MsiChecksumType)
    , typeof(BarkoderView)
    , MsiChecksumType.Mod10);

    public static BindableProperty Code11ChecksumTypeProperty = BindableProperty.Create(nameof(Code11ChecksumType)
    , typeof(Code11ChecksumType)
    , typeof(BarkoderView)
    , Code11ChecksumType.Disabled);

    public static BindableProperty Code39ChecksumTypeProperty = BindableProperty.Create(nameof(Code39ChecksumType)
    , typeof(Code39ChecksumType)
    , typeof(BarkoderView)
    , Code39ChecksumType.Disabled);

    public static BindableProperty IdDocumentMasterChecksumEnabledProperty = BindableProperty.Create(nameof(IdDocumentMasterCheckSumEnabled)
   , typeof(bool)
   , typeof(BarkoderView)
   , false);

    public static BindableProperty DatamatrixDpmModeEnabledProperty = BindableProperty.Create(nameof(DatamatrixDpmModeEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty QRDpmModeEnabledProperty = BindableProperty.Create(nameof(QRDpmModeEnabled)
   , typeof(bool)
   , typeof(BarkoderView)
   , false);

    public static BindableProperty QRMicroDpmModeEnabledProperty = BindableProperty.Create(nameof(QRMIcroDpmModeEnabled)
   , typeof(bool)
   , typeof(BarkoderView)
   , false);

    public static BindableProperty UpcEanDeblurEnabledProperty = BindableProperty.Create(nameof(UpcEanDeblurEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty EnableMisshaped1DEnabledProperty = BindableProperty.Create(nameof(EnableMisshaped1DEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty BarcodeThumbnailOnResultEnabledProperty = BindableProperty.Create(nameof(BarcodeThumbnailOnResultEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty ARBarcodeThumbnailOnResultEnabledProperty = BindableProperty.Create(nameof(ARBarcodeThumbnailOnResultEnabled)
  , typeof(bool)
  , typeof(BarkoderView)
  , false);

    public static BindableProperty MaximumResultsCountProperty = BindableProperty.Create(nameof(MaximumResultsCount)
    , typeof(int)
    , typeof(BarkoderView)
    , 0);

    public static BindableProperty ARResultLimitProperty = BindableProperty.Create(nameof(ARResultLimit)
   , typeof(int)
   , typeof(BarkoderView)
   , 0);

    public static BindableProperty ResultDisappearanceDelayMsProperty = BindableProperty.Create(nameof(ResultDisappearanceDelayMs)
   , typeof(int)
   , typeof(BarkoderView)
   , 0);

    public static BindableProperty HeaderARVerticalTextMarginProperty = BindableProperty.Create(nameof(HeaderARVerticalTextMargin)
  , typeof(double)
  , typeof(BarkoderView)
  , 0.0);

    public static BindableProperty HeaderARHorizontalTextMarginProperty = BindableProperty.Create(nameof(HeaderARHorizontalTextMargin)
  , typeof(double)
  , typeof(BarkoderView)
  , 0.0);

    public static BindableProperty ARHeaderHeightProperty = BindableProperty.Create(nameof(ARHeaderHeight)
 , typeof(double)
 , typeof(BarkoderView)
 , 0.0);

    public static BindableProperty ARHeaderMaxTextHeightProperty = BindableProperty.Create(nameof(ARHeaderMaxTextHeight)
, typeof(double)
, typeof(BarkoderView)
, 0.0);
    public static BindableProperty ARHeaderMinTextHeightProperty = BindableProperty.Create(nameof(ARHeaderMinTextHeight)
, typeof(double)
, typeof(BarkoderView)
, 0.0);

    public static BindableProperty ScanningIndicatorAnimationModeProperty = BindableProperty.Create(nameof(ScanningIndicatorAnimationMode)
    , typeof(int)
    , typeof(BarkoderView)
    , 0);

    public static BindableProperty DuplicatesDelayMsProperty = BindableProperty.Create(nameof(DuplicatesDelayMs)
    , typeof(int)
    , typeof(BarkoderView)
    , 0);

    public static BindableProperty VINRestrictionsEnabledProperty = BindableProperty.Create(nameof(VINRestrictionsEnabled)
    , typeof(bool)
    , typeof(BarkoderView)
    , false);

    public static BindableProperty ARDoubleTapToFreezeEnabledProperty = BindableProperty.Create(nameof(ARDoubleTapToFreezeEnabled)
, typeof(bool)
, typeof(BarkoderView)
, false);

    public static BindableProperty ARReturnOnlyMatchedResultsProperty = BindableProperty.Create(nameof(ARReturnOnlyMatchedResults)
, typeof(bool)
, typeof(BarkoderView)
, false);

    public static BindableProperty ARDisplayOnlyMatchedResultsProperty = BindableProperty.Create(nameof(ARDisplayOnlyMatchedResults)
, typeof(bool)
, typeof(BarkoderView)
, false);

    public static BindableProperty DecoderMatchFilterProperty = BindableProperty.Create(nameof(DecoderMatchFilter)
, typeof(string)
, typeof(BarkoderView)
, string.Empty);

    public static BindableProperty DecoderReturnOnlyMatchedResultsProperty = BindableProperty.Create(nameof(DecoderReturnOnlyMatchedResults)
, typeof(bool)
, typeof(BarkoderView)
, false);

    public static BindableProperty ThresholdBetweenDuplicatesScansProperty = BindableProperty.Create(nameof(ThresholdBetweenDuplicatesScans)
    , typeof(int)
    , typeof(BarkoderView)
    , 0);

    public static BindableProperty PowerSavingModeProperty = BindableProperty.Create(nameof(PowerSavingMode)
  , typeof(int)
  , typeof(BarkoderView)
  , 0);

    public static BindableProperty EnableCompositeProperty = BindableProperty.Create(nameof(EnableComposite)
   , typeof(int)
   , typeof(BarkoderView)
   , 0);

    public static BindableProperty RegionOfInterestProperty = BindableProperty.Create(nameof(RegionOfInterest)
    , typeof((int, int, int, int))
    , typeof(BarkoderView)
    , (0, 0, 0, 0),
    defaultBindingMode: BindingMode.TwoWay);

    public static readonly BindableProperty IsIdDocumentMasterChecksumEnabledProperty =
   BindableProperty.Create(nameof(IsIdDocumentMasterChecksumEnabled), typeof(bool), typeof(BarkoderView), false);

    public static readonly BindableProperty IsDatamatrixDpmModeEnabledProperty =
    BindableProperty.Create(nameof(IsDatamatrixDpmModeEnabled), typeof(bool), typeof(BarkoderView), false);

    public static readonly BindableProperty IsQRDpmModeEnabledProperty =
        BindableProperty.Create(nameof(IsQRDpmModeEnabled), typeof(bool), typeof(BarkoderView), false);

    public static readonly BindableProperty IsQRMicroDpmModeEnabledProperty =
        BindableProperty.Create(nameof(IsQRMicroDpmModeEnabled), typeof(bool), typeof(BarkoderView), false);

    // SDK 1.7.3 decoder settings (Android, iOS and Windows). The defaults are the SDK's own.
    public static BindableProperty ScanLayoutProperty =
        BindableProperty.Create(nameof(ScanLayout), typeof(string), typeof(BarkoderView), string.Empty);

    public static BindableProperty Code128DeblurProperty =
        BindableProperty.Create(nameof(Code128Deblur), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty QRDeblurProperty =
        BindableProperty.Create(nameof(QRDeblur), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty QREffortProperty =
        BindableProperty.Create(nameof(QREffort), typeof(int), typeof(BarkoderView), -1);

    public static BindableProperty QRSmartGridProperty =
        BindableProperty.Create(nameof(QRSmartGrid), typeof(int), typeof(BarkoderView), -1);

    public static BindableProperty DatamatrixDeblurProperty =
        BindableProperty.Create(nameof(DatamatrixDeblur), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty DatamatrixEffortProperty =
        BindableProperty.Create(nameof(DatamatrixEffort), typeof(int), typeof(BarkoderView), -1);

    public static BindableProperty DatamatrixSmartGridProperty =
        BindableProperty.Create(nameof(DatamatrixSmartGrid), typeof(int), typeof(BarkoderView), -1);

    public static BindableProperty AztecDeblurProperty =
        BindableProperty.Create(nameof(AztecDeblur), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty AztecSmartGridProperty =
        BindableProperty.Create(nameof(AztecSmartGrid), typeof(int), typeof(BarkoderView), -1);

    public static BindableProperty PDF417DeblurProperty =
        BindableProperty.Create(nameof(PDF417Deblur), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty PDF417EffortProperty =
        BindableProperty.Create(nameof(PDF417Effort), typeof(int), typeof(BarkoderView), -1);

    public static BindableProperty OCRTextLanguagesProperty =
        BindableProperty.Create(nameof(OCRTextLanguages), typeof(string[]), typeof(BarkoderView), Array.Empty<string>());

    public static BindableProperty DecodingTimeoutMsProperty =
        BindableProperty.Create(nameof(DecodingTimeoutMs), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty LocationCornerRadiusProperty =
        BindableProperty.Create(nameof(LocationCornerRadius), typeof(double), typeof(BarkoderView), 4.0);

    public static BindableProperty ResultConfirmationCountProperty =
        BindableProperty.Create(nameof(ResultConfirmationCount), typeof(int), typeof(BarkoderView), 1);

    public static BindableProperty ResultConfirmationMinDurationMsProperty =
        BindableProperty.Create(nameof(ResultConfirmationMinDurationMs), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty ResultConfirmationTimeoutMsProperty =
        BindableProperty.Create(nameof(ResultConfirmationTimeoutMs), typeof(int), typeof(BarkoderView), 1000);

    public static BindableProperty ARLocationTransitionAccelerationProperty =
        BindableProperty.Create(nameof(ARLocationTransitionAcceleration), typeof(double), typeof(BarkoderView), 0.3);

    public static BindableProperty ARLocationTransitionDecelerationProperty =
        BindableProperty.Create(nameof(ARLocationTransitionDeceleration), typeof(double), typeof(BarkoderView), 0.5);

    public static BindableProperty ARUseGyroscopeProperty =
        BindableProperty.Create(nameof(ARUseGyroscope), typeof(bool), typeof(BarkoderView), false);

    public static BindableProperty ARHideOutsideScanAreaProperty =
        BindableProperty.Create(nameof(ARHideOutsideScanArea), typeof(bool), typeof(BarkoderView), true);

    public static BindableProperty ARSkipTrackedRegionsProperty =
        BindableProperty.Create(nameof(ARSkipTrackedRegions), typeof(bool), typeof(BarkoderView), false);

    public static BindableProperty ARSkipRefreshMsProperty =
        BindableProperty.Create(nameof(ARSkipRefreshMs), typeof(int), typeof(BarkoderView), 1500);

    public static BindableProperty ARSkipMaxResultsProperty =
        BindableProperty.Create(nameof(ARSkipMaxResults), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty ARSkipMaxSpeedPercentProperty =
        BindableProperty.Create(nameof(ARSkipMaxSpeedPercent), typeof(double), typeof(BarkoderView), 5.0);

    public static BindableProperty ARSkipLookWhileMovingProperty =
        BindableProperty.Create(nameof(ARSkipLookWhileMoving), typeof(bool), typeof(BarkoderView), false);

    public static BindableProperty ARShowSkippedShadeProperty =
        BindableProperty.Create(nameof(ARShowSkippedShade), typeof(bool), typeof(BarkoderView), true);

    public static BindableProperty ARAppearDurationMsProperty =
        BindableProperty.Create(nameof(ARAppearDurationMs), typeof(int), typeof(BarkoderView), 150);

    public static BindableProperty ARAppearStartPercentProperty =
        BindableProperty.Create(nameof(ARAppearStartPercent), typeof(int), typeof(BarkoderView), 108);

    public static BindableProperty ARAppearCurveProperty =
        BindableProperty.Create(nameof(ARAppearCurve), typeof(int), typeof(BarkoderView), 0);

    public static BindableProperty ARCornerRadiusProperty =
        BindableProperty.Create(nameof(ARCornerRadius), typeof(double), typeof(BarkoderView), 4.0);

    public static BindableProperty ARRevealMaxSpeedPercentProperty =
        BindableProperty.Create(nameof(ARRevealMaxSpeedPercent), typeof(double), typeof(BarkoderView), 2.0);

    public static BindableProperty ARGlideMaxJumpProperty =
        BindableProperty.Create(nameof(ARGlideMaxJump), typeof(double), typeof(BarkoderView), 2.0);

    public static BindableProperty ARPredictionMaxMsProperty =
        BindableProperty.Create(nameof(ARPredictionMaxMs), typeof(int), typeof(BarkoderView), 120);

    public static BindableProperty ARDecodingTimeoutMsProperty =
        BindableProperty.Create(nameof(ARDecodingTimeoutMs), typeof(int), typeof(BarkoderView), 400);

    public static BindableProperty ARScanLayoutAutoAcceptProperty =
        BindableProperty.Create(nameof(ARScanLayoutAutoAccept), typeof(bool), typeof(BarkoderView), false);

    public static BindableProperty ARScanLayoutTextInsideProperty =
        BindableProperty.Create(nameof(ARScanLayoutTextInside), typeof(bool), typeof(BarkoderView), true);

    public static BindableProperty ROIExposureMeteringProperty =
        BindableProperty.Create(nameof(ROIExposureMetering), typeof(int), typeof(BarkoderView), 0);

    // SDK 1.7.3 settings: Android, iOS and Windows. The defaults are the SDK's own.
    public static BindableProperty ResultConfirmationResetOnNewBarcodeMsProperty =
        BindableProperty.Create(nameof(ResultConfirmationResetOnNewBarcodeMs), typeof(int), typeof(BarkoderView), 0);


    // Properties


    /// <summary>
    /// Retrieves the version of the Barkoder library.
    /// </summary>
    public string Version
    {
        get => (string)GetValue(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    public string LibVersion
    {
        get => (string)GetValue(LibVersionProperty);
        set => SetValue(LibVersionProperty, value);
    }

    public string DeviceId
    {
        get => (string)GetValue(DeviceIdProperty);
        set => SetValue(DeviceIdProperty, value);
    }

    /// <summary>
    /// Optional: this view's own license key. Leave it unset and give the app's key once at startup with
    /// <c>UseBarkoder("…")</c>; set it only when this view needs a different license than the app.
    /// </summary>
    public string LicenseKey
    {
        get => (string)GetValue(LicenseKeyProperty);
        set => SetValue(LicenseKeyProperty, value);
    }

    // The placeholder older versions used as the default; still treated as "no key" if an app sets it.
    internal const string LegacyPlaceholderKey = "Default_License_key";

    /// <summary>The key the handlers set the SDK up with: this view's own, else the app's (UseBarkoder), else none.</summary>
    internal string? EffectiveLicenseKey =>
        !string.IsNullOrWhiteSpace(LicenseKey) && LicenseKey != LegacyPlaceholderKey ? LicenseKey.Trim() : Plugin.Maui.Barkoder.BarkoderLicense.Key;

    /// <summary>
    /// Checks or sets if the region of interest (ROI) is visible.
    /// </summary>
    public bool RegionOfInterestVisible
    {
        get => (bool)GetValue(RegionOfInterestVisibleProperty);
        set
        {
            SetValue(RegionOfInterestVisibleProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetRegionOfInterestVisibleRequested), value);
        }
    }

    /// <summary>
    /// Checks whether the device has a built-in flash (torch) that can be used for illumination during barcode scanning.
    /// </summary>
    public bool IsFlashAvailable
    {
        get => (bool)GetValue(IsFlashAvailableProperty);
        set => SetValue(IsFlashAvailableProperty, value);
    }

    /// <summary>
    /// Retrieves or sets the maximum available zoom factor for the device's camera.
    /// </summary>
    public double MaxZoomFactor
    {
        get => (double)GetValue(MaxZoomFactorProperty);
        set
        {
            SetValue(MaxZoomFactorProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetZoomFactorRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the hexadecimal color code representing the line color used to indicate the location of detected barcodes.
    /// </summary>
    public string LocationLineColorHex
    {
        get => (string)GetValue(LocationLineColorHexProperty);
        set
        {
            SetValue(LocationLineColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetLocationLineColorRequested), value);
        }
    }

    public string ARNonSelectedLocationLineColorHex
    {
        get => (string)GetValue(ARNonSelectedLocationLineColorHexProperty);
        set
        {
            SetValue(ARNonSelectedLocationLineColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARNonSelectedLocationLineColorRequested), value);
        }
    }

    public string ARSelectedLocationLineColorHex
    {
        get => (string)GetValue(ARSelectedLocationLineColorHexProperty);
        set
        {
            SetValue(ARSelectedLocationLineColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSelectedLocationLineColorRequested), value);
        }
    }

    public string ARSelectedHeaderTextColorHex
    {
        get => (string)GetValue(ARSelectedHeaderTextColorHexProperty);
        set
        {
            SetValue(ARSelectedHeaderTextColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSelectedHeaderTextColorRequested), value);
        }
    }

    public string ARNonSelectedHeaderTextColorHex
    {
        get => (string)GetValue(ARNonSelectedHeaderTextColorHexProperty);
        set
        {
            SetValue(ARNonSelectedHeaderTextColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARNonSelectedHeaderTextColorRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the hexadecimal color code representing the line color of the Region of Interest (ROI) on the camera preview.
    /// </summary>
    public string RoiLineColorHex
    {
        get => (string)GetValue(RoiLineColorHexProperty);
        set
        {
            SetValue(RoiLineColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetRoiLineColorRequested), value);
        }
    }

    public string ScanningIndicatorLineColorHex
    {
        get => (string)GetValue(ScanningIndicatorColorHexProperty);
        set
        {
            SetValue(ScanningIndicatorColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetScanningIndicatorColorHexRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the hexadecimal color code representing the background color of the overlay within the Region of Interest (ROI) on the camera preview.
    /// </summary>
    public string RoiOverlayBackgroundColorHex
    {
        get => (string)GetValue(RoiOverlayBackgroundColorHexProperty);
        set
        {
            SetValue(RoiOverlayBackgroundColorHexProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetRoiOverlayBackgroundColorRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the character set used for encoding barcode data.
    /// </summary>
    public string EncodingCharacterSet
    {
        get => (string)GetValue(EncodingCharacterSetProperty);
        set
        {
            SetValue(EncodingCharacterSetProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetEncodingCharacterSetRequested), value);
        }
    }

    public string ARHeaderTextFormat
    {
        get => (string)GetValue(ARHeaderTextFormatProperty);
        set
        {
            SetValue(ARHeaderTextFormatProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHeaderTextFormatRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the current width setting for the lines indicating the location of detected barcodes on the camera feed.
    /// </summary>
    public double LocationLineWidth
    {
        get => (double)GetValue(LocationLineWidthProperty);
        set
        {
            SetValue(LocationLineWidthProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetLocationLineWidthRequested), value);
        }
    }

    public double ARSelectedLocationLineWidth
    {
        get => (double)GetValue(ARSelectedLocationLineWidthProperty);
        set
        {
            SetValue(ARSelectedLocationLineWidthProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSelectedLocationLineWidthRequested), value);
        }
    }

    public double ARNonSelectedLocationLineWidth
    {
        get => (double)GetValue(ARNonSelectedLocationLineWidthProperty);
        set
        {
            SetValue(ARNonSelectedLocationLineWidthProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARNonSelectedLocationLineWidthRequested), value);
        }
    }

    public double ARLocationTransitionSpeed
    {
        get => (double)GetValue(ARLocationTransitionSpeedProperty);
        set
        {
            SetValue(ARLocationTransitionSpeedProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARLocationTransitionSpeedRequested), value);
        }
    }

    public double ScanningIndicatorLineWidth
    {
        get => (double)GetValue(ScanningIndicatorLineWidthProperty);
        set
        {
            SetValue(ScanningIndicatorLineWidthProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetScanningIndicatorLineWidthRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the current width setting for the lines outlining the Region of Interest (ROI) on the camera preview.
    /// </summary>
    public double RoiLineWidth
    {
        get => (double)GetValue(RoiLineWidthProperty);
        set
        {
            SetValue(RoiLineWidthProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetRoiLineWidthRequested), value);
        }
    }

    /// <summary>
    /// Checks or sets if image result is enabled.
    /// </summary>
    public bool ImageResultEnabled
    {
        get => (bool)GetValue(ImageResultEnabledProperty);
        set
        {
            SetValue(ImageResultEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetImageResultEnabledRequested), value);
        }
    }

    public bool ARImageResultEnabled
    {
        get => (bool)GetValue(ARImageResultEnabledProperty);
        set
        {
            SetValue(ARImageResultEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARImageResultEnabledRequested), value);
        }
    }

    /// <summary>
    /// Checks or sets if location in image result is enabled.
    /// </summary>
    public bool LocationInImageResultEnabled
    {
        get => (bool)GetValue(LocationInImageResultEnabledProperty);
        set
        {
            SetValue(LocationInImageResultEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetLocationInImageResultEnabledRequested), value);
        }
    }

    /// <summary>
    /// Checks if location in preview is enabled.
    /// </summary>
    public bool LocationInPreviewEnabled
    {
        get => (bool)GetValue(LocationInPreviewEnabledProperty);
        set
        {
            SetValue(LocationInPreviewEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetLocationInPreviewEnabledRequested), value);
        }
    }

    /// <summary>
    /// Checks or sets if pinch to zoom is enabled.
    /// </summary>
    public bool PinchToZoomEnabled
    {
        get => (bool)GetValue(PinchToZoomEnabledProperty);
        set
        {
            SetValue(PinchToZoomEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetPinchToZoomEnabledRequested), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether a beep sound is played on successful barcode scanning.
    /// </summary>
    public bool BeepOnSuccessEnabled
    {
        get => (bool)GetValue(BeepOnSuccessEnabledProperty);
        set
        {
            SetValue(BeepOnSuccessEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBeepOnSuccessEnabledRequested), value);
        }
    }

    public bool ScanningIndicatorAlwaysVisibleEnabled
    {
        get => (bool)GetValue(ScanningIndicatorAlwaysVisibleProperty);
        set
        {
            SetValue(ScanningIndicatorAlwaysVisibleProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetScanningIndicatorAlwaysVisibleRequested), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether vibration is enabled on successful barcode scanning.
    /// </summary>
    public bool VibrateOnSuccessEnabled
    {
        get => (bool)GetValue(VibrateOnSuccessEnabledProperty);
        set
        {
            SetValue(VibrateOnSuccessEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetVibrateOnSuccessEnabledRequested), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the session is closed upon detecting a result during barcode scanning.
    /// </summary>
    public bool CloseSessionOnResultEnabled
    {
        get => (bool)GetValue(CloseSessionOnResultEnabledProperty);
        set
        {
            SetValue(CloseSessionOnResultEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetCloseSessionOnResultEnabledRequested), value);
        }
    }

    public bool ARContinueScanningOnLimit
    {
        get => (bool)GetValue(ARContinueScanningOnLimitProperty);
        set
        {
            SetValue(ARContinueScanningOnLimitProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARContinueScanningOnLimitRequested), value);
        }
    }

    public bool AREmitResultsAtSessionEndOnly
    {
        get => (bool)GetValue(AREmitResultsAtSessionEndOnlyProperty);
        set
        {
            SetValue(AREmitResultsAtSessionEndOnlyProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetAREmitResultsAtSessionEndOnlyRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the resolution for barcode scanning.
    /// </summary>
    public BarkoderResolution BarkoderResolution
    {
        get => (BarkoderResolution)GetValue(BarkoderResolutionProperty);
        set
        {
            SetValue(BarkoderResolutionProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarkoderResolutionRequested), value);
        }
    }

    public BarkoderARMode BarkoderARMode
    {
        get => (BarkoderARMode)GetValue(BarkoderARModeProperty);
        set
        {
            SetValue(BarkoderARModeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarkoderARModeRequested), value);
        }
    }

    public BarkoderARHeaderShowMode BarkoderARHeaderShowMode
    {
        get => (BarkoderARHeaderShowMode)GetValue(BarkoderARHeaderShowModeProperty);
        set
        {
            SetValue(BarkoderARHeaderShowModeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarkoderARHeaderShowModeRequested), value);
        }
    }

    public BarkoderARLocationType BarkoderARLocationType
    {
        get => (BarkoderARLocationType)GetValue(BarkoderARLocationTypeProperty);
        set
        {
            SetValue(BarkoderARLocationTypeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarkoderARLocationTypeRequested), value);
        }
    }


    public BarkoderAROverlayRefresh BarkoderAROverlayRefresh
    {
        get => (BarkoderAROverlayRefresh)GetValue(BarkoderARoverlayRefreshProperty);
        set
        {
            SetValue(BarkoderARoverlayRefreshProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarkoderARoverlayRefreshRequested), value);
        }
    }

    public BarkoderRoiCenterMark BarkoderRoiCenterMark
    {
        get => (BarkoderRoiCenterMark)GetValue(BarkoderRoiCenterMarkProperty);
        set
        {
            SetValue(BarkoderRoiCenterMarkProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarkoderRoiCenterMarkRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the current decoding speed setting for barcode scanning.
    /// </summary>
    public DecodingSpeed DecodingSpeed
    {
        get => (DecodingSpeed)GetValue(DecodingSpeedProperty);
        set
        {
            SetValue(DecodingSpeedProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDecodingSpeedRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the formatting type used for presenting decoded barcode data..
    /// </summary>
    public FormattingType FormattingType
    {
        get => (FormattingType)GetValue(FormattingTypeProperty);
        set
        {
            SetValue(FormattingTypeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetFormattingTypeRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the MSI checksum type.
    /// </summary>
    public MsiChecksumType MsiChecksumType
    {
        get => (MsiChecksumType)GetValue(MsiChecksumTypeProperty);
        set
        {
            SetValue(MsiChecksumTypeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetMsiChecksumTypeRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the Code11 checksum type.
    /// </summary>
    public Code11ChecksumType Code11ChecksumType
    {
        get => (Code11ChecksumType)GetValue(Code11ChecksumTypeProperty);
        set
        {
            SetValue(Code11ChecksumTypeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetCode11ChecksumTypeRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the checksum type for Code 39 barcodes.
    /// </summary>
    public Code39ChecksumType Code39ChecksumType
    {
        get => (Code39ChecksumType)GetValue(Code39ChecksumTypeProperty);
        set
        {
            SetValue(Code39ChecksumTypeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetCode39ChecksumTypeRequested), value);
        }
    }


    public bool IdDocumentMasterCheckSumEnabled
    {
        get => (bool)GetValue(IdDocumentMasterChecksumEnabledProperty);
        set
        {
            SetValue(IdDocumentMasterChecksumEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetIdDocumentMasterChecksumEnabledRequested), value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether Direct Part Marking (DPM) mode is enabled for Datamatrix barcodes.
    /// </summary>
    public bool DatamatrixDpmModeEnabled
    {
        get => (bool)GetValue(DatamatrixDpmModeEnabledProperty);
        set
        {
            SetValue(DatamatrixDpmModeEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDatamatrixDpmModeEnabledRequested), value);
        }
    }

    public bool QRDpmModeEnabled
    {
        get => (bool)GetValue(QRDpmModeEnabledProperty);
        set
        {
            SetValue(QRDpmModeEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetQRDpmModeEnabledRequested), value);
        }
    }

    public bool QRMIcroDpmModeEnabled
    {
        get => (bool)GetValue(QRMicroDpmModeEnabledProperty);
        set
        {
            SetValue(QRMicroDpmModeEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetQRMicroDpmModeEnabledRequested), value);
        }
    }

    public bool IsIdDocumentMasterChecksumEnabled
    {
        get => (bool)GetValue(IsIdDocumentMasterChecksumEnabledProperty);
        set => SetValue(IsIdDocumentMasterChecksumEnabledProperty, value);
    }

    public bool IsDatamatrixDpmModeEnabled
    {
        get => (bool)GetValue(IsDatamatrixDpmModeEnabledProperty);
        set => SetValue(IsDatamatrixDpmModeEnabledProperty, value);
    }

    public bool IsQRDpmModeEnabled
    {
        get => (bool)GetValue(IsQRDpmModeEnabledProperty);
        set => SetValue(IsQRDpmModeEnabledProperty, value);
    }

    public bool IsQRMicroDpmModeEnabled
    {
        get => (bool)GetValue(IsQRMicroDpmModeEnabledProperty);
        set => SetValue(IsQRMicroDpmModeEnabledProperty, value);
    }

    /// <summary>
    /// The scan layout the decoder reads its fields by; results of it come back as <see cref="BarcodeType.Layout"/>.
    /// Empty (the default) means no scan layout. Android, iOS and Windows.
    /// </summary>
    public string ScanLayout
    {
        get => (string)GetValue(ScanLayoutProperty);
        set
        {
            SetValue(ScanLayoutProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetScanLayoutRequested), value ?? string.Empty);
        }
    }

    /// <summary>
    /// Deblur level for Code 128 (SDK default 0). Android, iOS and Windows.
    /// </summary>
    public int Code128Deblur
    {
        get => (int)GetValue(Code128DeblurProperty);
        set
        {
            SetValue(Code128DeblurProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetCode128DeblurRequested), value);
        }
    }

    /// <summary>
    /// Deblur level for QR (SDK default 0). Android, iOS and Windows.
    /// </summary>
    public int QRDeblur
    {
        get => (int)GetValue(QRDeblurProperty);
        set
        {
            SetValue(QRDeblurProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetQRDeblurRequested), value);
        }
    }

    /// <summary>
    /// Decoding effort for QR (SDK default -1). Android, iOS and Windows.
    /// </summary>
    public int QREffort
    {
        get => (int)GetValue(QREffortProperty);
        set
        {
            SetValue(QREffortProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetQREffortRequested), value);
        }
    }

    /// <summary>
    /// Smart grid for QR (SDK default -1). Android, iOS and Windows.
    /// </summary>
    public int QRSmartGrid
    {
        get => (int)GetValue(QRSmartGridProperty);
        set
        {
            SetValue(QRSmartGridProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetQRSmartGridRequested), value);
        }
    }

    /// <summary>
    /// Deblur level for Datamatrix (SDK default 0). Android, iOS and Windows.
    /// </summary>
    public int DatamatrixDeblur
    {
        get => (int)GetValue(DatamatrixDeblurProperty);
        set
        {
            SetValue(DatamatrixDeblurProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDatamatrixDeblurRequested), value);
        }
    }

    /// <summary>
    /// Decoding effort for Datamatrix (SDK default -1). Android, iOS and Windows.
    /// </summary>
    public int DatamatrixEffort
    {
        get => (int)GetValue(DatamatrixEffortProperty);
        set
        {
            SetValue(DatamatrixEffortProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDatamatrixEffortRequested), value);
        }
    }

    /// <summary>
    /// Smart grid for Datamatrix (SDK default -1). Android, iOS and Windows.
    /// </summary>
    public int DatamatrixSmartGrid
    {
        get => (int)GetValue(DatamatrixSmartGridProperty);
        set
        {
            SetValue(DatamatrixSmartGridProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDatamatrixSmartGridRequested), value);
        }
    }

    /// <summary>
    /// Deblur level for Aztec (SDK default 0). Android, iOS and Windows.
    /// </summary>
    public int AztecDeblur
    {
        get => (int)GetValue(AztecDeblurProperty);
        set
        {
            SetValue(AztecDeblurProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetAztecDeblurRequested), value);
        }
    }

    /// <summary>
    /// Smart grid for Aztec (SDK default -1). Android, iOS and Windows.
    /// </summary>
    public int AztecSmartGrid
    {
        get => (int)GetValue(AztecSmartGridProperty);
        set
        {
            SetValue(AztecSmartGridProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetAztecSmartGridRequested), value);
        }
    }

    /// <summary>
    /// Deblur level for PDF417 (SDK default 0). Android, iOS and Windows.
    /// </summary>
    public int PDF417Deblur
    {
        get => (int)GetValue(PDF417DeblurProperty);
        set
        {
            SetValue(PDF417DeblurProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetPDF417DeblurRequested), value);
        }
    }

    /// <summary>
    /// Decoding effort for PDF417 (SDK default -1). Android, iOS and Windows.
    /// </summary>
    public int PDF417Effort
    {
        get => (int)GetValue(PDF417EffortProperty);
        set
        {
            SetValue(PDF417EffortProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetPDF417EffortRequested), value);
        }
    }

    /// <summary>
    /// The languages OCR Text reads (empty by default, as in the SDK). Android, iOS and Windows.
    /// </summary>
    public string[] OCRTextLanguages
    {
        get => (string[])GetValue(OCRTextLanguagesProperty);
        set
        {
            var languages = value ?? Array.Empty<string>();
            SetValue(OCRTextLanguagesProperty, languages);
            Handler?.Invoke(nameof(BarkoderView.SetOCRTextLanguagesRequested), languages);
        }
    }

    /// <summary>
    /// The SDK's decoder Config.decodingTimeoutMs (default 0, no limit): the time limit of one frame's decoding, in
    /// milliseconds; when it is up, the frame gives the results read so far. In AR mode without a scan layout the
    /// <see cref="ARDecodingTimeoutMs"/> applies instead. Android, iOS and Windows.
    /// </summary>
    public int DecodingTimeoutMs
    {
        get => (int)GetValue(DecodingTimeoutMsProperty);
        set
        {
            SetValue(DecodingTimeoutMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDecodingTimeoutMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderConfig.LocationCornerRadius (default 4.0). Android, iOS and Windows.
    /// </summary>
    public double LocationCornerRadius
    {
        get => (double)GetValue(LocationCornerRadiusProperty);
        set
        {
            SetValue(LocationCornerRadiusProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetLocationCornerRadiusRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderConfig.ResultConfirmationCount (default 1). Android, iOS and Windows.
    /// </summary>
    public int ResultConfirmationCount
    {
        get => (int)GetValue(ResultConfirmationCountProperty);
        set
        {
            SetValue(ResultConfirmationCountProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetResultConfirmationCountRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderConfig.ResultConfirmationMinDurationMs (default 0). Android, iOS and Windows.
    /// </summary>
    public int ResultConfirmationMinDurationMs
    {
        get => (int)GetValue(ResultConfirmationMinDurationMsProperty);
        set
        {
            SetValue(ResultConfirmationMinDurationMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetResultConfirmationMinDurationMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderConfig.ResultConfirmationTimeoutMs (default 1000). Android, iOS and Windows.
    /// </summary>
    public int ResultConfirmationTimeoutMs
    {
        get => (int)GetValue(ResultConfirmationTimeoutMsProperty);
        set
        {
            SetValue(ResultConfirmationTimeoutMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetResultConfirmationTimeoutMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.LocationTransitionAcceleration (default 0.3). Android, iOS and Windows.
    /// </summary>
    public double ARLocationTransitionAcceleration
    {
        get => (double)GetValue(ARLocationTransitionAccelerationProperty);
        set
        {
            SetValue(ARLocationTransitionAccelerationProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARLocationTransitionAccelerationRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.LocationTransitionDeceleration (default 0.5). Android, iOS and Windows.
    /// </summary>
    public double ARLocationTransitionDeceleration
    {
        get => (double)GetValue(ARLocationTransitionDecelerationProperty);
        set
        {
            SetValue(ARLocationTransitionDecelerationProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARLocationTransitionDecelerationRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.UseGyroscope (default false). Android, iOS and Windows:
    /// Windows keeps the value (desktop cameras have no gyroscope: no effect there).
    /// </summary>
    public bool ARUseGyroscope
    {
        get => (bool)GetValue(ARUseGyroscopeProperty);
        set
        {
            SetValue(ARUseGyroscopeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARUseGyroscopeRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.HideOutsideScanArea (default true). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public bool ARHideOutsideScanArea
    {
        get => (bool)GetValue(ARHideOutsideScanAreaProperty);
        set
        {
            SetValue(ARHideOutsideScanAreaProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHideOutsideScanAreaRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.SkipTrackedRegions (default false). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public bool ARSkipTrackedRegions
    {
        get => (bool)GetValue(ARSkipTrackedRegionsProperty);
        set
        {
            SetValue(ARSkipTrackedRegionsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSkipTrackedRegionsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.SkipRefreshMs (default 1500). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public int ARSkipRefreshMs
    {
        get => (int)GetValue(ARSkipRefreshMsProperty);
        set
        {
            SetValue(ARSkipRefreshMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSkipRefreshMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.SkipMaxResults (default 0). Android, iOS and Windows:
    /// Windows keeps the value, but its AR tracker does not use it yet.
    /// </summary>
    public int ARSkipMaxResults
    {
        get => (int)GetValue(ARSkipMaxResultsProperty);
        set
        {
            SetValue(ARSkipMaxResultsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSkipMaxResultsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.SkipMaxSpeedPercent (default 5.0). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public double ARSkipMaxSpeedPercent
    {
        get => (double)GetValue(ARSkipMaxSpeedPercentProperty);
        set
        {
            SetValue(ARSkipMaxSpeedPercentProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSkipMaxSpeedPercentRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.SkipLookWhileMoving (default false). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public bool ARSkipLookWhileMoving
    {
        get => (bool)GetValue(ARSkipLookWhileMovingProperty);
        set
        {
            SetValue(ARSkipLookWhileMovingProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARSkipLookWhileMovingRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.ShowSkippedShade (default true). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public bool ARShowSkippedShade
    {
        get => (bool)GetValue(ARShowSkippedShadeProperty);
        set
        {
            SetValue(ARShowSkippedShadeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARShowSkippedShadeRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.AppearDurationMs (default 150). Android, iOS and Windows.
    /// </summary>
    public int ARAppearDurationMs
    {
        get => (int)GetValue(ARAppearDurationMsProperty);
        set
        {
            SetValue(ARAppearDurationMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARAppearDurationMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.AppearStartPercent (default 108). Android, iOS and Windows.
    /// </summary>
    public int ARAppearStartPercent
    {
        get => (int)GetValue(ARAppearStartPercentProperty);
        set
        {
            SetValue(ARAppearStartPercentProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARAppearStartPercentRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.AppearCurve (default 0). Android, iOS and Windows.
    /// </summary>
    public int ARAppearCurve
    {
        get => (int)GetValue(ARAppearCurveProperty);
        set
        {
            SetValue(ARAppearCurveProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARAppearCurveRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.CornerRadius (default 4.0). Android, iOS and Windows.
    /// </summary>
    public double ARCornerRadius
    {
        get => (double)GetValue(ARCornerRadiusProperty);
        set
        {
            SetValue(ARCornerRadiusProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARCornerRadiusRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.RevealMaxSpeedPercent (default 2.0). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public double ARRevealMaxSpeedPercent
    {
        get => (double)GetValue(ARRevealMaxSpeedPercentProperty);
        set
        {
            SetValue(ARRevealMaxSpeedPercentProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARRevealMaxSpeedPercentRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.GlideMaxJump (default 2.0). Android, iOS and Windows.
    /// </summary>
    public double ARGlideMaxJump
    {
        get => (double)GetValue(ARGlideMaxJumpProperty);
        set
        {
            SetValue(ARGlideMaxJumpProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARGlideMaxJumpRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.PredictionMaxMs (default 120). Android, iOS and Windows:
    /// Windows: with its AR tracker (bktrack.dll).
    /// </summary>
    public int ARPredictionMaxMs
    {
        get => (int)GetValue(ARPredictionMaxMsProperty);
        set
        {
            SetValue(ARPredictionMaxMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARPredictionMaxMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.DecodingTimeoutMs (default 400): the time limit of one camera frame's decoding in AR
    /// mode, in milliseconds; when it is up, the frame gives the results read so far. 0: no limit. The SDK does not
    /// apply it while a scan layout is set. Android, iOS and Windows (Windows: given to the native decoder's
    /// Config.DecodingTimeoutMs in AR mode).
    /// </summary>
    public int ARDecodingTimeoutMs
    {
        get => (int)GetValue(ARDecodingTimeoutMsProperty);
        set
        {
            SetValue(ARDecodingTimeoutMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARDecodingTimeoutMsRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.ScanLayoutAutoAccept (default false). Android, iOS and Windows.
    /// </summary>
    public bool ARScanLayoutAutoAccept
    {
        get => (bool)GetValue(ARScanLayoutAutoAcceptProperty);
        set
        {
            SetValue(ARScanLayoutAutoAcceptProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARScanLayoutAutoAcceptRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderArConfig.ScanLayoutTextInside (default true). Android and iOS (Windows keeps the value: its
    /// preview outlines the fields, without their text).
    /// </summary>
    public bool ARScanLayoutTextInside
    {
        get => (bool)GetValue(ARScanLayoutTextInsideProperty);
        set
        {
            SetValue(ARScanLayoutTextInsideProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARScanLayoutTextInsideRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderView.ROIExposureMetering (default 0). Android, iOS and Windows (the iOS SDK has a setter only:
    /// there this gives back the value last set).
    /// </summary>
    public int ROIExposureMetering
    {
        get => (int)GetValue(ROIExposureMeteringProperty);
        set
        {
            SetValue(ROIExposureMeteringProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetROIExposureMeteringRequested), value);
        }
    }

    /// <summary>
    /// The SDK's BarkoderConfig.ResultConfirmationResetOnNewBarcodeMs (default 0, off): while
    /// <see cref="ResultConfirmationCount"/> waits for more reads of a barcode, its count starts over when it has not
    /// been read for this long while other barcodes are. Android, iOS and Windows.
    /// </summary>
    public int ResultConfirmationResetOnNewBarcodeMs
    {
        get => (int)GetValue(ResultConfirmationResetOnNewBarcodeMsProperty);
        set
        {
            SetValue(ResultConfirmationResetOnNewBarcodeMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetResultConfirmationResetOnNewBarcodeMsRequested), value);
        }
    }


/// <summary>
/// Sets or retrieves the value indicating whether deblurring is enabled for UPC/EAN barcodes.
/// </summary>
public bool UpcEanDeblurEnabled
    {
        get => (bool)GetValue(UpcEanDeblurEnabledProperty);
        set
        {
            SetValue(UpcEanDeblurEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetUpcEanDeblurEnabledRequested), value);
        }
    }

    /// <summary>
    /// Checks if the detection of misshaped 1D barcodes is enabled.
    /// </summary>
    public bool EnableMisshaped1DEnabled
    {
        get => (bool)GetValue(EnableMisshaped1DEnabledProperty);
        set
        {
            SetValue(EnableMisshaped1DEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetEnableMisshaped1DEnabledRequested), value);
        }
    }

    /// <summary>
    /// Checks if the barcode thumbnail on result is enabled.
    /// </summary>
    public bool BarcodeThumbnailOnResultEnabled
    {
        get => (bool)GetValue(BarcodeThumbnailOnResultEnabledProperty);
        set
        {
            SetValue(BarcodeThumbnailOnResultEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetBarcodeThumbnailOnResultEnabledRequested), value);
        }
    }

    public bool ARBarcodeThumbnailOnResultEnabled
    {
        get => (bool)GetValue(ARBarcodeThumbnailOnResultEnabledProperty);
        set
        {
            SetValue(ARBarcodeThumbnailOnResultEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARBarcodeThumbnailOnResultEnabledRequested), value);
        }
    }

    /// <summary>
    /// Retrieves the maximum number of results to be returned from barcode scanning at once.
    /// </summary>
    public int MaximumResultsCount
    {
        get => (int)GetValue(MaximumResultsCountProperty);
        set
        {
            SetValue(MaximumResultsCountProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetMaximumResultsCountRequested), value);
        }
    }

    public int ARResultLimit
    {
        get => (int)GetValue(ARResultLimitProperty);
        set
        {
            SetValue(ARResultLimitProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARResultLimitRequested), value);
        }
    }

    public int ResultDisappearanceDelayMs
    {
        get => (int)GetValue(ResultDisappearanceDelayMsProperty);
        set
        {
            SetValue(ResultDisappearanceDelayMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetResultDisappearanceDelayMsRequested), value);
        }
    }

    public double HeaderARVerticalTextMargin
    {
        get => (double)GetValue(HeaderARVerticalTextMarginProperty);
        set
        {
            SetValue(HeaderARVerticalTextMarginProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHeaderVerticalTextMarginRequested), value);
        }
    }

    public double HeaderARHorizontalTextMargin
    {
        get => (double)GetValue(HeaderARHorizontalTextMarginProperty);
        set
        {
            SetValue(HeaderARHorizontalTextMarginProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHeaderHorizontalTextMarginRequested), value);
        }
    }

    public double ARHeaderHeight
    {
        get => (double)GetValue(ARHeaderHeightProperty);
        set
        {
            SetValue(ARHeaderHeightProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHeaderHeightRequested), value);
        }
    }
    public double ARHeaderMaxTextHeight
    {
        get => (double)GetValue(ARHeaderMaxTextHeightProperty);
        set
        {
            SetValue(ARHeaderMaxTextHeightProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHeaderMaxTextHeightRequested), value);
        }
    }
    public double ARHeaderMinTextHeight
    {
        get => (double)GetValue(ARHeaderMinTextHeightProperty);
        set
        {
            SetValue(ARHeaderMinTextHeightProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARHeaderMinTextHeightRequested), value);
        }
    }

    public int ScanningIndicatorAnimationMode
    {
        get => (int)GetValue(ScanningIndicatorAnimationModeProperty);
        set
        {
            SetValue(ScanningIndicatorAnimationModeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetScanningIndicatorAnimationModeRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the delay in milliseconds for considering duplicate barcodes during scanning.
    /// </summary>
    private int DuplicatesDelayMs
    {
        get => (int)GetValue(DuplicatesDelayMsProperty);
        set
        {
            SetValue(DuplicatesDelayMsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDuplicatesDelayMsRequested), value);
        }
    }

    /// <summary>
    /// Sets or checks if VIN restrictions are enabled.
    /// </summary>
    public bool VINRestrictionsEnabled
    {
        get => (bool)GetValue(VINRestrictionsEnabledProperty);
        set
        {
            SetValue(VINRestrictionsEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetEnableVINRestrictionsRequested), value);
        }
    }


    public bool ARDoubleTapToFreezeEnabled
    {
        get => (bool)GetValue(ARDoubleTapToFreezeEnabledProperty);
        set
        {
            SetValue(ARDoubleTapToFreezeEnabledProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARDoubleTapToFreezeEnabledRequested), value);
        }
    }

    public bool ARReturnOnlyMatchedResults
    {
        get => (bool)GetValue(ARReturnOnlyMatchedResultsProperty);
        set
        {
            SetValue(ARReturnOnlyMatchedResultsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARReturnOnlyMatchedResultsRequested), value);
        }
    }

    public bool ARDisplayOnlyMatchedResults
    {
        get => (bool)GetValue(ARDisplayOnlyMatchedResultsProperty);
        set
        {
            SetValue(ARDisplayOnlyMatchedResultsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetARDisplayOnlyMatchedResultsRequested), value);
        }
    }

    public string DecoderMatchFilter
    {
        get => (string)GetValue(DecoderMatchFilterProperty);
        set
        {
            SetValue(DecoderMatchFilterProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDecoderMatchFilterRequested), value);
        }
    }

    public bool DecoderReturnOnlyMatchedResults
    {
        get => (bool)GetValue(DecoderReturnOnlyMatchedResultsProperty);
        set
        {
            SetValue(DecoderReturnOnlyMatchedResultsProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetDecoderReturnOnlyMatchedResultsRequested), value);
        }
    }

    /// <summary>
    /// Retrieves the threshold between duplicate scans.
    /// </summary>
    public int ThresholdBetweenDuplicatesScans
    {
        get => (int)GetValue(ThresholdBetweenDuplicatesScansProperty);
        set
        {
            SetValue(ThresholdBetweenDuplicatesScansProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetThresholdBetweenDuplicatesScansRequested), value);
        }
    }

    public int PowerSavingMode
    {
        get => (int)GetValue(PowerSavingModeProperty);
        set
        {
            SetValue(PowerSavingModeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetPowerSavingModeRequested), value);
        }
    }

    public int EnableComposite
    {
        get => (int)GetValue(EnableCompositeProperty);
        set
        {
            SetValue(EnableCompositeProperty, value);
            Handler?.Invoke(nameof(BarkoderView.SetEnableCompositeRequested), value);
        }
    }

    /// <summary>
    /// Retrieves or sets the region of interest (ROI).
    /// </summary>
    public (int, int, int, int) RegionOfInterest
    {
        get => ((int, int, int, int))GetValue(RegionOfInterestProperty);
        set
        {
            SetValue(RegionOfInterestProperty, value);

            int[] roi = { value.Item1, value.Item2, value.Item3, value.Item4 };

            Handler?.Invoke(nameof(BarkoderView.SetRegionOfInterestRequested), roi);
        }
    }

    // Public methods

    /// <summary>
    /// Starts the camera for barcode scanning.
    /// </summary>
    public void StartCamera() {
        Handler?.Invoke(nameof(BarkoderView.StartCameraRequested));
    }

    /// <summary>
    /// Initiates the barcode scanning process, allowing the application to detect and decode barcodes from the device's camera feed.
    /// </summary>
    /// <param name="barkoderDelegate">The delegate to handle barcode scanning events.</param>
    public void StartScanning(IBarkoderDelegate barkoderDelegate)
    {
        Handler?.Invoke(nameof(BarkoderView.StartScanningRequested), barkoderDelegate);
    }

    public void ScanImage(string base64Image, IBarkoderDelegate barkoderDelegate)
    {
        // Pass both the delegate and the base64 string to the handler
        Handler?.Invoke(nameof(BarkoderView.ScanImageRequest), new { base64Image , barkoderDelegate });
    }

    /// <summary>
    /// Halts the barcode scanning process, stopping the camera from capturing and processing barcode information.
    /// </summary>
    public void StopScanning()
    {
        Handler?.Invoke(nameof(BarkoderView.StopScanningRequested));
    }

    public void SelectVisibleBarcodes()
    {
        Handler?.Invoke(nameof(BarkoderView.SelectVisibleBarcodesRequested));
    }


    public void ConfigureCloseButton(
     bool visible,
     float[] position,
     float iconSize,                
     string? tintColor,
     string? backgroundColor,
     float cornerRadius,
     float padding,
     bool useCustomIcon,
     string customIconBase64,
     Action? onClose)
    {
        Handler?.Invoke(nameof(ConfigureCloseButtonRequested), new
        {
            visible,
            position,
            iconSize,
            tintColor,
            backgroundColor,
            cornerRadius,
            padding,
            useCustomIcon,
            customIconBase64,
            onClose
        });
    }





    public void ConfigureFlashButton(
     bool visible,
     float[] position,
     float iconSize,
     string? tintColor,
     string? backgroundColor,
     float cornerRadius,
     float padding,
     bool useCustomIcon,
     string? customIconFlashOnBase64,
     string? customIconFlashOffBase64)
    {
        Handler?.Invoke(nameof(ConfigureFlashButtonRequested), new
        {
            visible,
            position,
            iconSize,
            tintColor,
            backgroundColor,
            cornerRadius,
            padding,
            useCustomIcon,
            customIconFlashOnBase64,
            customIconFlashOffBase64
        });
    }


    public void ConfigureZoomButton(
      bool visible,
      float[] position,
      float iconSize,
      string? tintColor,
      string? backgroundColor,
      float cornerRadius,
      float padding,
      bool useCustomIcon,
      string? customIconZoomedInBase64,
      string? customIconZoomedOutBase64,
      float zoomedInFactor,
      float zoomedOutFactor)
    {
        Handler?.Invoke(nameof(ConfigureZoomButtonRequested), new
        {
            visible,
            position,
            iconSize,
            tintColor,
            backgroundColor,
            cornerRadius,
            padding,
            useCustomIcon,
            customIconZoomedInBase64,
            customIconZoomedOutBase64,
            zoomedInFactor,
            zoomedOutFactor
        });
    }


    public void CaptureImage()
    {
        Handler?.Invoke(nameof(BarkoderView.CaptureImageRequested));
    }

    /// <summary>
    /// Temporarily suspends the barcode scanning process, pausing the camera feed without completely stopping the scanning session.
    /// </summary>
    public void PauseScanning()
    {
        Handler?.Invoke(nameof(BarkoderView.PauseScanningRequested));
    }

    public void UnfreezeScanning()
    {
        Handler?.Invoke(nameof(BarkoderView.UnfreezeScanningRequested));
    }

    public void FreezeScanning()
    {
        Handler?.Invoke(nameof(BarkoderView.FreezeScanningRequested));
    }

    public void ResetARCache()
    {
        Handler?.Invoke(nameof(BarkoderView.ResetARCacheRequested));
    }

    /// <summary>
    /// Enables or disables the device's flash (torch) for illumination during barcode scanning.
    /// </summary>
    /// <param name="enabled">True to enable the flash, false to disable it.</param>
    public void SetFlashEnabled(bool enabled)
    {
        Handler?.Invoke(nameof(BarkoderView.FlashEnableRequested), enabled);
    }

    /// <summary>
    /// Sets the zoom factor for the device's camera, adjusting the level of zoom during barcode scanning.
    /// </summary>
    /// <param name="zoomFactor">The zoom factor to set.</param>
    public void SetZoomFactor(float zoomFactor)
    {
        Handler?.Invoke(nameof(BarkoderView.SetZoomFactorRequested), zoomFactor);
    }

    /// <summary>
    /// Enables or disables the pinch-to-zoom feature for adjusting the zoom level during barcode scanning.
    /// </summary>
    /// <param name="enabled">True to enable pinch-to-zoom, false to disable it.</param>
    public void SetPinchToZoomEnabled(bool enabled)
    {
        PinchToZoomEnabled = enabled;
    }

    /// <summary>
    /// Sets the visibility of the Region of Interest (ROI) on the camera preview.
    /// </summary>
    /// <param name="visible">True to make the ROI visible, false to hide it.</param>
    public void SetRegionOfInterestVisible(bool visible)
    {
        RegionOfInterestVisible = visible;
    }

    /// <summary>
    /// Enables or disables the automatic closing of the scanning session upon detecting a barcode result.
    /// </summary>
    /// <param name="enabled">True to close the session on result detection, false otherwise.</param>
    public void SetCloseSessionOnResultEnabled(bool enabled)
    {
        CloseSessionOnResultEnabled = enabled;
    }

    public void SetARContinueScanningOnLimit(bool enabled)
    {
        ARContinueScanningOnLimit = enabled;
    }

    public void SetAREmitResultsAtSessionEndOnly(bool enabled)
    {
        AREmitResultsAtSessionEndOnly = enabled;
    }

    /// <summary>
    /// Enables or disables the capturing and processing of image data when a barcode is successfully detected.
    /// </summary>
    /// <param name="enabled">True to enable image result display, false to disable it.</param>
    public void SetImageResultEnabled(bool enabled)
    {
        ImageResultEnabled = enabled;
    }

    public void SetARImageResultEnabled(bool enabled)
    {
        ARImageResultEnabled = enabled;
    }

    /// <summary>
    /// Enables or disables the display of barcode location information on the camera preview.
    /// </summary>
    /// <param name="enabled">True to display the location, false to hide it.</param>
    public void SetLocationInPreviewEnabled(bool enabled)
    {
        LocationInPreviewEnabled = enabled;
    }

    /// <summary>
    /// Enables or disables the inclusion of barcode location information within the image data result.
    /// </summary>
    /// <param name="enabled">True to display the location, false to hide it.</param>
    public void SetLocationInImageResultEnabled(bool enabled)
    {
        LocationInImageResultEnabled = enabled;
    }

    /// <summary>
    /// Enables or disables the audible beep sound upon successfully decoding a barcode.
    /// </summary>
    /// <param name="enabled">True to enable beep sound, false to disable it.</param>
    public void SetBeepOnSuccessEnabled(bool enabled)
    {
        BeepOnSuccessEnabled = enabled;
    }

    public void SetScanningIndicatorAlwaysVisibleEnabled(bool enabled)
    {
        ScanningIndicatorAlwaysVisibleEnabled = enabled;
    }

    /// <summary>
    /// Retrieves or sets the value indicating whether vibration is enabled on successful barcode scanning.
    /// </summary>
    /// <param name="enabled">True to enable vibration, false to disable it.</param>
    public void SetVibrateOnSuccessEnabled(bool enabled)
    {
        VibrateOnSuccessEnabled = enabled;
    }

    /// <summary>
    /// Sets the color of the lines used to indicate the location of detected barcodes on the camera feed.
    /// </summary>
    /// <param name="hexColor">The hexadecimal representation of the color.</param>
    public void SetLocationLineColor(string hexColor)
    {
        LocationLineColorHex = hexColor;
    }

    public void SetARSelectedLocationLineColor(string hexColor)
    {
        ARSelectedLocationLineColorHex = hexColor;
    }

    public void SetARSelectedHeaderTextColor(string hexColor)
    {
        ARSelectedHeaderTextColorHex = hexColor;
    }

    public void SetARNonSelectedHeaderTextColor(string hexColor)
    {
        ARNonSelectedHeaderTextColorHex = hexColor;
    }

    public void SetARNonSelectedLocationLineColor(string hexColor)
    {
        ARNonSelectedLocationLineColorHex = hexColor;
    }

    /// <summary>
    /// Sets the color of the lines outlining the Region of Interest (ROI) for barcode scanning on the camera feed.
    /// </summary>
    /// <param name="hexColor">The hexadecimal representation of the color.</param>
    public void SetRoiLineColor(string hexColor)
    {
        RoiLineColorHex = hexColor;
    }

    public void SetScanningIndicatorColor(string hexColor)
    {
        ScanningIndicatorLineColorHex = hexColor;
    }

    /// <summary>
    /// Sets the background color of the overlay within the Region of Interest (ROI) for barcode scanning on the camera feed.
    /// </summary>
    /// <param name="hexColor">The hexadecimal representation of the color.</param>
    public void SetRoiOverlayBackgroundColor(string hexColor)
    {
        RoiOverlayBackgroundColorHex = hexColor;
    }

    /// <summary>
    /// Defines the Region of Interest (ROI) on the camera preview for barcode scanning, specifying an area where the application focuses on detecting barcodes.
    /// </summary>
    /// <param name="left">The left coordinate of the ROI.</param>
    /// <param name="top">The top coordinate of the ROI.</param>
    /// <param name="width">The width of the ROI.</param>
    /// <param name="height">The height of the ROI.</param>
    public void SetRegionOfInterest(int left, int top, int width, int height)
    { 
        RegionOfInterest = (left, top, width, height);
    }

    /// <summary>
    /// Sets the resolution for barcode scanning.
    /// </summary>
    /// <param name="resolution">The resolution to be set.</param>
    public void SetBarkoderResolution(BarkoderResolution resolution)
    {
        BarkoderResolution = resolution;
    }

    public void SetBarkoderARMode(BarkoderARMode arMode)
    {
        BarkoderARMode = arMode;
    }
    public void SetBarkoderARHeaderShowMode(BarkoderARHeaderShowMode headerShowMode)
    {
        BarkoderARHeaderShowMode = headerShowMode;
    }

    public void SetBarkoderARLocationType(BarkoderARLocationType locationType)
    {
        BarkoderARLocationType = locationType;
    }

    public void SetBarkoderARoverlayRefresh(BarkoderAROverlayRefresh overlayRefresh)
    {
        BarkoderAROverlayRefresh = overlayRefresh;
    }

    public void SetBarkoderRoiCenterMark(BarkoderRoiCenterMark roiCenterMark)
    {
        BarkoderRoiCenterMark = roiCenterMark;
    }


    /// <summary>
    /// Sets the decoding speed for barcode scanning.
    /// </summary>
    /// <param name="decodingSpeed">The decoding speed to be set.</param>
    public void SetDecodingSpeed(DecodingSpeed decodingSpeed)
    {
        DecodingSpeed = decodingSpeed;
    }

    /// <summary>
    /// Sets the formatting type for barcode scanning.
    /// </summary>
    /// <param name="formattingType">The formatting type to be set.</param>
    public void SetFormattingType(FormattingType formattingType)
    {
        FormattingType = formattingType;
    }

    /// <summary>
    /// Sets the MSI checksum type.
    /// </summary>
    /// <param name="msiChecksumType">The MSI checksum type to be set.</param>
    public void SetMsiChecksumType(MsiChecksumType msiChecksumType)
    {
        MsiChecksumType = msiChecksumType;
    }

    /// <summary>
    /// Sets the Code11 checksum type.
    /// </summary>
    /// <param name="code11ChecksumType">The Code 11 checksum type to be set.</param>
    public void SetCode11ChecksumType(Code11ChecksumType code11ChecksumType)
    {
        Code11ChecksumType = code11ChecksumType;
    }

    /// <summary>
    /// Sets the Code39 checksum type.
    /// </summary>
    /// <param name="code39ChecksumType">The Code 39 checksum type to be set.</param>
    public void SetCode39ChecksumType(Code39ChecksumType code39ChecksumType)
    {
        Code39ChecksumType = code39ChecksumType;
    }

    /// <summary>
    /// Sets the encoding character set for barcode scanning.
    /// </summary>
    /// <param name="encodingCharacterSet">The encoding character set to be set.</param>
    public void SetEncodingCharacterSet(string encodingCharacterSet)
    {
        EncodingCharacterSet = encodingCharacterSet;
    }

    public void SetHeaderTextFormatAR(string headerTextformat)
    {
        ARHeaderTextFormat = headerTextformat;
    }

    public void SetIdDocumentMasterChecksumEnabled(bool enabled)
    {
        IdDocumentMasterCheckSumEnabled = enabled;
    }

    /// <summary>
    /// Sets whether the Direct Part Marking (DPM) mode for Datamatrix barcodes is enabled.
    /// </summary>
    /// <param name="enabled">True to enable DPM mode, false to disable it.</param>
    public void SetDatamatrixDpmModeEnabled(bool enabled)
    {
        DatamatrixDpmModeEnabled = enabled;
    }

    public void SetQRDpmModeEnabled(bool enabled)
    {
        QRDpmModeEnabled = enabled;
    }

    public void SetQRMicroDpmModeEnabled(bool enabled)
    {
        QRMIcroDpmModeEnabled = enabled;
    }

    /// <summary>
    /// Sets whether the deblurring feature for UPC/EAN barcodes is enabled.
    /// </summary>
    /// <param name="enabled">True to enable deblurring, false to disable it.</param>
    public void SetUpcEanDeblurEnabled(bool enabled)
    {
        UpcEanDeblurEnabled = enabled;
    }

    /// <summary>
    /// Sets whether the detection of misshaped 1D barcodes is enabled.
    /// </summary>
    /// <param name="enabled">True to enable decoding, false to disable it.</param>
    public void SetEnableMisshaped1DEnabled(bool enabled)
    {
        EnableMisshaped1DEnabled = enabled;
    }

    /// <summary>
    /// Sets whether to enable barcode thumbnail on result.
    /// </summary>
    /// <param name="enabled">True to enable barcode thumbnails, false to disable them.</param>
    public void SetBarcodeThumbnailOnResultEnabled(bool enabled)
    {
        BarcodeThumbnailOnResultEnabled = enabled;
    }

    public void SetARBarcodeThumbnailOnResultEnabled(bool enabled)
    {
        ARBarcodeThumbnailOnResultEnabled = enabled;
    }
    /// <summary>
    /// Sets the maximum number of results to be returned from barcode scanning.
    /// </summary>
    /// <param name="maximumResultsCount">The maximum number of results to return.</param>
    public void SetMaximumResultsCount(int maximumResultsCount)
    {
        MaximumResultsCount = maximumResultsCount;
    }

    public void SetARResultLimit(int resultLimit)
    {
        ARResultLimit = resultLimit;
    }

    public void SetResultDisappearanceDelayMs(int resultDisappearanceDelayMs)
    {
        ResultDisappearanceDelayMs = resultDisappearanceDelayMs;
    }

    public void SetARHeaderVerticalTextMargin(double verticalTextMargin)
    {
        HeaderARVerticalTextMargin = verticalTextMargin;
    }

    public void SetARHeaderHorizontalTextMargin(double horizontalTextMargin)
    {
        HeaderARHorizontalTextMargin = horizontalTextMargin;
    }


    public void SetARHeaderHeight(double headerHeight)
    {
        ARHeaderHeight = headerHeight;
    }

    public void SetARHeaderTextFormat(string headerTextFormat)
    {
        ARHeaderTextFormat = headerTextFormat;
    }

    public void SetARLocationTransitionSpeed(double transitionSpeed)
    {
        ARLocationTransitionSpeed = transitionSpeed;
    }

    public void SetARSelectedLocationLineWidth(double locationWidth)
    {
        ARSelectedLocationLineWidth = locationWidth;
    }

    public void SetARNonSelectedLocationLineWidth(double locationWidth)
    {
        ARNonSelectedLocationLineWidth = locationWidth;
    }

    public void SetARHeaderMaxTextHeight(double headerHeightMaxText)
    {
        ARHeaderMaxTextHeight = headerHeightMaxText;
    }

    public void SetARHeaderMinTextHeight(double headerHeightMinText)
    {
        ARHeaderMinTextHeight = headerHeightMinText;
    }


    public void SetScanningIndicatorAnimationMode(int animationMode)
    {
        ScanningIndicatorAnimationMode = animationMode;
    }

    /// <summary>
    /// Sets the delay in milliseconds for considering duplicate barcodes during scanning.
    /// </summary>
    /// <param name="duplicatesDelayMs">The delay in milliseconds for duplicate detection.</param>
    //public void SetDuplicatesDelayMs(int duplicatesDelayMs)
    //{
    //    DuplicatesDelayMs = duplicatesDelayMs;
    //}

    /// <summary>
    /// Sets whether a specific barcode type is enabled.
    /// </summary>
    /// <param name="barcodeType">The barcode type to enable or disable.</param>
    /// <param name="enabled">True to enable the barcode type, false to disable it.</param>
    public void SetBarcodeTypeEnabled(BarcodeType barcodeType, bool enabled)
    {
        Handler?.Invoke(nameof(BarkoderView.SetBarcodeTypeEnabledRequested), new BarcodeTypeEventArgs(barcodeType, enabled));

        for (int i = 0; i < BarcodeTypes.Count; i++)
        {
            if (BarcodeTypes[i].BarcodeType == barcodeType)
            {
                BarcodeTypes[i] = new BarcodeTypeEventArgs(barcodeType, enabled);
            }
        }
    }

    /// <summary>
    /// Sets whether Vehicle Identification Number (VIN) restrictions are enabled.
    /// </summary>
    /// <param name="enabled">True to enable VIN restrictions, false to disable them.</param>
    public void SetEnableVINRestrictions(bool enabled)
    {
        VINRestrictionsEnabled = enabled;
    }


    public void SetARDoubleTapToFreezeEnabled(bool enabled)
    {
        ARDoubleTapToFreezeEnabled = enabled;
    }

    public void SetARReturnOnlyMatchedResults(bool enabled)
    {
        ARReturnOnlyMatchedResults = enabled;
    }

    public void SetARDisplayOnlyMatchedResults(bool enabled)
    {
        ARDisplayOnlyMatchedResults = enabled;
    }

    public void SetDecoderMatchFilter(string matchFilter)
    {
        DecoderMatchFilter = matchFilter;
    }

    public void SetDecoderReturnOnlyMatchedResults(bool enabled)
    {
        DecoderReturnOnlyMatchedResults = enabled;
    }

    /// <summary>
    /// Sets the threshold between duplicate scans.
    /// </summary>
    /// <param name="thresholdBetweenDuplicatesScans">The threshold between duplicate scans in milliseconds.</param>
    public void SetThresholdBetweenDuplicatesScans(int thresholdBetweenDuplicatesScans)
    {
        ThresholdBetweenDuplicatesScans = thresholdBetweenDuplicatesScans;
    }


    public void SetPowerSavingMode(int powerSavingMode)
    {
        PowerSavingMode = powerSavingMode;
    }

    public void SetEnableComposite(int enableComposite)
    {
        EnableComposite = enableComposite;
    }

    // SDK 1.7.3 decoder settings. Android, iOS and Windows.

    public void SetScanLayout(string scanLayout)
    {
        ScanLayout = scanLayout;
    }

    public void SetCode128Deblur(int deblur)
    {
        Code128Deblur = deblur;
    }

    public void SetQRDeblur(int deblur)
    {
        QRDeblur = deblur;
    }

    public void SetQREffort(int effort)
    {
        QREffort = effort;
    }

    public void SetQRSmartGrid(int smartGrid)
    {
        QRSmartGrid = smartGrid;
    }

    public void SetDatamatrixDeblur(int deblur)
    {
        DatamatrixDeblur = deblur;
    }

    public void SetDatamatrixEffort(int effort)
    {
        DatamatrixEffort = effort;
    }

    public void SetDatamatrixSmartGrid(int smartGrid)
    {
        DatamatrixSmartGrid = smartGrid;
    }

    public void SetAztecDeblur(int deblur)
    {
        AztecDeblur = deblur;
    }

    public void SetAztecSmartGrid(int smartGrid)
    {
        AztecSmartGrid = smartGrid;
    }

    public void SetPDF417Deblur(int deblur)
    {
        PDF417Deblur = deblur;
    }

    public void SetPDF417Effort(int effort)
    {
        PDF417Effort = effort;
    }

    public void SetOCRTextLanguages(string[] languages)
    {
        OCRTextLanguages = languages;
    }

    /// <summary>
    /// Sets the time limit of one frame's decoding, in milliseconds (the decoder Config.decodingTimeoutMs, default 0:
    /// no limit). In AR mode without a scan layout <see cref="SetARDecodingTimeoutMs"/> applies instead. Android, iOS
    /// and Windows.
    /// </summary>
    public void SetDecodingTimeoutMs(int decodingTimeoutMs)
    {
        DecodingTimeoutMs = decodingTimeoutMs;
    }

    /// <summary>
    /// The time limit of one frame's decoding, in milliseconds, as the SDK has it now (a JSON config or template may
    /// have changed it); the DecodingTimeoutMs property's value while the view has no handler.
    /// </summary>
    public int GetDecodingTimeoutMs()
    {
#if ANDROID || WINDOWS || IOS || MACCATALYST
        if (Handler is Controls.BarkoderViewHandler handler && handler.GetDecodingTimeoutMs() is int value)
            return value;
#endif
        return DecodingTimeoutMs;
    }

    /// <summary>
    /// Shows the frame candidates (BarkoderConfig.showFrameCandidates, SDK default off): the scanner draws a gray box
    /// where it sees a code it keeps trying to read. Call it once the view is on screen. Android, iOS and Windows.
    /// </summary>
    /// <param name="enabled">True to show the frame candidates, false to hide them.</param>
    public void SetShowFrameCandidates(bool enabled)
    {
        Handler?.Invoke(nameof(BarkoderView.SetShowFrameCandidatesRequested), enabled);
    }

    /// <summary>
    /// Whether the frame candidates are shown (BarkoderConfig.isShowFrameCandidatesEnabled), read from the scanner;
    /// false before the view is on screen. Android, iOS and Windows (false elsewhere).
    /// </summary>
    public bool IsShowFrameCandidatesEnabled()
    {
#if ANDROID || WINDOWS || IOS || MACCATALYST
        if (Handler is Controls.BarkoderViewHandler handler)
            return handler.IsShowFrameCandidatesEnabled();
#endif
        return false;
    }

    public void SetLocationCornerRadius(double locationCornerRadius)
    {
        LocationCornerRadius = locationCornerRadius;
    }

    public void SetResultConfirmationCount(int resultConfirmationCount)
    {
        ResultConfirmationCount = resultConfirmationCount;
    }

    public void SetResultConfirmationMinDurationMs(int resultConfirmationMinDurationMs)
    {
        ResultConfirmationMinDurationMs = resultConfirmationMinDurationMs;
    }

    public void SetResultConfirmationTimeoutMs(int resultConfirmationTimeoutMs)
    {
        ResultConfirmationTimeoutMs = resultConfirmationTimeoutMs;
    }

    public void SetARLocationTransitionAcceleration(double arLocationTransitionAcceleration)
    {
        ARLocationTransitionAcceleration = arLocationTransitionAcceleration;
    }

    public void SetARLocationTransitionDeceleration(double arLocationTransitionDeceleration)
    {
        ARLocationTransitionDeceleration = arLocationTransitionDeceleration;
    }

    public void SetARUseGyroscope(bool arUseGyroscope)
    {
        ARUseGyroscope = arUseGyroscope;
    }

    public void SetARHideOutsideScanArea(bool arHideOutsideScanArea)
    {
        ARHideOutsideScanArea = arHideOutsideScanArea;
    }

    public void SetARSkipTrackedRegions(bool arSkipTrackedRegions)
    {
        ARSkipTrackedRegions = arSkipTrackedRegions;
    }

    public void SetARSkipRefreshMs(int arSkipRefreshMs)
    {
        ARSkipRefreshMs = arSkipRefreshMs;
    }

    public void SetARSkipMaxResults(int arSkipMaxResults)
    {
        ARSkipMaxResults = arSkipMaxResults;
    }

    public void SetARSkipMaxSpeedPercent(double arSkipMaxSpeedPercent)
    {
        ARSkipMaxSpeedPercent = arSkipMaxSpeedPercent;
    }

    public void SetARSkipLookWhileMoving(bool arSkipLookWhileMoving)
    {
        ARSkipLookWhileMoving = arSkipLookWhileMoving;
    }

    public void SetARShowSkippedShade(bool arShowSkippedShade)
    {
        ARShowSkippedShade = arShowSkippedShade;
    }

    public void SetARAppearDurationMs(int arAppearDurationMs)
    {
        ARAppearDurationMs = arAppearDurationMs;
    }

    public void SetARAppearStartPercent(int arAppearStartPercent)
    {
        ARAppearStartPercent = arAppearStartPercent;
    }

    public void SetARAppearCurve(int arAppearCurve)
    {
        ARAppearCurve = arAppearCurve;
    }

    public void SetARCornerRadius(double arCornerRadius)
    {
        ARCornerRadius = arCornerRadius;
    }

    public void SetARRevealMaxSpeedPercent(double arRevealMaxSpeedPercent)
    {
        ARRevealMaxSpeedPercent = arRevealMaxSpeedPercent;
    }

    public void SetARGlideMaxJump(double arGlideMaxJump)
    {
        ARGlideMaxJump = arGlideMaxJump;
    }

    public void SetARPredictionMaxMs(int arPredictionMaxMs)
    {
        ARPredictionMaxMs = arPredictionMaxMs;
    }

    /// <summary>
    /// Sets the time limit of one camera frame's decoding in AR mode, in milliseconds (BarkoderArConfig.DecodingTimeoutMs,
    /// default 400); 0: no limit. Android, iOS and Windows.
    /// </summary>
    public void SetARDecodingTimeoutMs(int arDecodingTimeoutMs)
    {
        ARDecodingTimeoutMs = arDecodingTimeoutMs;
    }

    /// <summary>
    /// The time limit of one camera frame's decoding in AR mode, in milliseconds, as the SDK has it now (a JSON config or
    /// template may have changed it); the ARDecodingTimeoutMs property's value while the view has no handler.
    /// </summary>
    public int GetARDecodingTimeoutMs()
    {
#if ANDROID || WINDOWS || IOS || MACCATALYST
        if (Handler is Controls.BarkoderViewHandler handler && handler.GetARDecodingTimeoutMs() is int value)
            return value;
#endif
        return ARDecodingTimeoutMs;
    }

    public void SetARScanLayoutAutoAccept(bool arScanLayoutAutoAccept)
    {
        ARScanLayoutAutoAccept = arScanLayoutAutoAccept;
    }

    public void SetARScanLayoutTextInside(bool arScanLayoutTextInside)
    {
        ARScanLayoutTextInside = arScanLayoutTextInside;
    }

    public void SetROIExposureMetering(int roiExposureMetering)
    {
        ROIExposureMetering = roiExposureMetering;
    }

    public void SetResultConfirmationResetOnNewBarcodeMs(int resultConfirmationResetOnNewBarcodeMs)
    {
        ResultConfirmationResetOnNewBarcodeMs = resultConfirmationResetOnNewBarcodeMs;
    }

    /// <summary>
    /// Starts the scan layout over: resets the layout's state on screen, and the decoder's on the next camera frame
    /// (BarkoderView.resetScanLayout, which calls Barkoder.ResetScanLayout on the camera thread). Android, iOS and
    /// Windows.
    /// </summary>
    public void ResetScanLayout()
    {
        Handler?.Invoke(nameof(BarkoderView.ResetScanLayoutRequested), null);
    }

    /// <summary>
    /// Accepts the scan layout as it stands (what the Accept button does). Android, iOS and Windows.
    /// </summary>
    public void AcceptScanLayout()
    {
        Handler?.Invoke(nameof(BarkoderView.AcceptScanLayoutRequested), null);
    }

    /// <summary>
    /// Shows or hides the scan layout's Reset and Accept buttons, and starts <see cref="ScanLayoutStateChanged"/>.
    /// Every other argument left out keeps the SDK's look. Android, iOS and Windows (where the plugin draws the
    /// buttons over the preview in the SDK's look).
    /// </summary>
    /// <param name="visible">Whether the buttons show.</param>
    /// <param name="frame">Where the buttons go, as [x, y, width, height] in pixels (Windows: in the view's units);
    /// null puts them at the bottom.</param>
    /// <param name="titles">The titles, as [reset, accept]; null keeps "Reset" and "Accept".</param>
    /// <param name="iconsBase64">The icons as base64 images, as [reset, accept]; null for none.</param>
    /// <param name="textColor">Hex color of the titles and icons; null keeps white.</param>
    /// <param name="backgroundColors">Hex background colors, as [reset, accept waiting, accept required,
    /// accept complete]; a null or empty entry keeps the SDK's color.</param>
    /// <param name="cornerRadius">Corner radius in pixels; negative keeps the SDK's (12dp).</param>
    public void ConfigureScanLayoutButtons(
        bool visible,
        float[]? frame = null,
        string[]? titles = null,
        string[]? iconsBase64 = null,
        string? textColor = null,
        string[]? backgroundColors = null,
        float cornerRadius = -1)
    {
        Handler?.Invoke(nameof(BarkoderView.ConfigureScanLayoutButtonsRequested),
            new ScanLayoutButtonsEventArgs(visible, frame, titles, iconsBase64, textColor, backgroundColors, cornerRadius));
    }

    /// <summary>
    /// Sets the camera's exposure compensation sequence (BarkoderView.setExposureCompensationSequence). Android,
    /// iOS and Windows (Windows: cameras whose driver has exposure compensation).
    /// </summary>
    public void SetExposureCompensationSequence(float[] sequence)
    {
        Handler?.Invoke(nameof(BarkoderView.SetExposureCompensationSequenceRequested), sequence ?? Array.Empty<float>());
    }

    /// <summary>
    /// Checks if a specific barcode type is enabled.
    /// </summary>
    /// <param name="barcode">The barcode type to check.</param>
    /// <returns>True if the barcode type is enabled; otherwise, false.</returns>
    public bool IsBarcodeTypeEnabled(BarcodeType barcode)
    {
        foreach (var barcodeType in BarcodeTypes)
        {
            if (barcodeType.BarcodeType == barcode)
            {
                return barcodeType.Enabled;
            }
        }

        return false;
    }

    /// <summary>
    /// Sets the length range for the specified barcode type.
    /// </summary>
    /// <param name="barcodeType">The type of barcode.</param>
    /// <param name="min">The minimum length of the barcode.</param>
    /// <param name="max">The maximum length of the barcode.</param>
    public void SetBarcodeTypeLengthRange(BarcodeType barcodeType, int min, int max)
    {
        switch (barcodeType)
        {
            case BarcodeType.Code128:
            case BarcodeType.Code93:
            case BarcodeType.Code39:
            case BarcodeType.Codabar:
            case BarcodeType.Code11:
            case BarcodeType.Msi:
            // the number of bars (Android, iOS and Windows)
            case BarcodeType.Pharmacode:
            case BarcodeType.PharmacodeTwoTrack:
                {
                    Handler?.Invoke(nameof(BarkoderView.SetBarcodeTypeLengthRangeRequested), new BarcodeRangeEventArg(barcodeType, min, max));
                    break;
                }
            default:
                {
                    break;
                }
        }
    }

    /// <summary>
    /// Sets how the decoder of the specified barcode type reads it. Every barcode type has one except
    /// <see cref="BarcodeType.Layout"/>. Android, iOS and Windows.
    /// </summary>
    /// <param name="barcodeType">The type of barcode.</param>
    /// <param name="decodingMethod">The decoding method.</param>
    public void SetBarcodeTypeDecodingMethod(BarcodeType barcodeType, DecodingMethod decodingMethod)
    {
        Handler?.Invoke(nameof(BarkoderView.SetBarcodeTypeDecodingMethodRequested), new BarcodeDecodingMethodEventArgs(barcodeType, decodingMethod));
    }

    /// <summary>
    /// How the decoder of the specified barcode type reads it, read from the SDK (a JSON config or template may have
    /// changed it). <see cref="DecodingMethod.Default"/> for <see cref="BarcodeType.Layout"/>, which has no decoder of
    /// its own, and while the view has no handler. Android, iOS and Windows.
    /// </summary>
    /// <param name="barcodeType">The type of barcode.</param>
    /// <returns>The decoding method.</returns>
    public DecodingMethod GetBarcodeTypeDecodingMethod(BarcodeType barcodeType)
    {
#if ANDROID || WINDOWS || IOS || MACCATALYST
        if (Handler is Controls.BarkoderViewHandler handler && handler.GetBarcodeTypeDecodingMethod(barcodeType) is DecodingMethod value)
            return value;
#endif
        return DecodingMethod.Default;
    }

    /// <summary>
    /// Configures the Barkoder functionality based on the provided configuration.
    /// </summary>
    /// <param name="BarkoderConfig">The configuration parameters for the Barkoder.</param>
    public void ConfigureBarkoder(BarkoderConfig BarkoderConfig)
    {
        string configAsJsonString = Newtonsoft.Json.JsonConvert.SerializeObject(BarkoderConfig);

        Handler?.Invoke(nameof(BarkoderView.ConfigureBarkoderRequested), configAsJsonString);
    }

}

public class BarcodeTypeEventArgs : EventArgs
{
    public BarcodeType BarcodeType { get; }
    public bool Enabled { get; }

    public BarcodeTypeEventArgs(BarcodeType barcodeType, bool enabled)
    {
        BarcodeType = barcodeType;
        Enabled = enabled;
    }
}

public class BarcodeRangeEventArg : EventArgs
{
    public BarcodeType BarcodeType { get; }
    public int Min { get; }
    public int Max { get; }

    public BarcodeRangeEventArg(BarcodeType barcodeType, int min, int max)
    {
        BarcodeType = barcodeType;
        Min = min;
        Max = max;
    }

}

public class BarcodeDecodingMethodEventArgs : EventArgs
{
    public BarcodeType BarcodeType { get; }
    public DecodingMethod DecodingMethod { get; }

    public BarcodeDecodingMethodEventArgs(BarcodeType barcodeType, DecodingMethod decodingMethod)
    {
        BarcodeType = barcodeType;
        DecodingMethod = decodingMethod;
    }
}

public class ScanLayoutButtonsEventArgs : EventArgs
{
    public bool Visible { get; }
    public float[]? Frame { get; }
    public string[]? Titles { get; }
    public string[]? IconsBase64 { get; }
    public string? TextColor { get; }
    public string[]? BackgroundColors { get; }
    public float CornerRadius { get; }

    public ScanLayoutButtonsEventArgs(bool visible, float[]? frame, string[]? titles, string[]? iconsBase64,
        string? textColor, string[]? backgroundColors, float cornerRadius)
    {
        Visible = visible;
        Frame = frame;
        Titles = titles;
        IconsBase64 = iconsBase64;
        TextColor = textColor;
        BackgroundColors = backgroundColors;
        CornerRadius = cornerRadius;
    }
}

