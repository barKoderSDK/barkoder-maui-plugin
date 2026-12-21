#if IOS || MACCATALYST
using Barkoder.Xamarin;
using Microsoft.Maui.Handlers;
using UIKit;
using BarkoderSDK = Barkoder.Xamarin;
using Plugin.Maui.Barkoder.Interfaces;
using Plugin.Maui.Barkoder.Handlers;
using CoreGraphics;

using BarcodeResult = Plugin.Maui.Barkoder.Handlers.BarcodeResult;

using CommonBarkoderARMode = Plugin.Maui.Barkoder.Enums.BarkoderARMode;
using iOSBarkoderARMode = Barkoder.Xamarin.BarkoderARMode;

using CommonBarkoderResolution = Plugin.Maui.Barkoder.Enums.BarkoderResolution;
using iOSBarkoderResolution = Barkoder.Xamarin.BarkoderResolution;

using CommonBarkoderCameraPosition = Plugin.Maui.Barkoder.Enums.BarkoderCameraPosition;
using iOSBarkoderCameraPosition = Barkoder.Xamarin.BarkoderCameraPosition;

using CommonBarkoderLocationType = Plugin.Maui.Barkoder.Enums.BarkoderARLocationType;

using CommonBarkoderARHeaderShowMode = Plugin.Maui.Barkoder.Enums.BarkoderARHeaderShowMode;

using CommonBarkoderAROverlayRefresh = Plugin.Maui.Barkoder.Enums.BarkoderAROverlayRefresh;
using CommonRoiCenterMark = Plugin.Maui.Barkoder.Enums.BarkoderRoiCenterMark;

using iOSBarkoderARLocationType = Barkoder.Xamarin.BarkoderARLocationType;

using iOSBarkoderARHeaderShowMode = Barkoder.Xamarin.BarkoderARHeaderShowMode;

using iOSBarkoderAROverlayRefresh = Barkoder.Xamarin.BarkoderAROverlayRefresh;
using iOSRoiCenterMark = Barkoder.Xamarin.BarkoderRoiCenterMark;


using CommonDecodingSpeed = Plugin.Maui.Barkoder.Enums.DecodingSpeed;
using iOSDecodingSpeed = Barkoder.Xamarin.DecodingSpeed;

using CommonFormattingType = Plugin.Maui.Barkoder.Enums.FormattingType;
using iOSFormattingType = Barkoder.Xamarin.FormattingType;

using CommonMsiChecksumType = Plugin.Maui.Barkoder.Enums.MsiChecksumType;
using iOSMsiChecksumType = Barkoder.Xamarin.MsiChecksumType;

using CommonCode11ChecksumType = Plugin.Maui.Barkoder.Enums.Code11ChecksumType;
using iOSCode11ChecksumType = Barkoder.Xamarin.Code11ChecksumType;

using CommonCode39ChecksumType = Plugin.Maui.Barkoder.Enums.Code39ChecksumType;
using iOSCode39ChecksumType = Barkoder.Xamarin.Code39ChecksumType;
using ImageData = Plugin.Maui.Barkoder.Handlers.ImageData;

using CommonBarcodeType = Plugin.Maui.Barkoder.Enums.BarcodeType;
using BarcodeType = Barkoder.Xamarin.BarcodeType;
using CommonDecodingMethod = Plugin.Maui.Barkoder.Enums.DecodingMethod;
using Foundation;
using Microsoft.CSharp.RuntimeBinder;
using ObjCRuntime;
using System.Globalization;
using Microsoft.Maui;

namespace Plugin.Maui.Barkoder.Controls;

public partial class BarkoderViewHandler : ViewHandler<BarkoderView, UIView>
{
    private BarkoderSDK.BarkoderView? BKDView;

    private static void LogRoi(string message)
    {
        var full = $"[Barkoder iOS ROI] {message}";
        System.Console.WriteLine(full);
        System.Diagnostics.Debug.WriteLine(full);
    }


    protected override UIView CreatePlatformView()
    {
        this.BKDView = new BarkoderSDK.BarkoderView();

        return this.BKDView.View;
    }

    public float GetCurrentZoomFactor()
    {
        return BKDView?.CurrentZoomFactor ?? -1f;
    }

    private string? _licenseKeyInUse;

    private static void MapLicenseKey(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView == null)
            return;
        // The key the SDK is set up with (1092): the view's own, else the app's from UseBarkoder. With no key yet the
        // view keeps the config it has, or gets the placeholder one older versions always made, so the other settings
        // have a config to apply to until the key arrives. The same key mapped again does not set the SDK up again.
        var licenseKey = view.EffectiveLicenseKey;
        if (string.IsNullOrWhiteSpace(licenseKey))
        {
            if (handler.BKDView.Config != null)
                return;
            licenseKey = BarkoderView.LegacyPlaceholderKey;
        }
        if (licenseKey == handler._licenseKeyInUse && handler.BKDView.Config != null)
            return;
        handler._licenseKeyInUse = licenseKey;

        {
            // Set license and decoder config
            handler.BKDView.Config = new BarkoderSDK.BarkoderConfig(licenseKey);
            handler.BKDView.Config.DecoderConfig = new DecoderConfig();

            // Re-apply ROI center mark after config exists. Startup commands can run
            // before config init, and the native proxy treats those as no-ops.
            MapBarkoderRoiCenterMark(handler, view);

            // Get license info
            var licenseInfo = handler.BKDView.GetLicenseInfo();

            if (licenseInfo != null)
            {
                foreach (var key in licenseInfo.Keys)
                {
                    var keyStr = key.ToString();
                    var valueStr = licenseInfo[key]?.ToString();
                    System.Console.WriteLine($"LicenseInfo: {keyStr} = {valueStr}");
                }
            }

            // Set DeviceId now that config/decoderConfig is initialized
            try
            {
                view.DeviceId = handler.BKDView.DeviceId;
            }
            catch (Exception ex)
            {
                System.Console.WriteLine($"DeviceId error: {ex.Message}");
            }
        }
    }


    private static void MapIsFlashAvailable(BarkoderViewHandler handler, BarkoderView view)
    {
        //if (handler.BKDView != null)
        //{
        //    handler.BKDView.IsFlashAvailableWithCompletion((isAvailable) =>
        //    {
        //        view.IsFlashAvailable = isAvailable;
        //    });
        //}
    }

    private static void MapMaxZoomFactor(BarkoderViewHandler handler, BarkoderView view)
    {
        //if (handler.BKDView != null)
        //{
        //    handler.BKDView.GetMaxZoomFactorWithCompletion((MaxZoomFactor) =>
        //    {
        //        view.MaxZoomFactor = MaxZoomFactor;
        //    });
        //}
    }

    private static void MapInitCameraProperties(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (handler.BKDView != null)
        {
            handler.BKDView.IsFlashAvailableWithCompletion((isAvailable) =>
            {
                view.IsFlashAvailable = isAvailable;
            });

            handler.BKDView.GetMaxZoomFactorWithCompletion((MaxZoomFactor) =>
            {
                view.MaxZoomFactor = MaxZoomFactor;
            });
        }
    }

      private static void MapScanningIndicatorAlwaysVisibleEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        //if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        //{
        //    view.ScanningIndicatorAlwaysVisibleEnabled = handler.BKDView.ScanningIndicatorAlwaysVisible;
        //}
    }

    private static void MapScanningIndicatorAnimationMode(BarkoderViewHandler handler, BarkoderView view)
    {
        //if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        //{
        //    view.ScanningIndicatorAnimationMode = (int)handler.BKDView.ScanningIndicatorAnimationMode;
        //}
    }

    private static void MapScanningIndicatorColor(BarkoderViewHandler handler, BarkoderView view)
    {
        // The view takes the SDK's color, as on Android: the self-test and apps put back what they read
        var color = handler.BKDView?.ScanningIndicatorColorHex;
        if (!string.IsNullOrEmpty(color))
        {
            view.ScanningIndicatorLineColorHex = color;
        }
    }

    private static void MapScanningIndicatorWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        //if (handler.BKDView != null)
        //{
        //    view.ScanningIndicatorLineWidth = handler.BKDView.ScanningIndicatorWidth;
        //}
    }

    private static void MapEnableComposite(BarkoderViewHandler handler, BarkoderView view)
    {
        
    }

    private static void MapRoiLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.RoiLineColorHex = handler.BKDView.RoiLineColorHex;
        }
    }

    private static void MapLocationLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.LocationLineColorHex = handler.BKDView.LocationLineColorHex;
        }
    }

     private static void MapARNonSelectedLocationLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARNonSelectedLocationLineColorHex = handler.BKDView.ARNonSelectedLocationLineColor;
        }

    }


    private static void MapARImageResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARImageResultEnabled = handler.BKDView.IsARImageResultEnabled;
        }

    }

 

    private static void MapARBarcodeThumbnailOnResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARBarcodeThumbnailOnResultEnabled = handler.BKDView.IsARBarcodeThumbnailOnResultEnabled;
        }

    }

    private static void MapARSelectedLocationLineColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARSelectedLocationLineColorHex = handler.BKDView.ARSelectedLocationLineColor;
        }

    }

       private static void MapResultDisappearanceDelayMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ResultDisappearanceDelayMs = (int)handler.BKDView.ResultDisapperanceDelayMs;
        }
    }

         private static void MapARLocationTransitionSpeed(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARLocationTransitionSpeed = handler.BKDView.LocationTransitionSpeed;
        }
    }

    private static void MapARHeaderTextFormat(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARHeaderTextFormat = handler.BKDView.ARHeaderTextFormat;
        }
    }

    private static void MapARDoubleTapToFreezeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARDoubleTapToFreezeEnabled = handler.BKDView.ARDoubleTapToFreeze;
        }
    }

    private static void MapARReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARReturnOnlyMatchedResults = handler.BKDView.ARReturnOnlyMatchedResults;
        }
    }

    private static void MapARDisplayOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARDisplayOnlyMatchedResults = handler.BKDView.ARDisplayOnlyMatchedResults;
        }
    }

    private static void MapDecoderMatchFilter(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.DecoderMatchFilter = handler.BKDView.DecoderMatchFilter ?? "";
        }
    }

    private static void MapDecoderReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.DecoderReturnOnlyMatchedResults = handler.BKDView.DecoderReturnOnlyMatchedResults;
        }
    }


    private static void MapRoiOverlayBackgroundColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView == null)
        {
            return;
        }

        // A color the app gave goes to the SDK; otherwise the view takes the SDK's own, as on Android
        if (view.IsSet(BarkoderView.RoiOverlayBackgroundColorHexProperty) && !string.IsNullOrEmpty(view.RoiOverlayBackgroundColorHex))
        {
            handler.BKDView.SetRoiOverlayBackgroundColorWithArg(view.RoiOverlayBackgroundColorHex);
        }
        else
        {
            view.RoiOverlayBackgroundColorHex = handler.BKDView.RoiOverlayBackgroundColorHex;
        }
    }

    private static void MapEncodingCharacterSet(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.EncodingCharacterSet = handler.BKDView.EncodingCharacterSet;
        }
    }

    private static void MapLocationLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.LocationLineWidth = handler.BKDView.LocationLineWidth;
        }
    }

    private static void MapRoiLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.RoiLineWidth = handler.BKDView.RoiLineWidth;
        }
    }

      private static void MapARSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARSelectedLocationLineWidth = handler.BKDView.ARSelectedLocationWidth;
        }
    }

      private static void MapARNonSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARNonSelectedLocationLineWidth = handler.BKDView.ARNonSelectedLocationWidth;
        }
    }

    private static void MapImageResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ImageResultEnabled = handler.BKDView.ImageResultEnabled;
        }
    }

    private static void MapLocationInImageResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.LocationInImageResultEnabled = handler.BKDView.LocationInImageResultEnabled;
        }
    }

    private static void MapLocationInPreviewEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.LocationInPreviewEnabled = handler.BKDView.IsLocationInPreviewEnabled;
        }
    }

    private static void MapPinchToZoomEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.PinchToZoomEnabled = handler.BKDView.IsPinchToZoomEnabled;
        }
    }

    private static void MapBeepOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.BeepOnSuccessEnabled = handler.BKDView.IsBeepOnSuccessEnabled;
        }
    }

    private static void MapVibrateOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.VibrateOnSuccessEnabled = handler.BKDView.IsVibrateOnSuccessEnabled;
        }
    }

    private static void MapCloseSessionOnResultEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.CloseSessionOnResultEnabled = handler.BKDView.CloseSessionOnResultEnabled;
        }
    }

    private static void MapARContinueScanningOnLimit(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARContinueScanningOnLimit = handler.BKDView.ARContinueScanningOnLimit;
        }
    }

    private static void MapAREmitResultsAtSessionEndOnly(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.AREmitResultsAtSessionEndOnly = handler.BKDView.AREmitResultsAtSessionEndOnly;
        }
    }

    private static void MapVersion(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.Version = handler.BKDView.Version;
        }
    }

    private static void MapLibVersion(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.LibVersion = handler.BKDView.LibVersion;
        }
    }

    private static void MapDeviceId(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            try
            {
                view.DeviceId = handler.BKDView.DeviceId;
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
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSBarkoderResolution barkoderResolution = handler.BKDView.BarkoderResolution;

            if (barkoderResolution == iOSBarkoderResolution.FHD)
            {
                view.BarkoderResolution = Enums.BarkoderResolution.FHD;
            }
            else if (barkoderResolution == iOSBarkoderResolution.HD)
            {
                view.BarkoderResolution = Enums.BarkoderResolution.HD;
            }
            else if (barkoderResolution == iOSBarkoderResolution.UHD)
            {
                view.BarkoderResolution = Enums.BarkoderResolution.UHD;
            }
        }

    }

    private static void MapBarkoderARMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSBarkoderARMode barkoderARMode = handler.BKDView.BarkoderARMode;

            if (barkoderARMode == iOSBarkoderARMode.OFF)
            {
                view.BarkoderARMode = Enums.BarkoderARMode.OFF;
            }
            else if (barkoderARMode == iOSBarkoderARMode.INTERACTIVEDISABLED)
            {
                view.BarkoderARMode = Enums.BarkoderARMode.InteractiveDisabled;
            }
            else if (barkoderARMode == iOSBarkoderARMode.INTERACTIVEENABLED)
            {
                view.BarkoderARMode = Enums.BarkoderARMode.InteractiveEnabled;
            }
            else if (barkoderARMode == iOSBarkoderARMode.NONINTERACTIVE)
            {
                view.BarkoderARMode = Enums.BarkoderARMode.NonInteractive;
            }
            else if (barkoderARMode == iOSBarkoderARMode.MATCHFILTER)
            {
                view.BarkoderARMode = Enums.BarkoderARMode.MatchFilter;
            }
        }

    }

      private static void MapBarkoderARHeaderShowMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSBarkoderARHeaderShowMode barkoderHeaderShowMode = handler.BKDView.BarkoderARHeaderShowMode;

            if (barkoderHeaderShowMode == iOSBarkoderARHeaderShowMode.NEVER)
            {
                view.BarkoderARHeaderShowMode = Enums.BarkoderARHeaderShowMode.NEVER;
            }
            else if (barkoderHeaderShowMode == iOSBarkoderARHeaderShowMode.ALWAYS)
            {
                view.BarkoderARHeaderShowMode = Enums.BarkoderARHeaderShowMode.ALWAYS;
            }
            else if (barkoderHeaderShowMode == iOSBarkoderARHeaderShowMode.ONSELECTED)
            {
                view.BarkoderARHeaderShowMode = Enums.BarkoderARHeaderShowMode.ONSELECTED;
            }        
        }

    }

    private static void MapBarkoderARLocationType(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSBarkoderARLocationType barkoderLocationType = handler.BKDView.BarkoderARLocationType;

            if (barkoderLocationType == iOSBarkoderARLocationType.NONE)
            {
                view.BarkoderARLocationType = Enums.BarkoderARLocationType.NONE;
            }
            else if (barkoderLocationType == iOSBarkoderARLocationType.TIGHT)
            {
                view.BarkoderARLocationType = Enums.BarkoderARLocationType.TIGHT;
            }
            else if (barkoderLocationType == iOSBarkoderARLocationType.BOUNDINGBOX)
            {
                view.BarkoderARLocationType = Enums.BarkoderARLocationType.BOUNDINGBOX;
            }
        }

    }

    private static void MapDecodingSpeed(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSDecodingSpeed decodingSpeed = handler.BKDView.DecodingSpeed;

            if (decodingSpeed == iOSDecodingSpeed.Slow)
            {
                view.DecodingSpeed = CommonDecodingSpeed.Slow;
            }
            else if (decodingSpeed == iOSDecodingSpeed.Normal)
            {
                view.DecodingSpeed = CommonDecodingSpeed.Normal;
            }
            else if (decodingSpeed == iOSDecodingSpeed.Fast)
            {
                view.DecodingSpeed = CommonDecodingSpeed.Fast;
            }
            else if (decodingSpeed == iOSDecodingSpeed.Rigorous)
            {
                view.DecodingSpeed = CommonDecodingSpeed.Rigorous;
            }
        }
    }

    private static void MapBarkoderRoiCenterMark(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView == null || handler.BKDView.Config == null)
        {
            LogRoi($"Map property deferred: requested={view.BarkoderRoiCenterMark}, configReady={handler.BKDView?.Config != null}");
            return;
        }

        switch (view.BarkoderRoiCenterMark)
        {
            case CommonRoiCenterMark.NONE:
                handler.BKDView.SetRoiCenterMarkWithArg((nint)iOSRoiCenterMark.NONE);
                break;
            case CommonRoiCenterMark.POINT:
                handler.BKDView.SetRoiCenterMarkWithArg((nint)iOSRoiCenterMark.POINT);
                break;
            case CommonRoiCenterMark.CROSSHAIR:
                handler.BKDView.SetRoiCenterMarkWithArg((nint)iOSRoiCenterMark.CROSSHAIR);
                break;
        }

        LogRoi($"Map property applied: requested={view.BarkoderRoiCenterMark}, native={handler.BKDView.BarkoderRoiCenterMark}");
    }

    private static void MapFormattingType(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSFormattingType formattingType = handler.BKDView.FormattingType;

            if (formattingType == iOSFormattingType.AAMVA)
            {
                view.FormattingType = CommonFormattingType.AAMVA;
            }
            else if (formattingType == iOSFormattingType.Automatic)
            {
                view.FormattingType = CommonFormattingType.Automatic;
            }
            else if (formattingType == iOSFormattingType.Disabled)
            {
                view.FormattingType = CommonFormattingType.Disabled;
            }
            else if (formattingType == iOSFormattingType.GS1)
            {
                view.FormattingType = CommonFormattingType.GS1;
            }
            else if (formattingType == iOSFormattingType.SADL)
            {
                view.FormattingType = CommonFormattingType.SADL;
            }
            else if (formattingType == iOSFormattingType.BCBP)
            {
                view.FormattingType = CommonFormattingType.BCBP;
            }
        }
    }


    private static void MapCode39ChecksumType(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSCode39ChecksumType code39ChecksumType = handler.BKDView.Code39ChecksumType;

            if (code39ChecksumType == iOSCode39ChecksumType.disabled)
            {
                view.Code39ChecksumType = CommonCode39ChecksumType.Disabled;
            }
            else if (code39ChecksumType == iOSCode39ChecksumType.enabled)
            {
                view.Code39ChecksumType = CommonCode39ChecksumType.Enabled;
            }
        }
    }

    private static void MapCode11ChecksumType(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSCode11ChecksumType code11ChecksumType = handler.BKDView.Code11ChecksumType;

            if (code11ChecksumType == iOSCode11ChecksumType.disabled)
            {
                view.Code11ChecksumType = CommonCode11ChecksumType.Disabled;
            }
            else if (code11ChecksumType == iOSCode11ChecksumType.disabled)
            {
                view.Code11ChecksumType = CommonCode11ChecksumType.Single;
            }
        }
    }

    private static void MapMsiChecksumType(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            iOSMsiChecksumType msiChecksumType = handler.BKDView.MsiChecksumType;

            if (msiChecksumType == iOSMsiChecksumType.disabled)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Disabled;
            }
            else if (msiChecksumType == iOSMsiChecksumType.mod10)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Mod10;
            }
            else if (msiChecksumType == iOSMsiChecksumType.mod11)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Mod11;
            }
            else if (msiChecksumType == iOSMsiChecksumType.mod1010)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Mod1010;
            }
            else if (msiChecksumType == iOSMsiChecksumType.mod1110)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Mod1110;
            }
            else if (msiChecksumType == iOSMsiChecksumType.mod1110IBM)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Mod1110IBM;
            }
            else if (msiChecksumType == iOSMsiChecksumType.mod11IBM)
            {
                view.MsiChecksumType = CommonMsiChecksumType.Mod11IBM;
            }
        }
    }

    private static void MapIdDocumentMasterChecksumEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.IdDocumentMasterCheckSumEnabled = handler.BKDView.DatamatrixDpmModeEnabled;
        }
    }

    private static void MapDatamatrixDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.DatamatrixDpmModeEnabled = handler.BKDView.DatamatrixDpmModeEnabled;
        }
    }

    private static void MapQRDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.QRDpmModeEnabled = handler.BKDView.QRDpmModeEnabled;
        }
    }

    private static void MapQRMicroDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            // Correctly use the accessible property here
            view.QRMIcroDpmModeEnabled = handler.BKDView.QRMicroDpmModeEnabled;
        }
    }


    private static void MapUpcEanDeblurEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.UpcEanDeblurEnabled = handler.BKDView.UpcEanDeblurEnabled;
        }
    }

    private static void MapEnableMisshaped1DEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.EnableMisshaped1DEnabled = handler.BKDView.EnableMisshaped1D;
        }
    }

    private static void MapBarcodeThumbnailOnResultEnabledProperty(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.BarcodeThumbnailOnResultEnabled = handler.BKDView.BarcodeThumbnailOnResultEnabled;
        }
    }

    private static void MapMaximumResultsCount(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.MaximumResultsCount = (int)handler.BKDView.MaximumResultsCount;
        }
    }

    private static void MapARResultLimit(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.ARResultLimit = (int)handler.BKDView.ARResultLimit;
        }
    }


    private static void MapARHeaderHeight(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARHeaderHeight = handler.BKDView.ARHeaderHeight;
        }

    }

      private static void MapARHeaderMaxTextHeight(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARHeaderMaxTextHeight = handler.BKDView.ARHeaderMaxTextHeight;
        }
    }

      private static void MapARHeaderMinTextHeight(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARHeaderMinTextHeight = handler.BKDView.ARHeaderMinTextHeight;
        }
    }

        private static void MapARSelectedHeaderTextColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARSelectedHeaderTextColorHex = handler.BKDView.ARSelectedHeaderTextColor;
        }
    }


        private static void MapARNonSelectedHeaderTextColorHex(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.ARNonSelectedHeaderTextColorHex = handler.BKDView.ARNonSelectedHeaderTextColor;
        }
    }

           private static void MapARHeaderVerticalTextMargin(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.HeaderARVerticalTextMargin = handler.BKDView.ARHeaderVerticalTextMargin;
        }
    }

           private static void MapARHeaderHorizontalTextMargin(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            view.HeaderARHorizontalTextMargin = handler.BKDView.ARHeaderHorizontalTextMargin;
        }

    }


    private static void MapDuplicatesDelayMs(BarkoderViewHandler handler, BarkoderView view)
    {
        //if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        //{
        //    view.DuplicatesDelayMs = (int)handler.BKDView.DuplicatesDelayMs;
        //}
    }

    private static void MapVINRestrictionsEnabled(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null) && (handler.BKDView.Config.DecoderConfig != null))
        {
            view.VINRestrictionsEnabled = handler.BKDView.Config.DecoderConfig.EnableVINRestrictions;
        }
    }

    private static void MapThresholdBetweenDuplicatesScans(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.ThresholdBetweenDuplicatesScans = (int)handler.BKDView.Config.ThresholdBetweenDuplicatesScans;
        }
    }

    private static void MapPowerSavingMode(BarkoderViewHandler handler, BarkoderView view)
    {
        if ((handler.BKDView != null) && (handler.BKDView.Config != null))
        {
            view.PowerSavingMode = (int)handler.BKDView.Config.PowerSavingMode;
        }
    }

    private static void MapStartCamera(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.StartCamera();
    }

    private static void MapRegionOfInterest(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView != null)
        {
            Foundation.NSNumber[] Rect = handler.BKDView.RegionOfInterest;

            if (Rect.Count() == 4)
            {
                view.RegionOfInterest = (
                    (int)Rect[0],
                    (int)Rect[1],
                    (int)Rect[2],
                    (int)Rect[3]
                );
            }
        }
    }


    private static void MapStartScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is IBarkoderDelegate barkoderDelegate)
        {
            handler.BKDView?.StartScanning((completion) =>
            {

                
                // SDK Results
                BKDecoderResult[] results = completion.Results;

                // Maui wrapper results
                BarcodeResult[] barcodeResults = new BarcodeResult[results.Length];

                for (int i = 0; i < results.Length; i++)
                {
                    List<ImageData> mrzImages = new List<ImageData>();

                    // Convert NSDictionary to Dictionary<string, object>
                    NSDictionary extra = results[i].Extra;
                    Dictionary<string, object>? extraDict = null;

                    if (extra != null && extra.Count > 0)
                    {
                        extraDict = new Dictionary<string, object>();
                        foreach (var key in extra.Keys)
                        {
                            if (key is NSString nsKey)
                            {
                                NSObject? value = extra.ObjectForKey(nsKey);
                                if (value != null)
                                {
                                    // Handle value types accordingly
                                    if (value is NSString stringValue)
                                    {
                                        extraDict[nsKey.ToString()] = stringValue.ToString();
                                    }
                                    else if (value is NSNumber numberValue)
                                    {
                                        extraDict[nsKey.ToString()] = numberValue.ToString(); // Convert number to string
                                    }
                                    else
                                    {
                                        extraDict[nsKey.ToString()] = value.ToString(); // Fallback for unknown types
                                    }
                                }
                            }
                        }
                    }

                    // Convert Images
                    if (results[i].Images != null)
                    {
                        foreach (var image in results[i].Images)
                        {
                            ImageSource? imageSource = UIImageToImageSource(image.Image);
                            if (imageSource != null)
                            {
                                mrzImages.Add(new ImageData(image.Name, imageSource));
                            }
                        }
                    }
                    BarcodeLocation location = ConvertLocation(completion.Locations, i);

                    NSData binaryData = results[i].BinaryData;
                    string binaryDataAsBase64 = binaryData != null
                        ? Convert.ToBase64String(binaryData.ToArray())
                        : string.Empty;

                    var sadlImage = handler.BKDView.SadlImage(results[i].Extra);
                    var sadlIageBase64 = UIImageToBase64(sadlImage);

                    // Create BarcodeResult for each scanned result
                    BarcodeResult barcodeResult = new BarcodeResult(
                        results[i].TextualData,
                        results[i].BarcodeTypeName,
                        extraDict, // Pass the converted dictionary here
                        "", // Provide the CharacterSet
                        mrzImages,
                        location,
                        binaryDataAsBase64,
                        sadlIageBase64,
                        results[i].IsMatched
                    );

                    barcodeResults[i] = barcodeResult;
                }

                ImageSource originalImageSource = Base64ToImageSource(completion.ImageInBase64);

                // Convert each thumbnail from `UIImage` to `ImageSource`
                ImageSource[] thumbnails = completion.Thumbnails != null
                    ? completion.Thumbnails
                        .Select(uiImage => UIImageToImageSource(uiImage))
                        .Where(src => src != null)
                        .Cast<ImageSource>()
                        .ToArray()
                    : Array.Empty<ImageSource>();

                // Call the 3-argument method
                barkoderDelegate?.DidFinishScanning(barcodeResults, thumbnails, originalImageSource);

            });
        }
    }


public static string UIImageToBase64(UIImage image)
{
    if (image == null)
        return ""; // return empty string if no image

    // Convert UIImage to PNG data
    using (NSData imageData = image.AsPNG())
    {
        // Convert NSData to Base64 string
        return imageData.GetBase64EncodedString(NSDataBase64EncodingOptions.None);
    }
}




private static void MapScanImage(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // Ensure `arg3` is cast to `dynamic` to access its properties.
        try
        {
            dynamic arguments = arg3;

            if (arguments.barkoderDelegate is IBarkoderDelegate barkoderDelegate)
            {
                string base64Image = arguments.base64Image;

                // Create UIImage from base64 string
                UIImage image = ConvertBase64ToUIImage(base64Image);

                // Call the scanImage method, just like startScanning, and use the completion handler
                handler.BKDView?.ScanImage(image, handler.BKDView?.Config, (completion) =>
                {
                    // SDK Results
                    BKDecoderResult[] results = completion.Results;

                    // Maui wrapper results
                    BarcodeResult[] barcodeResults = new BarcodeResult[results.Length];

                    // Converting from SDK results -> Maui wrapper results
                    for (int i = 0; i < results.Length; i++)
                    {
                        List<ImageData> mrzImages = new List<ImageData>();
                        // Convert NSDictionary to Dictionary<string, object>
                        NSDictionary extra = results[i].Extra;
                        Dictionary<string, object>? extraDict = null;

                        if (extra != null && extra.Count > 0)
                        {
                            extraDict = new Dictionary<string, object>();
                            foreach (var key in extra.Keys)
                            {
                                if (key is NSString nsKey)
                                {
                                    NSObject? value = extra.ObjectForKey(nsKey);
                                    if (value != null)
                                    {
                                        // Handle value types accordingly
                                        if (value is NSString stringValue)
                                        {
                                            extraDict[nsKey.ToString()] = stringValue.ToString();
                                        }
                                        else if (value is NSNumber numberValue)
                                        {
                                            extraDict[nsKey.ToString()] = numberValue.ToString(); // Convert number to string
                                        }
                                        else
                                        {
                                            extraDict[nsKey.ToString()] = value.ToString(); // Fallback for unknown types
                                        }
                                    }
                                }
                            }
                        }

                        // Assuming you have a similar structure to access images
                        if (results[i].Images != null)
                        {
                            foreach (var image in results[i].Images)
                            {
                                ImageSource? imageSource = UIImageToImageSource(image.Image);
                                if (imageSource != null)
                                {
                                    mrzImages.Add(new ImageData(image.Name, imageSource));
                                }
                            }
                        }
                        BarcodeLocation location = ConvertLocation(completion.Locations, i);

                        NSData binaryData = results[i].BinaryData;
                        string binaryDataAsBase64 = binaryData != null
                            ? Convert.ToBase64String(binaryData.ToArray())
                            : string.Empty;


                        var sadlImage = handler.BKDView.SadlImage(results[i].Extra);
                        var sadlIageBase64 = UIImageToBase64(sadlImage);

                        // Create BarcodeResult for each scanned result
                        BarcodeResult barcodeResult = new BarcodeResult(
                            results[i].TextualData,
                            results[i].BarcodeTypeName,
                            extraDict, // Pass the converted dictionary here
                            "", // Provide the CharacterSet
                            mrzImages,
                            location,
                            binaryDataAsBase64,
                            sadlIageBase64,
                            results[i].IsMatched
                        );

                        barcodeResults[i] = barcodeResult;
                    }

                    ImageSource[] thumbnails = completion.Thumbnails != null
              ? completion.Thumbnails
                  .Select(uiImage => UIImageToImageSource(uiImage))
                  .Where(src => src != null)
                  .Cast<ImageSource>()
                  .ToArray()
              : Array.Empty<ImageSource>();

                    // Pass results back to the delegate
                    barkoderDelegate?.DidFinishScanning(barcodeResults, thumbnails, Base64ToImageSource(completion.ImageInBase64));
                });
            }
        }
        catch (RuntimeBinderException e)
        {
            Console.WriteLine("MapScanImage: Argument type is incorrect or missing required properties.");
            Console.WriteLine(e.Message);
        }
    }

    private static BarcodeLocation ConvertLocation(NSArray<NSArray<NSValue>> allLocations, int index)
    {
        var location = new BarcodeLocation();
        location.Points = new List<BarcodePoint>();

        if (allLocations == null || index >= (int)allLocations.Count)  // ← cast here
            return location;

        var nsPointArray = allLocations[index];

        foreach (var val in nsPointArray)
        {
            if (val is NSValue nsValue)
            {
                var cg = nsValue.CGPointValue;
                location.Points.Add(new BarcodePoint((float)cg.X, (float)cg.Y));
            }
        }

        location.LocationName = $"location_{index}";
        return location;
    }

    private static UIImage ConvertBase64ToUIImage(string base64Image)
    {
        try
        {
            // Decode base64 string to byte array
            byte[] imageData = Convert.FromBase64String(base64Image);

            // Create NSData from byte array
            NSData data = NSData.FromArray(imageData);

            // Create UIImage from NSData
            return UIImage.LoadFromData(data);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error converting base64 string to UIImage: {ex.Message}");
            return null;
        }
    }

    private static void MapStopScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.StopScanning();
    }

    private static void MapSelectVisibleBarcodes(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.SelectVisibleBarcodes();
    }

    private static void MapConfigureZoomButton(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // 1. Basic checks
        if (handler?.BKDView == null || arg3 is not object parameters)
            return;

        var type = parameters.GetType();

        // 2. Extract and Convert Parameters (Common Properties)

        bool visible = Convert.ToBoolean(type.GetProperty("visible")?.GetValue(parameters));

        // Position conversion (same logic as CloseButton)
        var positionObj = type.GetProperty("position")?.GetValue(parameters);
        NSValue? positionNSValue = null;
        float[] positionFloats;
        if (positionObj is float[] floatArray)
        {
            positionFloats = floatArray;
        }
        else if (positionObj is IEnumerable<object> positionEnumerable)
        {
            positionFloats = positionEnumerable.Select(x => Convert.ToSingle(x)).ToArray();
        }
        else
        {
            positionFloats = Array.Empty<float>();
        }

        if (positionFloats.Length >= 2)
        {
            var point = new CoreGraphics.CGPoint(positionFloats[0], positionFloats[1]);
            positionNSValue = NSValue.FromCGPoint(point);
        }
        else if (positionFloats.Length == 4)
        {
            var rect = new CoreGraphics.CGRect(
                positionFloats[0], positionFloats[1],
                positionFloats[2], positionFloats[3]
            );
            positionNSValue = NSValue.FromCGRect(rect);
        }

        NSNumber? iconSize = new NSNumber(Convert.ToSingle(type.GetProperty("iconSize")?.GetValue(parameters)));
        NSNumber? cornerRadius = new NSNumber(Convert.ToSingle(type.GetProperty("cornerRadius")?.GetValue(parameters)));
        NSNumber? padding = new NSNumber(Convert.ToSingle(type.GetProperty("padding")?.GetValue(parameters)));

        string? tintColorHex = type.GetProperty("tintColor")?.GetValue(parameters) as string;
        string? backgroundColorHex = type.GetProperty("backgroundColor")?.GetValue(parameters) as string;

        // NOTE: Assume HexColorToUIColor is available
        UIColor? tintColor = string.IsNullOrWhiteSpace(tintColorHex) ? null : HexColorToUIColor(tintColorHex);
        UIColor? backgroundColor = string.IsNullOrWhiteSpace(backgroundColorHex) ? null : HexColorToUIColor(backgroundColorHex);

        bool useCustomIconBool = Convert.ToBoolean(type.GetProperty("useCustomIcon")?.GetValue(parameters));
        NSNumber? useCustomIcon = new NSNumber(useCustomIconBool);

        // 3. Extract and Convert Image Parameters (Zoom-Specific)

        // Zoomed In Icon
        string? base64IconIn = type.GetProperty("customIconZoomedInBase64")?.GetValue(parameters) as string;
        // NOTE: Assume DecodeBase64ToUIImage is available
        UIImage? customIconZoomedIn = DecodeBase64ToUIImage(base64IconIn);

        // Zoomed Out Icon
        string? base64IconOut = type.GetProperty("customIconZoomedOutBase64")?.GetValue(parameters) as string;
        UIImage? customIconZoomedOut = DecodeBase64ToUIImage(base64IconOut);

        // 4. Extract and Convert Factor Parameters

        NSNumber? zoomedInFactor = new NSNumber(Convert.ToSingle(type.GetProperty("zoomedInFactor")?.GetValue(parameters)));
        NSNumber? zoomedOutFactor = new NSNumber(Convert.ToSingle(type.GetProperty("zoomedOutFactor")?.GetValue(parameters)));

        // 5. Call the Native iOS Binding method
        handler.BKDView.ConfigureZoomButton(
            visible,
            positionNSValue,
            iconSize,
            tintColor,
            backgroundColor,
            cornerRadius,
            padding,
            useCustomIcon,
            customIconZoomedIn,
            customIconZoomedOut,
            zoomedInFactor,
            zoomedOutFactor
        );
    }

    private static void MapConfigureFlashButton(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // 1. Basic checks
        if (handler?.BKDView == null || arg3 is not object parameters)
            return;

        var type = parameters.GetType();

        // 2. Extract and Convert Parameters (Common Properties)

        bool visible = Convert.ToBoolean(type.GetProperty("visible")?.GetValue(parameters));

        // Position conversion (same logic as CloseButton)
        var positionObj = type.GetProperty("position")?.GetValue(parameters);
        NSValue? positionNSValue = null;
        float[] positionFloats;
        if (positionObj is float[] floatArray)
        {
            positionFloats = floatArray;
        }
        else if (positionObj is IEnumerable<object> positionEnumerable)
        {
            positionFloats = positionEnumerable.Select(x => Convert.ToSingle(x)).ToArray();
        }
        else
        {
            positionFloats = Array.Empty<float>();
        }

        if (positionFloats.Length >= 2)
        {
            var point = new CoreGraphics.CGPoint(positionFloats[0], positionFloats[1]);
            positionNSValue = NSValue.FromCGPoint(point);
        }
        else if (positionFloats.Length == 4)
        {
            var rect = new CoreGraphics.CGRect(
                positionFloats[0], positionFloats[1],
                positionFloats[2], positionFloats[3]
            );
            positionNSValue = NSValue.FromCGRect(rect);
        }

        NSNumber? iconSize = new NSNumber(Convert.ToSingle(type.GetProperty("iconSize")?.GetValue(parameters)));
        NSNumber? cornerRadius = new NSNumber(Convert.ToSingle(type.GetProperty("cornerRadius")?.GetValue(parameters)));
        NSNumber? padding = new NSNumber(Convert.ToSingle(type.GetProperty("padding")?.GetValue(parameters)));

        string? tintColorHex = type.GetProperty("tintColor")?.GetValue(parameters) as string;
        string? backgroundColorHex = type.GetProperty("backgroundColor")?.GetValue(parameters) as string;

        // NOTE: Assume HexColorToUIColor is available
        UIColor? tintColor = string.IsNullOrWhiteSpace(tintColorHex) ? null : HexColorToUIColor(tintColorHex);
        UIColor? backgroundColor = string.IsNullOrWhiteSpace(backgroundColorHex) ? null : HexColorToUIColor(backgroundColorHex);

        bool useCustomIconBool = Convert.ToBoolean(type.GetProperty("useCustomIcon")?.GetValue(parameters));
        NSNumber? useCustomIcon = new NSNumber(useCustomIconBool);

        // 3. Extract and Convert Image Parameters (Flash-Specific)

        // Flash On Icon
        string? base64IconOn = type.GetProperty("customIconFlashOnBase64")?.GetValue(parameters) as string;
        // NOTE: Assume DecodeBase64ToUIImage is available
        UIImage? customIconFlashOn = DecodeBase64ToUIImage(base64IconOn);

        // Flash Off Icon
        string? base64IconOff = type.GetProperty("customIconFlashOffBase64")?.GetValue(parameters) as string;
        UIImage? customIconFlashOff = DecodeBase64ToUIImage(base64IconOff);

        // 4. Call the Native iOS Binding method
        handler.BKDView.ConfigureFlashButton(
            visible,
            positionNSValue,
            iconSize,
            tintColor,
            backgroundColor,
            cornerRadius,
            padding,
            useCustomIcon,
            customIconFlashOn,
            customIconFlashOff
        );
    }

    private static void MapConfigureCloseButton(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        // 1. Basic checks
        // BKDView is the native iOS BarkoderView instance from your binding
        if (handler?.BKDView == null || arg3 is not object parameters)
            return;

        var type = parameters.GetType();

        // 2. Extract and Convert Parameters from the anonymous object

        // a) visible (bool -> bool)
        bool visible = Convert.ToBoolean(type.GetProperty("visible")?.GetValue(parameters));

        // b) position (float[] -> NSValue)
        var positionObj = type.GetProperty("position")?.GetValue(parameters);
        NSValue? positionNSValue = null;

        float[] positionFloats;
        if (positionObj is float[] floatArray)
        {
            positionFloats = floatArray;
        }
        else if (positionObj is IEnumerable<object> positionEnumerable)
        {
            // This handles collections where elements are boxed as 'object'
            positionFloats = positionEnumerable.Select(x => Convert.ToSingle(x)).ToArray();
        }
        else
        {
            positionFloats = Array.Empty<float>();
        }

        // The iOS native method expects an NSValue for position.
        // If your position array contains a CGPoint (2 elements) or CGRect (4 elements), 
        // you must convert it. Assuming CGPoint (x, y) for simplicity, if length is 2.
        if (positionFloats.Length >= 2)
        {
            var point = new CoreGraphics.CGPoint(positionFloats[0], positionFloats[1]);
            positionNSValue = NSValue.FromCGPoint(point);
        }
        // For CGRect (x, y, width, height)
        else if (positionFloats.Length == 4)
        {
            var rect = new CoreGraphics.CGRect(
                positionFloats[0], positionFloats[1],
                positionFloats[2], positionFloats[3]
            );
            positionNSValue = NSValue.FromCGRect(rect);
        }

        // c) iconSize, cornerRadius, padding (float -> NSNumber)
        NSNumber? iconSize = new NSNumber(Convert.ToSingle(type.GetProperty("iconSize")?.GetValue(parameters)));
        NSNumber? cornerRadius = new NSNumber(Convert.ToSingle(type.GetProperty("cornerRadius")?.GetValue(parameters)));
        NSNumber? padding = new NSNumber(Convert.ToSingle(type.GetProperty("padding")?.GetValue(parameters)));

        // d) tintColor, backgroundColor (string Hex -> UIColor)
        string? tintColorHex = type.GetProperty("tintColor")?.GetValue(parameters) as string;
        string? backgroundColorHex = type.GetProperty("backgroundColor")?.GetValue(parameters) as string;

        // NOTE: Replace 'Util.HexColorToUIColor' with your actual helper method
        UIColor? tintColor = string.IsNullOrWhiteSpace(tintColorHex) ? null : HexColorToUIColor(tintColorHex);
        UIColor? backgroundColor = string.IsNullOrWhiteSpace(backgroundColorHex) ? null : HexColorToUIColor(backgroundColorHex);

        // e) useCustomIcon (bool -> NSNumber)
        bool useCustomIconBool = Convert.ToBoolean(type.GetProperty("useCustomIcon")?.GetValue(parameters));
        NSNumber? useCustomIcon = new NSNumber(useCustomIconBool);

        // f) customIcon (Base64 string -> UIImage)
        string? base64CustomIcon = type.GetProperty("customIconBase64")?.GetValue(parameters) as string;
        // NOTE: Replace 'DecodeBase64ToUIImage' with your actual helper method
        UIImage? customIcon = DecodeBase64ToUIImage(base64CustomIcon);

        // g) onClose (Action -> Action / native block)
        Action? onClose = type.GetProperty("onClose")?.GetValue(parameters) as Action;
        // The native binding accepts a C# Action directly for the block argument.

        // 3. Call the Native iOS Binding method
        handler.BKDView.ConfigureCloseButton(
            visible,
            positionNSValue,
            iconSize,
            tintColor,
            backgroundColor,
            cornerRadius,
            padding,
            useCustomIcon,
            customIcon,
            onClose
        );
    }

    public static UIImage? DecodeBase64ToUIImage(string? base64String)
    {
        if (string.IsNullOrWhiteSpace(base64String))
        {
            return null;
        }

        try
        {
            // 1. Convert the Base64 string to a byte array
            byte[] imageBytes = Convert.FromBase64String(base64String);

            // 2. Convert the byte array to NSData
            // NSData is the Objective-C/iOS equivalent of a raw byte buffer
            NSData imageData = NSData.FromArray(imageBytes);

            // 3. Create a UIImage from the NSData
            // This is the standard way to load an image from raw data on iOS
            return UIImage.LoadFromData(imageData);
        }
        catch (FormatException)
        {
            // Handle cases where the string is not a valid Base64 format
            Console.WriteLine("Error: Invalid Base64 string provided for image decoding.");
            return null;
        }
        catch (Exception ex)
        {
            // Handle other potential exceptions (e.g., data corruption, memory issues)
            Console.WriteLine($"Error loading UIImage from data: {ex.Message}");
            return null;
        }
    }

    public static UIColor? HexColorToUIColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return null;
        }

        // Remove the '#' prefix if it exists
        string colorString = hex.Trim().Replace("#", string.Empty);

        // Default to fully opaque (FF) if only 6 digits are provided
        uint alpha = 255;
        uint red, green, blue;

        try
        {
            if (colorString.Length == 8) // AARRGGBB format
            {
                // Parse A, R, G, B components
                alpha = uint.Parse(colorString.Substring(0, 2), NumberStyles.HexNumber);
                red = uint.Parse(colorString.Substring(2, 2), NumberStyles.HexNumber);
                green = uint.Parse(colorString.Substring(4, 2), NumberStyles.HexNumber);
                blue = uint.Parse(colorString.Substring(6, 2), NumberStyles.HexNumber);
            }
            else if (colorString.Length == 6) // RRGGBB format
            {
                // Parse R, G, B components (alpha is already 255/1.0f)
                red = uint.Parse(colorString.Substring(0, 2), NumberStyles.HexNumber);
                green = uint.Parse(colorString.Substring(2, 2), NumberStyles.HexNumber);
                blue = uint.Parse(colorString.Substring(4, 2), NumberStyles.HexNumber);
            }
            else
            {
                // Invalid length
                return null;
            }
        }
        catch (FormatException)
        {
            Console.WriteLine($"Error: Invalid hex color format provided: {hex}");
            return null;
        }

        // Convert 0-255 values to floating-point values (0.0f - 1.0f) expected by UIColor
        return UIColor.FromRGBA(
            (nfloat)red / 255.0f,
            (nfloat)green / 255.0f,
            (nfloat)blue / 255.0f,
            (nfloat)alpha / 255.0f
        );
    }

 

    private static void MapCaptureImage(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.CaptureImage();
    }

    private static void MapPauseScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.PauseScanning();
    }

    private static void MapFreezeScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.FreezeScanning();
    }


    private static void MapUnfreezeScanning(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.UnfreezeScanning();
    }

    private static void MapResetARCache(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.ResetARCache();
    }


    private static void MapRegionOfInterestVisible(BarkoderViewHandler handler, BarkoderView view)
    {
        handler.BKDView?.SetRegionOfInterestVisibleWithArg(view.RegionOfInterestVisible);
    }

    private static void MapFlashEnable(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetFlashEnabledWithArg(enabled);
        }
    }

    private static void MapSetZoomFactor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is float zoomFactor)
        {
            handler.BKDView?.SetZoomFactorWithArg(zoomFactor);
        }
    }

    private static void MapSetScanningIndicatorAlwaysVisibleEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetScanningIndicatorAlwaysVisible(enabled);
        }

    }

    private static void MapSetShowDuplicatesLocation(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetShowDuplicatesLocation(enabled);
        }

    }

    private static void MapSetScanningIndicatorAnimationMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int animationMode) && (handler.BKDView != null))
        {
            handler.BKDView.SetScanningIndicatorAnimationMode(animationMode);
        }

    }

    private static void MapSetScanningIndicatorColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor)
        {
            handler.BKDView?.SetScanningIndicatorColorHex(hexColor);
        }
    }

    private static void MapSetScanningIndicatorWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((AsFloat(arg3) is float indicatorWidth) && (handler.BKDView != null))
        {
            handler.BKDView.SetScanningIndicatorWidth(indicatorWidth);
        }
    }

    private static void MapSetEnableComposite(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int enableComposite) && (handler.BKDView != null))
        {
            handler.BKDView.SetEnableComposite(enableComposite);
        }
    }

    public static void MapSetCustomOption(BarkoderViewHandler handler, BarkoderView view, object? argument)
    {
        if (handler.BKDView != null && handler.BKDView.Config != null && argument is ValueTuple<string, int> customOption)
        {
            var (optionName, optionValue) = customOption; // Deconstruct the tuple
            Console.WriteLine($"Setting custom option: {optionName} = {optionValue}");
            handler.BKDView.SetCustomOption(optionName, optionValue);
            // Assuming BKDView has a method to handle custom options
           
        }
        else
        {
            Console.WriteLine("MapSetCustomOption: BKDView or Config is null, or argument is invalid.");
        }
    }

    private static void MapSetVibrateOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetVibrateOnSuccessEnabledWithArg(enabled);
        }
    }

    private static void MapSetBeepOnSuccessEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetBeepOnSuccessEnabledWithArg(enabled);
        }
    }

    private static void MapSetLocationInImageResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetLocationInImageResultEnabledWithArg(enabled);
        }
    }

    private static void MapSetLocationInPreviewEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetLocationInPreviewEnabledWithArg(enabled);
        }
    }

    private static void MapSetCloseSessionOnResult(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetCloseSessionOnResultEnabledWithArg(enabled);
        }
    }

    private static void MapSetARContinueScanningOnLimit(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetARContinueScanningOnLimitWithArg(enabled);
        }
    }

    private static void MapSetAREmitResultsAtSessionEndOnly(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetAREmitResultsAtSessionEndOnlyWithArg(enabled);
        }
    }

    private static void MapSetImageResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetImageResultEnabledWithArg(enabled);
        }
    }

    private static void MapSetRoiLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((AsFloat(arg3) is float width) && (handler.BKDView != null))
        {
            handler.BKDView.SetRoiLineWidthWithArg(width);
        }
    }

    private static void MapSetRegionOfInterestVisible(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool visible)
        {
            handler.BKDView?.SetRegionOfInterestVisibleWithArg(visible);
        }
    }

    private static void MapSetPinchToZoomEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is bool enabled)
        {
            handler.BKDView?.SetPinchToZoomEnabledWithArg(enabled);
        }
    }

    private static void MapSetRoiLineColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor)
        {
            handler.BKDView?.SetRoiLineColorWithArg(hexColor);
        }
    }

    private static void MapSetLocationLineColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor)
        {
            handler.BKDView?.SetLocationLineColorWithArg(hexColor);
        }
    }
     private static void MapSetARSelectedLocationColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string color) && (handler.BKDView != null))
        {
            handler.BKDView.SetARSelectedLocationLineColor(color);
        }
    }

      private static void MapSetARNonSelectedLocationColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string color) && (handler.BKDView != null))
        {
            handler.BKDView.SetARNonSelectedLocationLineColor(color);
        }

    }

         private static void MapSetARLocationTransitionSpeed(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double transitionSpeed) && (handler.BKDView != null))
        {
            handler.BKDView.SetARLocationTransitionSpeed((float)transitionSpeed);
        }
    }

    private static void MapSetDoubleTapToFreezeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool doubleTapToFreez) && (handler.BKDView != null))
        {
            handler.BKDView.SetARDoubleTapToFreezeEnabled(doubleTapToFreez);
        }
    }

    private static void MapSetARReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetARReturnOnlyMatchedResults(enabled);
        }
    }

    private static void MapSetARDisplayOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetARDisplayOnlyMatchedResults(enabled);
        }
    }

    private static void MapSetDecoderMatchFilter(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string matchFilter) && (handler.BKDView != null))
        {
            handler.BKDView.SetDecoderMatchFilter(matchFilter);
        }
    }

    private static void MapSetDecoderReturnOnlyMatchedResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetDecoderReturnOnlyMatchedResults(enabled);
        }
    }

    private static void MapSetARHeaderTextFormat(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string headerFormatText) && (handler.BKDView != null))
        {
            handler.BKDView.SetARHeaderTextFormat(headerFormatText);
        }
    }

    private static void MapSetRoiOverlayBackgroundColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if (arg3 is string hexColor)
        {
            handler.BKDView?.SetRoiOverlayBackgroundColorWithArg(hexColor);
        }
    }

    private static void MapSetLocationLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((AsFloat(arg3) is float width) && (handler.BKDView != null))
        {
            handler.BKDView.SetLocationLineWidthWithArg(width);
        }
    }

     private static void MapSetARSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double locationWidth) && (handler.BKDView != null))
        {
            handler.BKDView.SetARSelectedLocationLineWidth((float)locationWidth);
        }
    }

     private static void MapSetARNonSelectedLocationLineWidth(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double locationWidth) && (handler.BKDView != null))
        {
            handler.BKDView.SetARNonSelectedLocationLineWidth((float)locationWidth);
        }

    }
    private static void MapSetRegionOfInterest(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int[] roi) && (handler.BKDView != null))
        {
            try
            {
                handler.BKDView.SetRegionOfInterestWithLeft(roi[0], roi[1], roi[2], roi[3]);
            }
            catch
            {
                // TODO: - Handle errors
            }
        }
    }

    private static void MapSetBarkoderResolution(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonBarkoderResolution barkoderResolution) && (handler.BKDView != null))
        {
            switch (barkoderResolution)
            {
                case CommonBarkoderResolution.FHD:
                    {
                        handler.BKDView.SetBarkoderResolutionWithArg(iOSBarkoderResolution.FHD);
                        break;
                    }
                case CommonBarkoderResolution.HD:
                    {
                        handler.BKDView.SetBarkoderResolutionWithArg(iOSBarkoderResolution.HD);
                        break;
                    }
                case CommonBarkoderResolution.UHD:
                    {
                        handler.BKDView.SetBarkoderResolutionWithArg(iOSBarkoderResolution.UHD);
                        break;
                    }
            }
        }
    }

    private static void MapSetBarkoderARMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonBarkoderARMode barkoderARMode) && (handler.BKDView != null))
        {
            switch (barkoderARMode)
            {
                case CommonBarkoderARMode.OFF:
                    {
                        handler.BKDView.SetBarkoderARMode(0);
                        break;
                    }
                case CommonBarkoderARMode.InteractiveDisabled:
                    {
                        handler.BKDView.SetBarkoderARMode(1);
                        break;
                    }
                case CommonBarkoderARMode.InteractiveEnabled:
                    {
                        handler.BKDView.SetBarkoderARMode(2);
                        break;
                    }
                case CommonBarkoderARMode.NonInteractive:
                    {
                        handler.BKDView.SetBarkoderARMode(3);
                        break;
                    }
                case CommonBarkoderARMode.MatchFilter:
                    {
                        handler.BKDView.SetBarkoderARMode(4);
                        break;
                    }
            }
        }

    }

     private static void MapSetBarkoderARHeaderShowMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonBarkoderARHeaderShowMode barkoderARHeaderShowMode) && (handler.BKDView != null))
        {
            switch (barkoderARHeaderShowMode)
            {
                case CommonBarkoderARHeaderShowMode.NEVER:
                    {
                        handler.BKDView.SetBarkoderARHeaderShowMode(0);
                        break;
                    }
                case CommonBarkoderARHeaderShowMode.ONSELECTED:
                    {
                        handler.BKDView.SetBarkoderARHeaderShowMode(2);
                        break;
                    }
                case CommonBarkoderARHeaderShowMode.ALWAYS:
                    {
                        handler.BKDView.SetBarkoderARHeaderShowMode(1);
                        break;
                    }

            }
        }
    }

      private static void MapSetBarkoderARLocationType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonBarkoderLocationType barkoderARLocationType) && (handler.BKDView != null))
        {
            switch (barkoderARLocationType)
            {
                case CommonBarkoderLocationType.NONE:
                    {
                        handler.BKDView.SetBarkoderARLocationType(0);
                        break;
                    }
                case CommonBarkoderLocationType.TIGHT:
                    {
                        handler.BKDView.SetBarkoderARLocationType(1);
                        break;
                    }
                case CommonBarkoderLocationType.BOUNDINGBOX:
                    {
                        handler.BKDView.SetBarkoderARLocationType(2);
                        break;
                    }
            
            }
        }

    }

    private static void MapSetBarkoderARoverlayRefresh(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonBarkoderAROverlayRefresh barkoderAROverlayRefresh) && (handler.BKDView != null))
        {
            // The SDK's BarkoderAROverlayRefresh: Smooth = 0, Normal = 1
            switch (barkoderAROverlayRefresh)
            {
                case CommonBarkoderAROverlayRefresh.NORMAL:
                    {
                        handler.BKDView.SetBarkoderARoverlayRefresh(1);
                        break;
                    }
                case CommonBarkoderAROverlayRefresh.SMOOTH:
                    {
                        handler.BKDView.SetBarkoderARoverlayRefresh(0);
                        break;
                    }

            }
        }

    }

    private static void MapSetDecodingSpeed(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonDecodingSpeed decodingSpeed) && (handler.BKDView != null))
        {
            switch (decodingSpeed)
            {
                case CommonDecodingSpeed.Rigorous:
                    {
                        handler.BKDView.SetDecodingSpeedWithArg(3);
                        break;
                    }
                case CommonDecodingSpeed.Slow:
                    {
                        handler.BKDView.SetDecodingSpeedWithArg(2);
                        break;
                    }
                case CommonDecodingSpeed.Normal:
                    {
                        handler.BKDView.SetDecodingSpeedWithArg(1);
                        break;
                    }
                case CommonDecodingSpeed.Fast:
                    {
                        handler.BKDView.SetDecodingSpeedWithArg(0);
                        break;
                    }
            }
        }
    }

    private static void MapSetBarkoderRoiCenterMark(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonRoiCenterMark roiCenterMark) && (handler.BKDView != null))
        {
            if (handler.BKDView.Config == null)
            {
                LogRoi($"Command deferred: requested={roiCenterMark}, configReady=false");
                return;
            }

            switch (roiCenterMark)
            {
                case CommonRoiCenterMark.NONE:
                    {
                        handler.BKDView.SetRoiCenterMarkWithArg((nint)iOSRoiCenterMark.NONE);
                        LogRoi($"Command applied: requested={roiCenterMark}, native={handler.BKDView.BarkoderRoiCenterMark}");
                        break;
                    }
                case CommonRoiCenterMark.POINT:
                    {
                        handler.BKDView.SetRoiCenterMarkWithArg((nint)iOSRoiCenterMark.POINT);
                        LogRoi($"Command applied: requested={roiCenterMark}, native={handler.BKDView.BarkoderRoiCenterMark}");
                        break;
                    }
                case CommonRoiCenterMark.CROSSHAIR:
                    {
                        handler.BKDView.SetRoiCenterMarkWithArg((nint)iOSRoiCenterMark.CROSSHAIR);
                        LogRoi($"Command applied: requested={roiCenterMark}, native={handler.BKDView.BarkoderRoiCenterMark}");
                        break;
                    }
            }

        }
    }


    private static void MapSetFormattingType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonFormattingType formattingType) && (handler.BKDView != null))
        {
            switch (formattingType)
            {
                case CommonFormattingType.Automatic:
                    {
                        handler.BKDView.SetFormattingTypeWithArg(1);
                        break;
                    }
                case CommonFormattingType.Disabled:
                    {
                        handler.BKDView.SetFormattingTypeWithArg(0);
                        break;
                    }
                case CommonFormattingType.AAMVA:
                    {
                        handler.BKDView.SetFormattingTypeWithArg(3);
                        break;
                    }
                case CommonFormattingType.GS1:
                    {
                        handler.BKDView.SetFormattingTypeWithArg(2);
                        break;
                    }
                case CommonFormattingType.SADL:
                    {
                        handler.BKDView.SetFormattingTypeWithArg(4);
                        break;
                    }
                case CommonFormattingType.BCBP:
                    {
                        handler.BKDView.SetFormattingTypeWithArg(5);
                        break;
                    }
            }
        }
    }

    private static void MapSetCode39ChecksumType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonCode39ChecksumType code39ChecksumType) && (handler.BKDView != null))
        {
            switch (code39ChecksumType)
            {
                case CommonCode39ChecksumType.Disabled:
                    {
                        handler.BKDView.SetCode39ChecksumTypeWithArg(iOSCode39ChecksumType.disabled);
                        break;
                    }
                case CommonCode39ChecksumType.Enabled:
                    {
                        handler.BKDView.SetCode39ChecksumTypeWithArg(iOSCode39ChecksumType.enabled);
                        break;
                    }
            }
        }
    }

    private static void MapSetCode11ChecksumType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonCode11ChecksumType code11ChecksumType) && (handler.BKDView != null))
        {
            switch (code11ChecksumType)
            {
                case CommonCode11ChecksumType.Disabled:
                    {
                        handler.BKDView.SetCode11ChecksumTypeWithArg(iOSCode11ChecksumType.disabled);
                        break;
                    }
                case CommonCode11ChecksumType.Double:
                    {
                        // The binding's enum stops at single; the SDK's Code11Checksum has Code11_Checksum_Double = 2
                        handler.BKDView.SetCode11ChecksumTypeWithArg((iOSCode11ChecksumType)2);
                        break;
                    }
                case CommonCode11ChecksumType.Single:
                    {
                        handler.BKDView.SetCode11ChecksumTypeWithArg(iOSCode11ChecksumType.single);
                        break;
                    }
            }
        }
    }

    private static void MapSetMsiChecksumType(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonMsiChecksumType msiChecksumType) && (handler.BKDView != null))
        {
            switch (msiChecksumType)
            {
                case CommonMsiChecksumType.Disabled:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.disabled);
                        break;
                    }
                case CommonMsiChecksumType.Mod10:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.mod10);
                        break;
                    }
                case CommonMsiChecksumType.Mod1010:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.mod1010);
                        break;
                    }
                case CommonMsiChecksumType.Mod11:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.mod11);
                        break;
                    }
                case CommonMsiChecksumType.Mod1110:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.mod1110);
                        break;
                    }
                case CommonMsiChecksumType.Mod1110IBM:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.mod1110IBM);
                        break;
                    }
                case CommonMsiChecksumType.Mod11IBM:
                    {
                        handler.BKDView.SetMsiChecksumTypeWithArg(iOSMsiChecksumType.mod11IBM);
                        break;
                    }
            }
        }
    }

    private static void MapSetEncodingCharacterSet(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string encodingCharacterSet) && (handler.BKDView != null))
        {
            handler.BKDView.SetEncodingCharacterSetWithArg(encodingCharacterSet);
        }
    }

    private static void MapSetIdDocumentMasterChecksumEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetIdDocumentMasterChecksumEnabledWithArg(enabled);
            view.IsIdDocumentMasterChecksumEnabled = enabled;
        }
    }

    private static void MapSetDatamatrixDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetDatamatrixDpmModeEnabledWithArg(enabled);
            view.IsDatamatrixDpmModeEnabled = enabled;
        }
    }

    private static void MapSetQRDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetQRDpmModeEnabledWithArg(enabled);
            view.IsQRDpmModeEnabled = enabled;
        }
    }

    private static void MapSetQRMicroDpmModeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetQRMicroDpmModeEnabledWithArg(enabled);
            view.IsQRMicroDpmModeEnabled = enabled;
        }
    }

    private static void MapSetUpcEanDeblurEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetUpcEanDeblurEnabledWithArg(enabled);
        }
    }

    private static void MapSetEnableMisshaped1DEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetMisshaped1DEnabledWithArg(enabled);
        }
    }

    private static void MapSetBarcodeThumbnailOnResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetBarcodeThumbnailOnResultEnabledWithArg(enabled);
        }
    }
    private static void MapSetMaximumResultsCount(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int maximumResultsCount) && (handler.BKDView != null))
        {
            handler.BKDView.SetMaximumResultsCountWithArg(maximumResultsCount);
        }
    }
    private static void MapSetARResultLimit(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int resiltLimit) && (handler.BKDView != null))
        {
            handler.BKDView.SetARResultLimit(resiltLimit);
        }
    }

    private static void MapSetARHeaderHeight(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double headerHeight) && (handler.BKDView != null))
        {
            handler.BKDView.SetARHeaderHeight((float)headerHeight);
        }
    
}

     private static void MapSetARHeaderMaxTextHeight(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double maxTextHeight) && (handler.BKDView != null))
        {
            handler.BKDView.SetARHeaderMaxTextHeight((float)maxTextHeight);
        }
    }


     private static void MapSetARHeaderMinTextHeight(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double minTextHeight) && (handler.BKDView != null))
        {
            handler.BKDView.SetARHeaderMinTextHeight((float)minTextHeight);
        }
    }

     private static void MapSetARSelectedHeaderTextColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string color) && (handler.BKDView != null))
        {
            handler.BKDView.SetARSelectedHeaderTextColor(color);
        }
    }

     private static void MapSetARNonSelectedHeaderTextColor(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {

        if ((arg3 is string color) && (handler.BKDView != null))
        {
            handler.BKDView.SetARNonSelectedHeaderTextColor(color);
        }
    }

       private static void MapSetARHeaderVerticalTextMargin(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double verticalTextMargin) && (handler.BKDView != null))
        {
            handler.BKDView.SetARHeaderVerticalTextMargin((float)verticalTextMargin);
        }
    }

       private static void MapSetARHeaderHorizontalTextMargin(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double horizontalTextMargin) && (handler.BKDView != null))
        {
            handler.BKDView.SetARHeaderHorizontalTextMargin((float)horizontalTextMargin);
        }
    }

         private static void MapSetResultDisappearanceDelayMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int disappearanceDelayMs) && (handler.BKDView != null))
        {
            handler.BKDView.SetResultDisappearanceDelayMs(disappearanceDelayMs);
        }
    }

    private static void MapSetDuplicatesDelayMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int duplicatesDelayMs) && (handler.BKDView != null))
        {
            handler.BKDView.SetDuplicatesDelayMsWithArg(duplicatesDelayMs);
        }
    }

    private static void MapSetBarcodeTypeEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is BarcodeTypeEventArgs barcodeTypeEventArgs) && (handler.BKDView != null) && (handler.BKDView.Config?.DecoderConfig != null))
        {
            switch (barcodeTypeEventArgs.BarcodeType)
            {
                case Enums.BarcodeType.Aztec:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.aztec, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.AztecCompact:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.aztecCompact, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.QR:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.qr, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.QRMicro:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.qrMicro, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Code128:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.code128, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Code93:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.code93, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Code39:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.code39, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Codabar:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.codabar, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Code11:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.code11, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Msi:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.msi, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.UpcA:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.upcA, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.UpcE:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.upcE, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.UpcE1:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.upcE1, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Ean13:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.ean13, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Ean8:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.ean8, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.PDF417:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.pdf417, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.PDF417Micro:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.pdf417Micro, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Datamatrix:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.datamatrix, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Code25:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.code25, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Interleaved25:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.interleaved25, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Itf14:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.itf14, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Uata25:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.iata25, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Matrix25:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.matrix25, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Datalogic25:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.datalogic25, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Coop25:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.coop25, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Code32:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.code32, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Telepen:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.telepen, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Dotcode:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.dotcode, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.IDDocument:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.idDocument, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Databar14:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.databar14, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.DatabarLimited:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.databarLimited, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.DatabarExpanded:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.databarExpanded, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.PostalIMB:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.postalIMB, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Postnet:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.postnet, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Planet:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.planet, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.AustralianPost:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.australianPost, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.RoyalMail:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.royalMail, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.KIX:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.kix, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.JapanesePost:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.japanesePost, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Maxicode:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.maxicode, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.OCRText:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.ocrText, barcodeTypeEventArgs.Enabled);
                    break;
                // SDK 1.7.3 (native iOS SDK 2.0)
                case Enums.BarcodeType.RMQR:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.rmqr, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Pharmacode:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.pharmacode, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.PharmacodeTwoTrack:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.pharmacodeTwoTrack, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.UPU4State:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.upu4State, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.CanadaPost:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.canadaPost, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.HanXin:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.hanXin, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.Mailmark:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.mailmark, barcodeTypeEventArgs.Enabled);
                    break;
                case Enums.BarcodeType.CEPNet:
                    handler.BKDView.SetBarcodeTypeEnabledWithBarcodeType(BarcodeType.cepNet, barcodeTypeEventArgs.Enabled);
                    break;
            }
        }
    }

    private static void MapSetEnableVINRestrictions(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null) && (handler.BKDView.Config?.DecoderConfig != null))
        {
            handler.BKDView.SetEnableVINRestrictionsWithArg(enabled);
        }
    }

    private static void MapSetDynamicExposure(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int dynamicExposure) && (handler.BKDView != null))
        {
            handler.BKDView.SetDynamicExposure(dynamicExposure);
        }
    }


    private static void MapSetARImageResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetARImageResultEnabledWithArg(enabled);
        }
    }

    private static void MapSetARBarcodeThumbnailOnResultEnabled(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetARBarcodeThumbnailOnResultEnabledWithArg(enabled);
        }
    }

    private static void MapSetCamera(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is CommonBarkoderCameraPosition barkoderPosition) && (handler.BKDView != null))
        {
            switch (barkoderPosition)
            {
                case CommonBarkoderCameraPosition.BACK:
                    {
                        handler.BKDView.setCamera(BarkoderCameraPosition.BACK);
                        break;
                    }
                case CommonBarkoderCameraPosition.FRONT:
                    {
                        handler.BKDView.setCamera(BarkoderCameraPosition.FRONT);
                        break;
                    }
               
            }
        }


    }

    private static void MapSetCentricFocusAndExposure(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool centricFocus) && (handler.BKDView != null))
        {
            handler.BKDView.SetCentricFocusAndExposure(centricFocus);
        }
    }

    private static void MapSetUPCE1expandToUPCA(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetUPCE1expandToUPCA(enabled);
        }
    }

    private static void MapSetUPCEexpandToUPCA(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.SetUPCEexpandToUPCA(enabled);
        }
    }

    private static void MapSetVideoStabilization(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView != null))
        {
            handler.BKDView.setVideoStabilizationWithArg(enabled);
        }
    }


    private static void MapSetThresholdBetweenDuplicatesScans(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int thresholdBetweenDuplicatesScans) && (handler.BKDView != null) && (handler.BKDView.Config != null) && (handler.BKDView.Config?.DecoderConfig != null))
        {
            handler.BKDView.SetThresholdBetweenDuplicatesScansWithArg(thresholdBetweenDuplicatesScans);
        }
    }

    private static void MapSetPowerSavingMode(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int powerSavingMode) && (handler.BKDView != null) && (handler.BKDView.Config != null) && (handler.BKDView.Config?.DecoderConfig != null))
        {
            handler.BKDView.SetPowerSavingModeWithArg(powerSavingMode);
        }
    }

    private static void MapSetBarcodeTypeLengthRange(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is BarcodeRangeEventArg barcodeRangeEventArg) && (handler.BKDView != null))
        {
            switch (barcodeRangeEventArg.BarcodeType)
            {
                case CommonBarcodeType.Code128:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.code128, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                case CommonBarcodeType.Code93:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.code93, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                case CommonBarcodeType.Code39:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.code39, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                case CommonBarcodeType.Codabar:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.codabar, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                case CommonBarcodeType.Code11:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.code11, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                case CommonBarcodeType.Msi:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.msi, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                // the number of bars (SDK 1.7.3)
                case CommonBarcodeType.Pharmacode:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.pharmacode, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                case CommonBarcodeType.PharmacodeTwoTrack:
                    {
                        handler.BKDView.SetBarcodeTypeLengthRangeWithBarcodeType(BarcodeType.pharmacodeTwoTrack, barcodeRangeEventArg.Min, barcodeRangeEventArg.Max);
                        break;
                    }
                default:
                    {
                        break;
                    }
            }
        }
    }

    private static void MapConfigureBarkoder(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string configAsJsonString) && (handler.BKDView != null))
        {
            handler.BKDView.ConfigureBarkoder(configAsJsonString);

            // The SDK's applyConfigSettingsFromJson leaves roiOverlayBackgroundColor out: set it, as Android does
            string? overlayColor = null;
            try
            {
                var overlay = Newtonsoft.Json.Linq.JObject.Parse(configAsJsonString)["roiOverlayBackgroundColor"];
                overlayColor = overlay?.Type switch
                {
                    Newtonsoft.Json.Linq.JTokenType.Integer => $"#{(uint)(long)overlay:X8}",
                    Newtonsoft.Json.Linq.JTokenType.String => (string?)overlay,
                    _ => null,
                };
            }
            catch (Newtonsoft.Json.JsonException)
            {
                // Not JSON: the SDK took nothing either
            }

            if (!string.IsNullOrEmpty(overlayColor))
            {
                handler.BKDView.SetRoiOverlayBackgroundColorWithArg(overlayColor);
            }
        }
    }

    public List<Dictionary<string, string>> GetAvailableCameras()
    {
        var result = new List<Dictionary<string, string>>();

#if MACCATALYST
        if (BKDView != null)
        {
            try
            {
                var json = BKDView.GetAvailableCamerasAsJson();
                Console.WriteLine($"GetAvailableCameras JSON: {json}");
                if (!string.IsNullOrEmpty(json))
                {
                    var cameras = System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json);
                    if (cameras != null)
                    {
                        result = cameras;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GetAvailableCameras error: {ex.Message}");
            }
        }
#endif

        return result;
    }

    private static void MapSetCameraById(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
#if MACCATALYST
        if (arg3 is string cameraId && handler.BKDView != null)
        {
            handler.BKDView.SetCameraById(cameraId);
        }
#endif
    }

    private static ImageSource Base64ToImageSource(String imageInBase64format)
    {
        byte[] imageBytes = Convert.FromBase64String(imageInBase64format);

        MemoryStream stream = new MemoryStream(imageBytes);

        ImageSource imageSource = ImageSource.FromStream(() => stream);

        return imageSource;
    }

    public static ImageSource UIImageToImageSource(UIImage image)
    {
        if (image == null)
            return null;

        return ImageSource.FromStream(() => image.AsPNG().AsStream());
    }


    // SDK 1.7.3 (native iOS SDK 2.0). As on Android: the Map* methods read the SDK's value into the view when the
    // handler connects, the MapSet* methods write the view's value to the SDK. The proxy reads and writes the SDK's
    // BarkoderConfig, its decoder Config and its BarkoderARConfig.

    // The view, once the SDK has the config the getters read (before it, they would give back defaults).
    private BarkoderSDK.BarkoderView? DecoderReady => BKDView?.NativeDecoderConfig != null ? BKDView : null;
    private BarkoderSDK.BarkoderView? ConfigReady => BKDView?.NativeBarkoderConfig != null ? BKDView : null;
    private BarkoderSDK.BarkoderView? ARReady => BKDView?.NativeARConfig != null ? BKDView : null;

    // The binding's BarcodeType: the same order as the plugin's up to OCRText; Layout has no decoder of its own.
    private static BarcodeType? ToNativeBarcodeType(CommonBarcodeType barcodeType) => barcodeType switch
    {
        >= CommonBarcodeType.Aztec and <= CommonBarcodeType.OCRText => (BarcodeType)(int)barcodeType,
        CommonBarcodeType.RMQR => BarcodeType.rmqr,
        CommonBarcodeType.Pharmacode => BarcodeType.pharmacode,
        CommonBarcodeType.PharmacodeTwoTrack => BarcodeType.pharmacodeTwoTrack,
        CommonBarcodeType.UPU4State => BarcodeType.upu4State,
        CommonBarcodeType.CanadaPost => BarcodeType.canadaPost,
        CommonBarcodeType.HanXin => BarcodeType.hanXin,
        CommonBarcodeType.Mailmark => BarcodeType.mailmark,
        CommonBarcodeType.CEPNet => BarcodeType.cepNet,
        _ => null,
    };

    private static NSNumber[] ToNumbers(IEnumerable<float> values) => values.Select(value => new NSNumber(value)).ToArray();

    private static void MapScanLayout(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.ScanLayout = bkdView.ScanLayout ?? string.Empty;
    }

    private static void MapSetScanLayout(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string scanLayout) && (handler.BKDView is { } bkdView))
            bkdView.ScanLayout = scanLayout;
    }

    private static void MapCode128Deblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.Code128Deblur = (int)bkdView.Code128Deblur;
    }

    private static void MapSetCode128Deblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.Code128Deblur = value;
    }

    private static void MapQRDeblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.QRDeblur = (int)bkdView.QRDeblur;
    }

    private static void MapSetQRDeblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.QRDeblur = value;
    }

    private static void MapQREffort(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.QREffort = (int)bkdView.QREffort;
    }

    private static void MapSetQREffort(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.QREffort = value;
    }

    private static void MapQRSmartGrid(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.QRSmartGrid = (int)bkdView.QRSmartGrid;
    }

    private static void MapSetQRSmartGrid(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.QRSmartGrid = value;
    }

    private static void MapDatamatrixDeblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.DatamatrixDeblur = (int)bkdView.DatamatrixDeblur;
    }

    private static void MapSetDatamatrixDeblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.DatamatrixDeblur = value;
    }

    private static void MapDatamatrixEffort(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.DatamatrixEffort = (int)bkdView.DatamatrixEffort;
    }

    private static void MapSetDatamatrixEffort(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.DatamatrixEffort = value;
    }

    private static void MapDatamatrixSmartGrid(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.DatamatrixSmartGrid = (int)bkdView.DatamatrixSmartGrid;
    }

    private static void MapSetDatamatrixSmartGrid(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.DatamatrixSmartGrid = value;
    }

    private static void MapAztecDeblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.AztecDeblur = (int)bkdView.AztecDeblur;
    }

    private static void MapSetAztecDeblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.AztecDeblur = value;
    }

    private static void MapAztecSmartGrid(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.AztecSmartGrid = (int)bkdView.AztecSmartGrid;
    }

    private static void MapSetAztecSmartGrid(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.AztecSmartGrid = value;
    }

    private static void MapPDF417Deblur(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.PDF417Deblur = (int)bkdView.PDF417Deblur;
    }

    private static void MapSetPDF417Deblur(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.PDF417Deblur = value;
    }

    private static void MapPDF417Effort(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.PDF417Effort = (int)bkdView.PDF417Effort;
    }

    private static void MapSetPDF417Effort(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.PDF417Effort = value;
    }

    private static void MapOCRTextLanguages(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.OCRTextLanguages = bkdView.OCRTextLanguages ?? Array.Empty<string>();
    }

    private static void MapSetOCRTextLanguages(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is string[] languages) && (handler.BKDView is { } bkdView))
            bkdView.OCRTextLanguages = languages;
    }

    private static void MapDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.DecoderReady is { } bkdView)
            view.DecodingTimeoutMs = (int)bkdView.DecodingTimeoutMs;
    }

    private static void MapSetDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.DecodingTimeoutMs = value;
    }

    // The SDK's value now (the decoder Config.decodingTimeoutMs); null before the SDK has its decoder config
    public int? GetDecodingTimeoutMs() => DecoderReady is { } bkdView ? (int)bkdView.DecodingTimeoutMs : null;

    public bool IsShowFrameCandidatesEnabled() => ConfigReady?.ShowFrameCandidates ?? false;

    private static void MapSetShowFrameCandidates(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool enabled) && (handler.BKDView is { } bkdView))
            bkdView.ShowFrameCandidates = enabled;
    }

    private static void MapLocationCornerRadius(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ConfigReady is { } bkdView)
            view.LocationCornerRadius = bkdView.LocationCornerRadius;
    }

    private static void MapSetLocationCornerRadius(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.LocationCornerRadius = (float)value;
    }

    private static void MapResultConfirmationCount(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ConfigReady is { } bkdView)
            view.ResultConfirmationCount = (int)bkdView.ResultConfirmationCount;
    }

    private static void MapSetResultConfirmationCount(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ResultConfirmationCount = value;
    }

    private static void MapResultConfirmationMinDurationMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ConfigReady is { } bkdView)
            view.ResultConfirmationMinDurationMs = (int)bkdView.ResultConfirmationMinDurationMs;
    }

    private static void MapSetResultConfirmationMinDurationMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ResultConfirmationMinDurationMs = value;
    }

    private static void MapResultConfirmationTimeoutMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ConfigReady is { } bkdView)
            view.ResultConfirmationTimeoutMs = (int)bkdView.ResultConfirmationTimeoutMs;
    }

    private static void MapSetResultConfirmationTimeoutMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ResultConfirmationTimeoutMs = value;
    }

    private static void MapResultConfirmationResetOnNewBarcodeMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ConfigReady is { } bkdView)
            view.ResultConfirmationResetOnNewBarcodeMs = (int)bkdView.ResultConfirmationResetOnNewBarcodeMs;
    }

    private static void MapSetResultConfirmationResetOnNewBarcodeMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ResultConfirmationResetOnNewBarcodeMs = value;
    }

    private static void MapARLocationTransitionAcceleration(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARLocationTransitionAcceleration = bkdView.ARLocationTransitionAcceleration;
    }

    private static void MapSetARLocationTransitionAcceleration(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.ARLocationTransitionAcceleration = (float)value;
    }

    private static void MapARLocationTransitionDeceleration(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARLocationTransitionDeceleration = bkdView.ARLocationTransitionDeceleration;
    }

    private static void MapSetARLocationTransitionDeceleration(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.ARLocationTransitionDeceleration = (float)value;
    }

    private static void MapARUseGyroscope(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARUseGyroscope = bkdView.ARUseGyroscope;
    }

    private static void MapSetARUseGyroscope(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARUseGyroscope = value;
    }

    private static void MapARHideOutsideScanArea(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARHideOutsideScanArea = bkdView.ARHideOutsideScanArea;
    }

    private static void MapSetARHideOutsideScanArea(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARHideOutsideScanArea = value;
    }

    private static void MapARSkipTrackedRegions(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARSkipTrackedRegions = bkdView.ARSkipTrackedRegions;
    }

    private static void MapSetARSkipTrackedRegions(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARSkipTrackedRegions = value;
    }

    private static void MapARSkipRefreshMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARSkipRefreshMs = (int)bkdView.ARSkipRefreshMs;
    }

    private static void MapSetARSkipRefreshMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARSkipRefreshMs = value;
    }

    private static void MapARSkipMaxResults(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARSkipMaxResults = (int)bkdView.ARSkipMaxResults;
    }

    private static void MapSetARSkipMaxResults(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARSkipMaxResults = value;
    }

    private static void MapARSkipMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARSkipMaxSpeedPercent = bkdView.ARSkipMaxSpeedPercent;
    }

    private static void MapSetARSkipMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.ARSkipMaxSpeedPercent = (float)value;
    }

    private static void MapARSkipLookWhileMoving(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARSkipLookWhileMoving = bkdView.ARSkipLookWhileMoving;
    }

    private static void MapSetARSkipLookWhileMoving(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARSkipLookWhileMoving = value;
    }

    private static void MapARShowSkippedShade(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARShowSkippedShade = bkdView.ARShowSkippedShade;
    }

    private static void MapSetARShowSkippedShade(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARShowSkippedShade = value;
    }

    private static void MapARAppearDurationMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARAppearDurationMs = (int)bkdView.ARAppearDurationMs;
    }

    private static void MapSetARAppearDurationMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARAppearDurationMs = value;
    }

    private static void MapARAppearStartPercent(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARAppearStartPercent = (int)bkdView.ARAppearStartPercent;
    }

    private static void MapSetARAppearStartPercent(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARAppearStartPercent = value;
    }

    private static void MapARAppearCurve(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARAppearCurve = (int)bkdView.ARAppearCurve;
    }

    private static void MapSetARAppearCurve(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARAppearCurve = value;
    }

    private static void MapARCornerRadius(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARCornerRadius = bkdView.ARCornerRadius;
    }

    private static void MapSetARCornerRadius(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.ARCornerRadius = (float)value;
    }

    private static void MapARRevealMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARRevealMaxSpeedPercent = bkdView.ARRevealMaxSpeedPercent;
    }

    private static void MapSetARRevealMaxSpeedPercent(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.ARRevealMaxSpeedPercent = (float)value;
    }

    private static void MapARGlideMaxJump(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARGlideMaxJump = bkdView.ARGlideMaxJump;
    }

    private static void MapSetARGlideMaxJump(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is double value) && (handler.BKDView is { } bkdView))
            bkdView.ARGlideMaxJump = (float)value;
    }

    private static void MapARPredictionMaxMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARPredictionMaxMs = (int)bkdView.ARPredictionMaxMs;
    }

    private static void MapSetARPredictionMaxMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARPredictionMaxMs = value;
    }

    private static void MapARDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView is { } bkdView)
            view.ARDecodingTimeoutMs = (int)bkdView.ARDecodingTimeoutMs;
    }

    private static void MapSetARDecodingTimeoutMs(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ARDecodingTimeoutMs = value;
    }

    // The SDK's value now (BarkoderARConfig.decodingTimeoutMs); null before the SDK has its AR config
    public int? GetARDecodingTimeoutMs() => ARReady is { } bkdView ? (int)bkdView.ARDecodingTimeoutMs : null;

    private static void MapARScanLayoutAutoAccept(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARScanLayoutAutoAccept = bkdView.ARScanLayoutAutoAccept;
    }

    private static void MapSetARScanLayoutAutoAccept(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARScanLayoutAutoAccept = value;
    }

    private static void MapARScanLayoutTextInside(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.ARReady is { } bkdView)
            view.ARScanLayoutTextInside = bkdView.ARScanLayoutTextInside;
    }

    private static void MapSetARScanLayoutTextInside(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is bool value) && (handler.BKDView is { } bkdView))
            bkdView.ARScanLayoutTextInside = value;
    }

    // iOS has no getter for it: the proxy gives back the last value set (0, off, until then).
    private static void MapROIExposureMetering(BarkoderViewHandler handler, BarkoderView view)
    {
        if (handler.BKDView is { } bkdView)
            view.ROIExposureMetering = (int)bkdView.ROIExposureMetering;
    }

    private static void MapSetROIExposureMetering(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is int value) && (handler.BKDView is { } bkdView))
            bkdView.ROIExposureMetering = value;
    }

    private static void MapSetBarcodeTypeDecodingMethod(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is BarcodeDecodingMethodEventArgs args) && (handler.BKDView is { } bkdView)
            && (ToNativeBarcodeType(args.BarcodeType) is BarcodeType nativeType))
        {
            // The plugin's DecodingMethod has the SDK's values: Default 0, Segmented 1, Line 2, LineAndSegmented 3.
            bkdView.SetBarcodeTypeDecodingMethod(nativeType, (nint)(int)args.DecodingMethod);
        }
    }

    // The SDK's value now (SpecificConfig.decodingMethod); null before the SDK has its decoder config or for Layout
    public CommonDecodingMethod? GetBarcodeTypeDecodingMethod(CommonBarcodeType barcodeType)
    {
        if ((DecoderReady is not { } bkdView) || (ToNativeBarcodeType(barcodeType) is not BarcodeType nativeType))
            return null;
        var method = (int)bkdView.GetBarcodeTypeDecodingMethod(nativeType);
        return Enum.IsDefined(typeof(CommonDecodingMethod), method) ? (CommonDecodingMethod)method : CommonDecodingMethod.Default;
    }

    private static void MapResetScanLayout(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.ResetScanLayout();
    }

    private static void MapAcceptScanLayout(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        handler.BKDView?.AcceptScanLayout();
    }

    private static void MapSetExposureCompensationSequence(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is float[] sequence) && (handler.BKDView is { } bkdView))
            bkdView.SetExposureCompensationSequence(ToNumbers(sequence));
    }

    private static void MapSetCustomOptionString(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is ValueTuple<string, string> option) && (handler.BKDView is { } bkdView))
            bkdView.SetCustomOptionString(option.Item1 ?? string.Empty, option.Item2 ?? string.Empty);
    }

    public string GetCustomOptionString(string optionName)
    {
        if (DecoderReady is { } bkdView)
            return bkdView.GetCustomOptionString(optionName ?? string.Empty) ?? string.Empty;
        return string.Empty;
    }

    // [x, y, width, height] in points on iOS; the corner radius too.
    private static void MapConfigureScanLayoutButtons(BarkoderViewHandler handler, BarkoderView view, object? arg3)
    {
        if ((arg3 is not ScanLayoutButtonsEventArgs args) || (handler.BKDView is not { } bkdView))
            return;

        NSNumber[]? frame = args.Frame is { Length: 4 } f ? ToNumbers(f) : null;
        string? Title(int index) => args.Titles is { } titles && titles.Length > index ? titles[index] : null;
        UIImage? Icon(int index) => args.IconsBase64 is { } icons && icons.Length > index ? DecodeBase64ToUIImage(icons[index]) : null;
        UIColor? Background(int index) => args.BackgroundColors is { } colors && colors.Length > index
            ? ColorOrDefault(colors[index])
            : null;

        var weakView = new WeakReference<BarkoderView>(view);
        bkdView.ConfigureScanLayoutButtons(
            args.Visible,
            frame,
            Title(0),
            Title(1),
            Icon(0),
            Icon(1),
            ColorOrDefault(args.TextColor),
            Background(0),
            Background(1),
            Background(2),
            Background(3),
            args.CornerRadius >= 0 ? new NSNumber(args.CornerRadius) : null,
            payload =>
            {
                if (payload == null || !weakView.TryGetTarget(out var target))
                    return;

                // Read the native object here, on the SDK's thread; raise the event on the main thread.
                var state = ToScanLayoutState(payload);
                if (Microsoft.Maui.ApplicationModel.MainThread.IsMainThread)
                    target.RaiseScanLayoutStateChanged(state);
                else
                    Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() => target.RaiseScanLayoutStateChanged(state));
            });
    }

    // A null, empty or unreadable color keeps the SDK's.
    private static UIColor? ColorOrDefault(string? hexColor)
    {
        if (string.IsNullOrWhiteSpace(hexColor))
            return null;
        try
        {
            return HexColorToUIColor(hexColor);
        }
        catch
        {
            return null;
        }
    }

    private static ScanLayoutState ToScanLayoutState(ScanLayoutStatePayload payload)
    {
        // BarkoderScanLayoutAcceptState: waiting 0, required 1, complete 2, as the plugin's ScanLayoutAcceptState.
        var acceptState = (int)payload.AcceptState switch
        {
            2 => Enums.ScanLayoutAcceptState.Complete,
            1 => Enums.ScanLayoutAcceptState.Required,
            _ => Enums.ScanLayoutAcceptState.Waiting,
        };

        return new ScanLayoutState
        {
            AcceptState = acceptState,
            CanReset = payload.CanReset,
            FieldsRead = (int)payload.FieldsRead,
            FieldCount = (int)payload.FieldCount,
            Missing = payload.Missing?.ToList() ?? new List<string>(),
            Label = payload.Label is { } label ? ToBarcodeResult(label, payload.LabelLocation) : null,
        };
    }

    // The text, type, extras, binary data and location of a result (no images): what a scan layout's label carries.
    private static BarcodeResult ToBarcodeResult(BKDecoderResult result, IEnumerable<NSValue>? points)
    {
        var location = new BarcodeLocation { LocationName = string.Empty };
        foreach (var point in points ?? Enumerable.Empty<NSValue>())
        {
            var cgPoint = point.CGPointValue;
            location.Points.Add(new BarcodePoint((float)cgPoint.X, (float)cgPoint.Y));
        }

        string binaryDataAsBase64 = result.BinaryData is { } binaryData
            ? Convert.ToBase64String(binaryData.ToArray())
            : string.Empty;

        return new BarcodeResult(result.TextualData ?? string.Empty, result.BarcodeTypeName ?? string.Empty,
            ToExtraDictionary(result.Extra), string.Empty, new List<ImageData>(), location, binaryDataAsBase64,
            string.Empty, result.IsMatched);
    }

    private static Dictionary<string, object> ToExtraDictionary(NSDictionary? extra)
    {
        var dictionary = new Dictionary<string, object>();
        if (extra == null)
            return dictionary;

        foreach (var key in extra.Keys)
        {
            if (key is NSString nsKey && extra.ObjectForKey(nsKey) is { } value)
                dictionary[nsKey.ToString()] = value.ToString() ?? string.Empty;
        }
        return dictionary;
    }
}
#endif