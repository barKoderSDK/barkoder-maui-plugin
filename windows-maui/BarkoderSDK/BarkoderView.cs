using Barkoder.Windows.Camera;
using Barkoder.Windows.Config;
using Barkoder.Windows.Decoder;
using Barkoder.Windows.Models;
using Barkoder.Windows.Tracking;
using Barkoder.Windows.UI;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
#if WINDOWS
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Core;
using Windows.Media.Playback;
#endif

namespace Barkoder.Windows
{
    /// <summary>
    /// Main entry point for the Barkoder barcode scanner.
    /// Manages the camera, decoder, and scanning lifecycle.
    /// Analogous to BarkoderView on Android and iOS.
    /// </summary>
    public class BarkoderView : IDisposable
    {
        private readonly CameraManager _cameraManager;
        private readonly BarcodeDecoder _decoder;
        private readonly SynchronizationContext? _syncContext;

        private BarkoderConfig? _config;
        private BarkoderResultCallback? _resultCallback;
        private BarkoderPerformanceCallback? _performanceCallback;
        private CameraCallback? _cameraCallback;

        private BarkoderState _state = BarkoderState.Idle;
        private bool _isDisposed;
        private CancellationTokenSource? _scanCts;

        // Duplicate filtering
        private readonly Dictionary<string, DateTime> _recentScans = new();

        // Beep sound
        private static string? _beepFilePath;

        // Latest barcode locations for overlay drawing
        private BarcodeLocation[]? _lastLocations;
        private DateTime _lastLocationTime = DateTime.MinValue;

        // AR mode manager without tracking (boxes keyed by barcode text): only when bktrack.dll can't be loaded
        private BarkoderARManager? _arManager;

        // AR with tracking (bktrack, as Android and iOS): the manager, made on the first AR frame; whether the tracker
        // couldn't be made (no bktrack.dll: the manager above takes over)
        private BarkoderARTrackingManager? _arTracking;
        private readonly object _arTrackingLock = new();
        private bool _arTrackingUnavailable;
        private readonly ARHost _arHost;

        /// <summary>For tests: off, AR uses the boxes keyed by barcode text (as without bktrack.dll).</summary>
        internal static bool ARTrackingEnabled = true;

        /// <summary>A camera frame as it reached the view (camera thread), with its timestamp.</summary>
        private sealed class PreviewFrame
        {
            public readonly byte[] Data;
            public readonly int Width, Height;
            public readonly long TimestampNs;

            public PreviewFrame(byte[] data, int width, int height, long timestampNs)
            {
                Data = data;
                Width = width;
                Height = height;
                TimestampNs = timestampNs;
            }
        }

        // The newest camera frame (the one the preview draws next), and the frozen one's timestamp
        private volatile PreviewFrame? _lastPreviewFrame;

        // The camera frame the last results that went to the app were read from (LastResultRawImage)
        private volatile PreviewFrame? _lastResultFrame;

        // The size of the view the preview fills (UniformToFill: the frame cropped to it), DIPs; 0: not known
        private double _viewportWidth, _viewportHeight;

        // The session ends (close on result, result limit): frames stop being processed at once, StopScanning runs
        // once; whether it emits the deferred AR results (not when the limit emitted them already)
        private volatile bool _stopRequested;
        private int _stopping;
        private volatile bool _skipDeferredEmit;
        // A stop under way (the camera closing takes a while): a start right after it waits for it, else it would
        // find the session still scanning, return, and the stop would then end the new session
        private Task _stopInProgress = Task.CompletedTask;

        /// <summary>The smallest AR tap target, view DIPs (iOS: 44 pt).</summary>
        private const double MinTapTargetDips = 44;

        // Result confirmation (BarkoderConfig.ResultConfirmation*): state of one scanning session
        private readonly ResultConfirmation _confirmation = new();

        // Gray boxes of the frame candidates (BarkoderConfig.FrameCandidatesEnabled)
        private readonly FrameCandidateBoxes _candidateBoxes = new();

        /// <summary>Line width of the frame candidates' boxes, frame pixels (Android: 8 dp, twice the location line).</summary>
        private const int FrameCandidateLineWidth = 8;

        // Scan layouts in AR mode (as Android's BarkoderView with a scan layout and AR): the label collected over the
        // frames, handed over on Accept. Read on the frame thread and the UI thread, under _layoutLock.
        private readonly ScanLayoutCollector _layoutCollector = new();
        private readonly object _layoutLock = new();
        private ScanLayoutState _scanLayoutState = ScanLayoutState.Empty;
        private bool _scanLayoutActive;
        // The layout the collector collects for: another one starts it over
        private string _scanLayoutCollected = string.Empty;
        // The decoder forgets its labels (Reset, Accept) before the next frame, on the frame thread, as on Android
        private volatile bool _scanLayoutResetPending;
        // When the label was last in view (Environment.TickCount64; 0: not since it was reset): its boxes show till
        // shortly after
        private long _scanLayoutSeenMs;

        /// <summary>The label's boxes are drawn this long after it was last in view.</summary>
        private const long ScanLayoutBoxesShownMs = 300;

        // The colors of Android's scan layout (BGRA): a field read green, waiting for confirmation orange, missing red
        private static readonly (byte B, byte G, byte R, byte A) ScanLayoutReadColor = (88, 209, 48, 255);
        private static readonly (byte B, byte G, byte R, byte A) ScanLayoutUnconfirmedColor = (10, 159, 255, 255);
        private static readonly (byte B, byte G, byte R, byte A) ScanLayoutMissingColor = (58, 69, 255, 255);

        // Camera exposure (ROIExposureMetering, SetExposureCompensationSequence), given to the camera when it opens
        private int _roiExposureMeteringPercent;
        private float[]? _exposureCompensationSequence;

        // Freeze state for AR double-tap
        private bool _isFrozen;
        private byte[]? _frozenFrameData;
        private int _frozenFrameWidth;
        private int _frozenFrameHeight;

        /// <summary>
        /// Current state of the scanner.
        /// </summary>
        public BarkoderState State => _state;

        /// <summary>
        /// Whether the AR scanning is currently frozen (double-tap freeze).
        /// </summary>
        public bool IsFrozen => _isFrozen;

        /// <summary>
        /// The frozen frame data, dimensions. Null when not frozen.
        /// </summary>
        public (byte[] Data, int Width, int Height)? FrozenFrame =>
            _isFrozen && _frozenFrameData != null
                ? (_frozenFrameData, _frozenFrameWidth, _frozenFrameHeight)
                : null;

        /// <summary>
        /// The active configuration. Must be set before scanning.
        /// Initializes the native decoder on first set or when the license key changes.
        /// </summary>
        public BarkoderConfig? Config
        {
            get => _config;
            set
            {
                _config = value;
                if (value != null)
                {
                    // Initialize or re-initialize native decoder if needed
                    if (!_decoder.IsInitialized)
                    {
                        _decoder.Initialize(value.LicenseKey);
                    }
                    _decoder.ApplyConfig(value.DecoderConfig, value);
                    if (_arTracking != null)
                        _arTracking.Config = value;

                    // The region of interest may have changed
                    if (_roiExposureMeteringPercent > 0)
                        ApplyRoiExposureMetering();

                    // Another scan layout, or none collected any more (AR off): the label collected so far is gone
                    var scanLayout = value.DecoderConfig.ScanLayout ?? string.Empty;
                    lock (_layoutLock)
                    {
                        if (scanLayout != _scanLayoutCollected || !IsScanLayoutCollecting(value))
                        {
                            _layoutCollector.Reset();
                            _scanLayoutCollected = scanLayout;
                        }
                    }
                }
                RefreshScanLayoutState();
            }
        }

        /// <summary>
        /// Auto exposure from the region of interest: the camera meters exposure only on a rectangle in the middle of
        /// the region of interest, ROIExposureMetering percent of its width and height (100: the whole region);
        /// 0 (default): off, the camera's own metering. Values outside 0-100 are clamped. Cameras whose driver has no
        /// exposure regions of interest keep their own metering.
        /// </summary>
        public int ROIExposureMetering
        {
            get => _roiExposureMeteringPercent;
            set
            {
                var percent = Math.Clamp(value, 0, 100);
                if (percent == _roiExposureMeteringPercent)
                    return;
                _roiExposureMeteringPercent = percent;
                ApplyRoiExposureMetering();
            }
        }

        /// <summary>
        /// Cycle the camera's exposure compensation through these values, in EV, one per second; null or empty
        /// stops the cycle. Cameras without exposure compensation ignore it.
        /// </summary>
        public void SetExposureCompensationSequence(float[]? exposureValuesEV)
        {
            _exposureCompensationSequence = exposureValuesEV is { Length: > 0 } ? (float[])exposureValuesEV.Clone() : null;
#if WINDOWS
            (_cameraManager.Provider as MediaCaptureCameraProvider)?.SetExposureCompensationSequence(_exposureCompensationSequence);
#endif
        }

        private void ApplyRoiExposureMetering()
        {
#if WINDOWS
            if (_cameraManager.Provider is not MediaCaptureCameraProvider provider)
                return;

            var region = _config != null
                ? RoiMeteringFrameRect(FrameRegionOfInterest(LastFrameWidth, LastFrameHeight), _roiExposureMeteringPercent)
                : null;
            _ = provider.SetExposureRegionAsync(region);
#endif
        }

        /// <summary>
        /// The metering rectangle, as fractions of the frame: centred on the region of interest (percentages), its
        /// size sizePercent % of the region's; null when off.
        /// </summary>
        internal static (float Left, float Top, float Width, float Height)? RoiMeteringFrameRect(
            (float Left, float Top, float Width, float Height) roiPercent, int sizePercent)
        {
            if (sizePercent <= 0)
                return null;
            float left = Math.Clamp(roiPercent.Left / 100f, 0f, 1f);
            float top = Math.Clamp(roiPercent.Top / 100f, 0f, 1f);
            float right = Math.Clamp((roiPercent.Left + roiPercent.Width) / 100f, 0f, 1f);
            float bottom = Math.Clamp((roiPercent.Top + roiPercent.Height) / 100f, 0f, 1f);
            if (!(right > left && bottom > top))
                return null;
            float scale = Math.Min(sizePercent, 100) / 100f;
            float width = (right - left) * scale;
            float height = (bottom - top) * scale;
            float centerX = (left + right) / 2f;
            float centerY = (top + bottom) / 2f;
            return (centerX - width / 2f, centerY - height / 2f, width, height);
        }

        private void ApplyCameraExposureSettings()
        {
            if (_roiExposureMeteringPercent > 0)
                ApplyRoiExposureMetering();
            if (_exposureCompensationSequence != null)
                SetExposureCompensationSequence(_exposureCompensationSequence);
        }

        /// <summary>
        /// Provides access to the underlying camera provider for UI binding.
        /// </summary>
        public ICameraProvider? CameraProvider => _cameraManager.Provider;

        /// <summary>
        /// Width of the last camera frame received. Useful for interpreting raw result images.
        /// </summary>
        public int LastFrameWidth { get; private set; }

        /// <summary>
        /// Height of the last camera frame received. Useful for interpreting raw result images.
        /// </summary>
        public int LastFrameHeight { get; private set; }

        /// <summary>
        /// Stores the last camera frame data for AR image/thumbnail generation.
        /// </summary>
        private byte[]? _lastFrameData;

        /// <summary>
        /// The camera frame the last results that went to the result callback were read from, as the camera gave it
        /// (Android BarkoderView.getLastResultRawImage): BGRA8, a copy; null before the first result.
        /// </summary>
        public (byte[] Data, int Width, int Height)? LastResultRawImage => CopyFrame(_lastResultFrame);

        /// <summary>
        /// The camera's newest frame, as the camera gave it (Android BarkoderView.getCurrentFrameRawImage): BGRA8, a copy;
        /// null when the camera has given none yet.
        /// </summary>
        public (byte[] Data, int Width, int Height)? CurrentFrameRawImage => CopyFrame(_lastPreviewFrame);

        private static (byte[] Data, int Width, int Height)? CopyFrame(PreviewFrame? frame) =>
            frame == null || frame.Width <= 0 || frame.Height <= 0 ? null
                : ((byte[])frame.Data.Clone(), frame.Width, frame.Height);

        /// <summary>Remember the frame results that go to the app were read from (LastResultRawImage).</summary>
        private void RememberResultFrame(byte[]? frame, int width, int height)
        {
            if (frame != null && width > 0 && height > 0 && frame.Length >= width * height * 4)
                _lastResultFrame = new PreviewFrame(frame, width, height, 0);
        }

        /// <summary>
        /// Read the barcodes in an image (BGRA8) and give them back, leaving out the areas in
        /// <paramref name="skipLocations"/>: codes those areas cover are not read (Android Barkoder.DecodeImage with
        /// BKImage.skipLocations). A result's Location can be given back as an area, to read the image again for what is
        /// left. Runs on a copy of this view's decoder settings and of the custom options the app set, over the whole
        /// image with up to 200 results and DecoderConfig.FrameRotation, so the camera's scanning and region of interest
        /// are not touched. Images whose long side is over 3000 pixels are read scaled down, as ScanImage; the areas go
        /// in and the results come out in the image's own pixels. No results for an image that can't be read.
        /// </summary>
        public Task<BarcodeResult[]> DecodeImageAsync(byte[] bgra8Data, int width, int height,
            IEnumerable<BarcodeLocation>? skipLocations = null)
        {
            if (bgra8Data == null) throw new ArgumentNullException(nameof(bgra8Data));
            var config = _config ?? throw new InvalidOperationException("Config must be set before DecodeImageAsync.");

            // Copied on the caller's thread: the caller may change the list while the image is read
            var skips = new List<float[]>();
            foreach (var location in skipLocations ?? Enumerable.Empty<BarcodeLocation>())
            {
                if (location?.TopLeft == null || location.TopRight == null || location.BottomRight == null || location.BottomLeft == null)
                    continue;
                skips.Add(new[]
                {
                    location.TopLeft.X, location.TopLeft.Y, location.TopRight.X, location.TopRight.Y,
                    location.BottomRight.X, location.BottomRight.Y, location.BottomLeft.X, location.BottomLeft.Y
                });
            }
            var customOptions = _decoder.AppCustomOptions;

            return Task.Run(() => DecodeImageCore(bgra8Data, width, height, config, customOptions, skips));
        }

        private static BarcodeResult[] DecodeImageCore(byte[] bgra8Data, int width, int height, BarkoderConfig config,
            ((string Option, int Value)[] Ints, (string Option, string Value)[] Strings) customOptions, List<float[]> skips)
        {
            if (width <= 0 || height <= 0 || bgra8Data.Length < width * height * 4)
                return Array.Empty<BarcodeResult>();
            try
            {
                // As ScanImage: the long side at most 3000 pixels
                byte[] pixels = bgra8Data;
                int w = width, h = height;
                int largerDimension = Math.Max(w, h);
                if (largerDimension > 3000)
                {
                    int scaleFactor = largerDimension > 7000 ? 4 : (int)(largerDimension / 3000.0) + 1;
                    w = width / scaleFactor;
                    h = height / scaleFactor;
                    pixels = ScaleBgra8(bgra8Data, width, height, w, h);
                }
                float scaleX = (float)w / width, scaleY = (float)h / height;

                using var nativeConfig = BarcodeDecoder.CreateImageConfig(config, customOptions);
                if (nativeConfig == null)
                    return Array.Empty<BarcodeResult>();
                // A scan layout (set by CreateImageConfig) reads its labels from this image alone, as on Android
                if (!string.IsNullOrEmpty(config.DecoderConfig.ScanLayout))
                    nativeConfig.SetCustomOption("layout_single_image", 1);

                List<BarkoderNET.BaseResult>? nativeResults;
                if (skips.Count > 0)
                {
                    var nativeSkips = skips.Select(q => new BarkoderNET.BKLocation(
                        new BarkoderNET.BKPoint(q[0] * scaleX, q[1] * scaleY, 1, true),
                        new BarkoderNET.BKPoint(q[2] * scaleX, q[3] * scaleY, 1, true),
                        new BarkoderNET.BKPoint(q[4] * scaleX, q[5] * scaleY, 1, true),
                        new BarkoderNET.BKPoint(q[6] * scaleX, q[7] * scaleY, 1, true))).ToList();
                    nativeResults = BarkoderNET.Barkoder.DecodeImageMemory(nativeConfig, pixels, w, h,
                        BarkoderNET.BKColorFormat.BGRA, nativeSkips);
                }
                else
                {
                    nativeResults = BarkoderNET.Barkoder.DecodeImageMemory(nativeConfig, pixels, w, h,
                        BarkoderNET.BKColorFormat.BGRA);
                }
                if (nativeResults == null || nativeResults.Count == 0)
                    return Array.Empty<BarcodeResult>();

                // As the camera's results: the native results are not freed by their finalizer
                foreach (var nr in nativeResults)
                    GC.SuppressFinalize(nr);

                var results = new List<BarcodeResult>();
                foreach (var result in nativeResults.Select(BarcodeDecoder.MapFromNativeResult))
                {
                    // As Android's image scan: no nameless results and no "location only" ones
                    if (string.IsNullOrEmpty(result.BarcodeTypeName) ||
                        (result.Extra != null && result.Extra.TryGetValue("location_only", out var locationOnly) && locationOnly == "1"))
                        continue;
                    if (w != width || h != height)
                        ScaleResultPoints(result, 1f / scaleX, 1f / scaleY);
                    results.Add(result);
                }
                return results.ToArray();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Barkoder] DecodeImageAsync error: {ex.Message}");
                return Array.Empty<BarcodeResult>();
            }
        }

        /// <summary>A result's points (location, centre, MRZ zones) from the scaled image's pixels to the image's.</summary>
        private static void ScaleResultPoints(BarcodeResult result, float sx, float sy)
        {
            static void Scale(Models.PointF? p, float sx, float sy)
            {
                if (p == null) return;
                p.X *= sx;
                p.Y *= sy;
            }
            static void ScaleLocation(BarcodeLocation? l, float sx, float sy)
            {
                if (l == null) return;
                Scale(l.TopLeft, sx, sy);
                Scale(l.TopRight, sx, sy);
                Scale(l.BottomRight, sx, sy);
                Scale(l.BottomLeft, sx, sy);
            }
            ScaleLocation(result.Location, sx, sy);
            Scale(result.LocationCenter, sx, sy);
            foreach (var p in result.PolygonLocation ?? Enumerable.Empty<Models.PointF>())
                Scale(p, sx, sy);
            if (result.MrzLocations != null)
            {
                foreach (var (_, location) in result.MrzLocations)
                    ScaleLocation(location, sx, sy);
            }
        }

        public BarkoderView()
        {
            _cameraManager = new CameraManager();
            _decoder = new BarcodeDecoder();
            _syncContext = SynchronizationContext.Current;
            _arHost = new ARHost(this);
        }

        /// <summary>
        /// Set the camera provider. Must be called before StartScanning or StartCameraAsync.
        /// Different UI frameworks (WinUI, WPF, etc.) provide their own implementation.
        /// </summary>
        public void SetCameraProvider(ICameraProvider cameraProvider)
        {
            _cameraManager.SetProvider(cameraProvider);
        }

        /// <summary>
        /// Start the camera preview without decoding.
        /// </summary>
        public async Task StartCameraAsync()
        {
            EnsureNotDisposed();
            EnsureConfigSet();
            await _stopInProgress;

            try
            {
                await _cameraManager.InitializeAsync(_config!);
                ApplyCameraExposureSettings();
                _state = BarkoderState.CameraReady;
                _cameraCallback?.Invoke(CameraEvent.Opened);
            }
            catch (Exception)
            {
                _state = BarkoderState.Error;
                _cameraCallback?.Invoke(CameraEvent.Error);
                throw;
            }
        }

        /// <summary>
        /// Start scanning for barcodes. The camera will be initialized if not already running.
        /// Results are delivered via the callback.
        /// </summary>
        /// <param name="resultCallback">Callback invoked when barcodes are decoded.</param>
        public async Task StartScanning(BarkoderResultCallback resultCallback)
        {
            EnsureNotDisposed();
            EnsureConfigSet();

            if (resultCallback == null)
                throw new ArgumentNullException(nameof(resultCallback));

            await _stopInProgress;
            if (_state == BarkoderState.Scanning)
                return; // Already scanning

            _resultCallback = resultCallback;
            _scanCts = new CancellationTokenSource();
            lock (_recentScans) _recentScans.Clear();
            _confirmation.Reset();
            _stopRequested = false;
            _skipDeferredEmit = false;
            Interlocked.Exchange(ref _stopping, 0);
            _arTracking?.SetPaused(false);

            // Initialize camera if needed
            if (!_cameraManager.IsInitialized)
            {
                try
                {
                    await _cameraManager.InitializeAsync(_config!);
                    ApplyCameraExposureSettings();
                    _cameraCallback?.Invoke(CameraEvent.Opened);
                }
                catch (Exception)
                {
                    _state = BarkoderState.Error;
                    _cameraCallback?.Invoke(CameraEvent.Error);
                    throw;
                }
            }

            // A new session collects its scan layout's labels from the start (the decoder's too)
            lock (_layoutLock) _layoutCollector.Reset();
            Interlocked.Exchange(ref _scanLayoutSeenMs, 0);
            RequestScanLayoutDecoderReset();

            _state = BarkoderState.Scanning;
            RefreshScanLayoutState();

            // Start frame processing
            await _cameraManager.StartFrameReaderAsync(OnFrameArrived, OnCameraFrame);
        }

        /// <summary>
        /// Stop scanning and release camera resources.
        /// </summary>
        public async Task StopScanning()
        {
            if (_state == BarkoderState.Stopped || _state == BarkoderState.Idle)
                return;
            // Once (the app and the session's own end may both stop it)
            if (Interlocked.Exchange(ref _stopping, 1) == 1)
                return;

            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _stopInProgress = stopped.Task;
            try
            {
                _scanCts?.Cancel();
                _stopRequested = true;

                // Emit deferred AR results before clearing (not when the result limit has just emitted them)
                if (!_skipDeferredEmit && _resultCallback != null && _config != null &&
                    _config.IsARScanningModeEnabled && _config.ARConfig.EmitResultsAtSessionEndOnly)
                {
                    if (_arTracking != null)
                        _arTracking.EmitDeferredResults();
                    else if (_arManager != null)
                        EmitARSelectedResults(null, LastFrameWidth, LastFrameHeight);
                }

                await _cameraManager.StopFrameReaderAsync();
                await _cameraManager.CleanupAsync();

                _resultCallback = null;
                _state = BarkoderState.Stopped;
                lock (_layoutLock) _layoutCollector.Reset();
                Interlocked.Exchange(ref _scanLayoutSeenMs, 0);
                RefreshScanLayoutState();
                _arManager?.Clear();
                _arTracking?.Clear();
                _arTracking?.Unfreeze();
                ClearFrameCandidates();
                _isFrozen = false;
                _frozenFrameData = null;
                _cameraCallback?.Invoke(CameraEvent.Closed);
            }
            finally
            {
                stopped.TrySetResult();
            }
        }

        /// <summary>
        /// Pause scanning (keeps camera alive but stops decoding).
        /// </summary>
        public async Task PauseScanning()
        {
            if (_state != BarkoderState.Scanning) return;

            _arTracking?.SetPaused(true);
            await _cameraManager.StopFrameReaderAsync();
            _state = BarkoderState.Paused;
            _confirmation.Reset();
            ClearFrameCandidates();
            // Paused, nothing is collected: the label stays for when scanning resumes
            RefreshScanLayoutState();
        }

        /// <summary>
        /// Resume scanning after a pause.
        /// </summary>
        public async Task ResumeScanning()
        {
            if (_state != BarkoderState.Paused) return;
            if (_resultCallback == null) return;

            // The camera stopped meanwhile: tracked boxes show again once their codes are decoded
            _arTracking?.Unpause();
            _state = BarkoderState.Scanning;
            RefreshScanLayoutState();
            await _cameraManager.StartFrameReaderAsync(OnFrameArrived, OnCameraFrame);
        }

        /// <summary>
        /// Scan an image for barcodes. Static method that does not require a BarkoderView instance or camera.
        /// Matches the scanImage API from Android/iOS SDKs.
        /// Scales down large images, decodes on a background thread, and delivers results via callback on the UI thread.
        /// </summary>
        public static async Task ScanImage(byte[] bgra8Data, int width, int height, BarkoderConfig config, BarkoderResultCallback resultCallback)
        {
            if (bgra8Data == null) throw new ArgumentNullException(nameof(bgra8Data));
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (resultCallback == null) throw new ArgumentNullException(nameof(resultCallback));

            var syncContext = SynchronizationContext.Current;

            await Task.Run(() =>
            {
                try
                {
                    // Scale down if needed (max 3000px on larger dimension) — matches Android/iOS
                    byte[] pixels = bgra8Data;
                    int w = width, h = height;
                    int largerDimension = Math.Max(w, h);

                    if (largerDimension > 3000)
                    {
                        int scaleFactor = largerDimension > 7000 ? 4 : (int)(largerDimension / 3000.0) + 1;
                        int newW = w / scaleFactor;
                        int newH = h / scaleFactor;
                        pixels = ScaleBgra8(bgra8Data, w, h, newW, newH);
                        w = newW;
                        h = newH;
                    }

                    // Initialize native decoder
                    var initResult = BarkoderNET.Config.InitializeWithLicenseKey(config.LicenseKey);
                    if (initResult.Configuration == null)
                    {
                        DeliverScanImageCallback(syncContext, resultCallback, Array.Empty<BarcodeResult>(), null, null);
                        return;
                    }

                    using var nativeConfig = initResult.Configuration;

                    // Map and enable decoders from config
                    var enabledDecoders = config.DecoderConfig.GetEnabledDecoders();
                    var nativeDecoders = new List<BarkoderNET.DecoderType>();
                    foreach (var dt in enabledDecoders)
                    {
                        var native = BarcodeDecoder.MapToNativeDecoderType(dt);
                        if (native != null)
                            nativeDecoders.Add(native.Value);
                    }
                    nativeConfig.SetEnabledDecoders(nativeDecoders);

                    // Apply config settings
                    nativeConfig.Formatting = BarcodeDecoder.MapFormatting(config.DecoderConfig.Formatting);
                    if (!string.IsNullOrEmpty(config.DecoderConfig.EncodingCharacterSet))
                        nativeConfig.EncodingCharacterSet = config.DecoderConfig.EncodingCharacterSet;
                    nativeConfig.EnableMisshaped1D = config.DecoderConfig.EnableMisshaped1D ? 1 : 0;
                    nativeConfig.UpcEanDeblur = config.DecoderConfig.UpcEanDeblur ? 1 : 0;
                    nativeConfig.EnableComposite = config.DecoderConfig.CompositeCodesEnabled ? 1 : 0;
                    nativeConfig.EnableVINRestrictions = config.DecoderConfig.EnableVINRestrictions ? 1 : 0;
                    BarcodeDecoder.ApplyPerDecoderConfigs(nativeConfig, config.DecoderConfig);

                    // Scan image overrides — matches Android/iOS behavior
                    nativeConfig.DecodingSpeed = BarkoderNET.DecodingSpeed.Rigorous;
                    nativeConfig.RegionOfInterest = new BarkoderNET.Rect { Left = 0, Top = 0, Width = 100, Height = 100 };
                    nativeConfig.MaximumResultsCount = 200;
                    nativeConfig.SetCustomOption("enable_ocr_functionality", 1);
                    // The image's rotation (Pharmacode is read left to right as it shows upright)
                    nativeConfig.FrameRotation = config.DecoderConfig.FrameRotation;
                    // A scan layout reads its labels from this image alone (no collecting over frames)
                    if (!string.IsNullOrEmpty(config.DecoderConfig.ScanLayout))
                    {
                        BarcodeDecoder.ApplyScanLayout(nativeConfig, config.DecoderConfig.ScanLayout);
                        nativeConfig.SetCustomOption("layout_single_image", 1);
                    }

                    // Global options (only those whose value changed: one the app set itself stays)
                    BarcodeDecoder.SetGlobalOptionIfChanged(nativeConfig, BarkoderNET.BKGlobalOption.SetMaximumThreads, config.ThreadsLimit);
                    BarcodeDecoder.SetGlobalOptionIfChanged(nativeConfig, BarkoderNET.BKGlobalOption.MulticodeCachingEnabled, config.MulticodeCachingEnabled ? 1 : 0);
                    BarcodeDecoder.SetGlobalOptionIfChanged(nativeConfig, BarkoderNET.BKGlobalOption.MulticodeCachingDuration, config.MulticodeCachingDuration);

                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage: {w}x{h}, {nativeDecoders.Count} decoders enabled");
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage decoders: {string.Join(", ", nativeDecoders)}");
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage speed={nativeConfig.DecodingSpeed}, OCR custom option set, ROI=0,0,100,100");

                    var nativeResults = BarkoderNET.Barkoder.DecodeImageMemory(
                        nativeConfig, pixels, w, h, BarkoderNET.BKColorFormat.BGRA);

                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage results: {nativeResults?.Count ?? 0}");

                    if (nativeResults == null || nativeResults.Count == 0)
                    {
                        DeliverScanImageCallback(syncContext, resultCallback, Array.Empty<BarcodeResult>(), null, null);
                        return;
                    }

                    // Suppress GC finalizer to prevent native crash
                    foreach (var nr in nativeResults)
                        GC.SuppressFinalize(nr);

                    // Map native results to SDK results
                    var results = nativeResults.Select(BarcodeDecoder.MapFromNativeResult).ToArray();

                    // Build result image with location overlays
                    byte[]? resultImageData = null;
                    if (config.ImageResultEnabled)
                    {
                        resultImageData = new byte[pixels.Length];
                        Buffer.BlockCopy(pixels, 0, resultImageData, 0, pixels.Length);
                        if (config.LocationInImageResultEnabled)
                            DrawLocationsOnFrame(resultImageData, w, h, results, config);
                    }

                    // Build thumbnails
                    byte[][]? rawThumbnails = null;
                    if (config.BarcodeThumbnailOnResult)
                        rawThumbnails = CropThumbnails(results, pixels, w, h);

                    // Extract MRZ sub-images
                    var mrzImages = ExtractMrzImages(results, pixels, w, h);

                    // Play beep
                    if (config.BeepOnSuccessEnabled)
                        PlayBeepSound();

                    // Deliver results with ImageSource conversion on UI thread
                    DeliverScanImageResults(syncContext, resultCallback, results, rawThumbnails, resultImageData, w, h, mrzImages);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanImage error: {ex.Message}");
                    DeliverScanImageCallback(syncContext, resultCallback, Array.Empty<BarcodeResult>(), null, null);
                }
            });
        }

        // ---- Camera Controls ----

        /// <summary>
        /// Switch between front and back camera.
        /// </summary>
        public async Task SetCamera(BarkoderCameraPosition position)
        {
            EnsureNotDisposed();
            if (_config != null)
                _config.CameraPosition = position;
            // As on Android, another camera starts without the exposure compensation cycle
            _exposureCompensationSequence = null;
            await _cameraManager.SetCameraAsync(position);
            if (_roiExposureMeteringPercent > 0)
                ApplyRoiExposureMetering();
        }

        /// <summary>
        /// Set the camera zoom factor.
        /// </summary>
        public void SetZoomFactor(float zoomFactor)
        {
            _cameraManager.SetZoomFactor(zoomFactor);
        }

        /// <summary>
        /// Get the maximum zoom factor supported by the current camera.
        /// </summary>
        public void GetMaxZoomFactor(MaxZoomAvailableCallback callback)
        {
            callback?.Invoke(_cameraManager.GetMaxZoomFactor());
        }

        /// <summary>
        /// The current camera zoom factor (1 for a camera that does not zoom).
        /// </summary>
        public float GetCurrentZoomFactor() => _cameraManager.GetZoomFactor();

        /// <summary>
        /// Check if flash/torch is available on the current camera.
        /// </summary>
        public void IsFlashAvailable(FlashAvailableCallback callback)
        {
            callback?.Invoke(_cameraManager.IsFlashAvailable());
        }

        /// <summary>
        /// Enable or disable the camera flash/torch.
        /// </summary>
        public void SetFlashEnabled(bool enabled)
        {
            _cameraManager.SetFlashEnabled(enabled);
        }

        /// <summary>
        /// Capture the current camera frame as a PNG byte array.
        /// </summary>
        public async Task<byte[]?> CaptureImageAsync()
        {
            EnsureNotDisposed();
            return await _cameraManager.CaptureFrameAsync();
        }

        // ---- Callbacks ----

        /// <summary>
        /// Set a callback for performance metrics (FPS/DPS).
        /// </summary>
        public void SetPerformanceCallback(BarkoderPerformanceCallback? callback)
        {
            _performanceCallback = callback;
        }

        /// <summary>
        /// Set a callback for raw preview frames.
        /// </summary>
        public void SetPreviewFramesCallback(BarkoderPreviewFramesCallback? callback)
        {
            _cameraManager.SetPreviewFramesCallback(callback);
        }

        /// <summary>
        /// Set a callback for camera lifecycle events.
        /// </summary>
        public void SetCameraCallback(CameraCallback? callback)
        {
            _cameraCallback = callback;
        }

        // ---- Cleanup ----

        /// <summary>
        /// Get the native BarkoderNET library version.
        /// </summary>
        public static string GetLibVersion() => BarcodeDecoder.GetLibVersion();

        /// <summary>
        /// Check if the native decoder is currently busy processing a frame.
        /// </summary>
        public static bool IsDecoderBusy() => BarcodeDecoder.IsDecoderBusy();

        /// <summary>
        /// Check if a string is VIN compliant.
        /// </summary>
        public static bool IsStringVINCompliant(string vinString, int checkLevel = 1)
            => BarcodeDecoder.IsStringVINCompliant(vinString, checkLevel);

        /// <summary>
        /// Get the device ID from the native decoder (for licensing).
        /// </summary>
        public string? GetDeviceId() => _decoder.GetDeviceId();

        /// <summary>
        /// Get license info string.
        /// </summary>
        public string? GetLicenseInfo() => _decoder.GetLicenseInfo();

        /// <summary>
        /// Get license error message if any.
        /// </summary>
        public string? GetLicenseErrorMessage() => _decoder.GetLicenseErrorMessage();

        /// <summary>
        /// Set a custom native decoder option by name.
        /// </summary>
        public int SetCustomOption(string option, int value) => _decoder.SetAppCustomOption(option, value);

        /// <summary>
        /// Get a custom native decoder option by name.
        /// </summary>
        public int GetCustomOption(string option) => _decoder.GetCustomOption(option);

        /// <summary>
        /// Set a custom native decoder option that takes a string value.
        /// </summary>
        public int SetCustomOptionString(string option, string value) => _decoder.SetAppCustomOptionString(option, value);

        /// <summary>
        /// Get the string value of a custom native decoder option.
        /// </summary>
        public string GetCustomOptionString(string option) => _decoder.GetCustomOptionString(option);

        /// <summary>
        /// The frame candidates of the newest decoded frame: the codes the decoder's locator sees but nothing read (ids,
        /// corners in frame pixels, state 0 seen / 1 stable / 2 boosted, likeliest symbology class). Empty unless
        /// BarkoderConfig.FrameCandidatesEnabled is on (auto boost computes them too). Never null.
        /// </summary>
        public FrameCandidate[] GetFrameCandidates() => _decoder.GetFrameCandidates();

        // ---- Scan layouts (DecoderConfig.ScanLayout) ----

        /// <summary>
        /// Raised when the scan layout's label being collected changes: fields read, missing, whether it can be
        /// accepted or reset (as Android's ScanLayoutStateCallback, compared the same way first). Only while labels are
        /// collected (<see cref="IsScanLayoutActive"/>); <see cref="Models.ScanLayoutState.Empty"/> when that ends.
        /// Raised on the frame thread, or on the thread that called Accept, Reset or a scanning method.
        /// </summary>
        public event Action<ScanLayoutState>? ScanLayoutStateChanged;

        /// <summary>
        /// Raised when <see cref="IsScanLayoutActive"/> changes (an app's Reset / Accept buttons show only while it is
        /// true, as Android's). Same threads as ScanLayoutStateChanged.
        /// </summary>
        public event Action<bool>? ScanLayoutActiveChanged;

        /// <summary>The scan layout's state now (<see cref="Models.ScanLayoutState.Empty"/> while not collecting).</summary>
        public ScanLayoutState ScanLayoutState
        {
            get { lock (_layoutLock) return _scanLayoutState; }
        }

        /// <summary>
        /// Whether labels are collected, as on Android: scanning, in AR mode (BarkoderARConfig.ARMode, close session on
        /// result off) with DecoderConfig.ScanLayout set. The label's results then go to the app only when it is
        /// accepted (<see cref="AcceptScanLayout"/>, or BarkoderARConfig.ScanLayoutAutoAccept); outside AR mode each
        /// frame's Layout results go out as any result.
        /// </summary>
        public bool IsScanLayoutActive => IsScanLayoutCollecting(_config) && _state == BarkoderState.Scanning;

        private static bool IsScanLayoutCollecting(BarkoderConfig? config) =>
            config != null && config.IsARScanningModeEnabled && !string.IsNullOrEmpty(config.DecoderConfig.ScanLayout);

        /// <summary>
        /// Starts the scan layout over (Android BarkoderView.resetScanLayout): the label collected so far is forgotten,
        /// and the decoder forgets what its frames collected before the next frame (at once when not scanning).
        /// </summary>
        public void ResetScanLayout()
        {
            lock (_layoutLock) _layoutCollector.ClearLabel();
            Interlocked.Exchange(ref _scanLayoutSeenMs, 0);
            RequestScanLayoutDecoderReset();
            RefreshScanLayoutState();
        }

        /// <summary>
        /// Accepts the label collected (what the Accept button does, Android BarkoderView.acceptScanLayout): it goes to
        /// the result callback as one result of type Layout (with the frame it was last seen in, for the result image
        /// and thumbnail) and the next label is collected from scratch. Only while labels are collected
        /// (<see cref="IsScanLayoutActive"/>) and the label can be accepted (AcceptState Required or Complete).
        /// Returns whether a label went out.
        /// </summary>
        public bool AcceptScanLayout() => AcceptScanLayoutCore(auto: false);

        /// <summary>
        /// Tracked anchor (Android Barkoder.SetScanLayoutAnchor): where the anchor barcode of the label being collected
        /// is in the next frame decoded, for a frame that may not decode it (closer to a field, blurred, out of view):
        /// its text and its corners x0, y0 .. x3, y3 in that frame's pixels, in the order of the anchor's location.
        /// Used by the next frame only; an empty text clears it.
        /// </summary>
        public void SetScanLayoutAnchor(string? anchorText, float[]? corners) =>
            _decoder.SetScanLayoutAnchor(anchorText, corners);

        /// <summary>
        /// For tools such as a layout editor (Android Barkoder.AnalyzeScanLayout): reads a BGRA8 image
        /// <paramref name="frames"/> times (1 to 10, the frames of one label for layouts that collect their fields) with
        /// <paramref name="scanLayout"/> and gives back what the layout pass did, as the SDK's JSON report. An empty
        /// layout reads every text line around the barcodes, to write a layout from. Runs on a copy of this view's
        /// decoder settings over the whole image, so the camera's scanning is not touched. Empty when the image can't
        /// be read.
        /// </summary>
        public Task<string> AnalyzeScanLayoutAsync(byte[] bgra8Data, int width, int height, string? scanLayout, int frames = 1)
        {
            if (bgra8Data == null) throw new ArgumentNullException(nameof(bgra8Data));
            var config = _config ?? throw new InvalidOperationException("Config must be set before AnalyzeScanLayoutAsync.");
            var customOptions = _decoder.AppCustomOptions;

            return Task.Run(() =>
            {
                if (width <= 0 || height <= 0 || bgra8Data.Length < width * height * 4)
                    return string.Empty;
                try
                {
                    return BarcodeDecoder.AnalyzeScanLayout(config, customOptions, bgra8Data, width, height, scanLayout, frames);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Barkoder] AnalyzeScanLayoutAsync error: {ex.Message}");
                    return string.Empty;
                }
            });
        }

        // The decoder forgets its labels: while scanning on the frame thread before the next frame (not in the middle
        // of one), else at once
        private void RequestScanLayoutDecoderReset()
        {
            if (_state == BarkoderState.Scanning)
            {
                _scanLayoutResetPending = true;
            }
            else
            {
                _scanLayoutResetPending = false;
                _decoder.ResetScanLayout();
            }
        }

        // One frame's results while labels are collected: the labels go to the collector, the rest is given back
        private BarcodeResult[] CollectScanLayout(BarcodeResult[] results, byte[] frameData, int width, int height,
            BarkoderConfig config)
        {
            var labels = new List<ScanLayoutLabel>();
            var others = new List<BarcodeResult>(results.Length);
            foreach (var result in results)
            {
                if (ScanLayoutLabel.FromResult(result) is { } label)
                    labels.Add(label);
                else
                    others.Add(result);
            }
            if (labels.Count == 0)
                return results;

            var now = Environment.TickCount64;
            ScanLayoutCollector.Outcome outcome;
            lock (_layoutLock)
                outcome = _layoutCollector.Update(labels, now, width, height, (frameData, width, height),
                    config.ARConfig.ScanLayoutAutoAccept);
            if (outcome.Picked && outcome.InFrame)
                Interlocked.Exchange(ref _scanLayoutSeenMs, now);

            // A layout that can't be used: its error goes to the app once (no image, no beep), as on Android
            if (outcome.Errors.Count > 0)
                DeliverResults(outcome.Errors.ToArray(), null, null, width, height);

            RefreshScanLayoutState();
            if (outcome.AutoAccept)
                AcceptScanLayoutCore(auto: true);
            return others.ToArray();
        }

        private bool AcceptScanLayoutCore(bool auto)
        {
            var config = _config;
            if (config == null || !IsScanLayoutCollecting(config) || _state != BarkoderState.Scanning || _resultCallback == null)
                return false;

            (ScanLayoutLabel Label, (byte[] Data, int Width, int Height)? Frame)? accepted;
            lock (_layoutLock)
                accepted = _layoutCollector.TryAccept(auto);
            if (accepted is not { } taken)
                return false;

            // The decoder starts the next label from scratch (ends this one's collection, as on Android)
            Interlocked.Exchange(ref _scanLayoutSeenMs, 0);
            RequestScanLayoutDecoderReset();
            DeliverScanLayoutLabel(taken.Label.Result, taken.Frame, config);
            RefreshScanLayoutState();
            return true;
        }

        // An accepted label to the app, as a result read in its frame: beep, result image and thumbnail as configured
        private void DeliverScanLayoutLabel(BarcodeResult label, (byte[] Data, int Width, int Height)? frame,
            BarkoderConfig config)
        {
            var results = new[] { label };
            byte[]? resultImage = null;
            byte[][]? thumbnails = null;
            int width = frame?.Width ?? LastFrameWidth, height = frame?.Height ?? LastFrameHeight;
            if (frame is { } f)
            {
                if (config.ImageResultEnabled)
                {
                    if (config.LocationInImageResultEnabled)
                    {
                        resultImage = (byte[])f.Data.Clone();
                        DrawLocationsOnFrame(resultImage, f.Width, f.Height, results, config);
                    }
                    else
                    {
                        resultImage = f.Data;
                    }
                }
                if (config.BarcodeThumbnailOnResult)
                    thumbnails = CropThumbnails(results, f.Data, f.Width, f.Height);
                RememberResultFrame(f.Data, f.Width, f.Height);
            }
            if (config.BeepOnSuccessEnabled)
                PlayBeepSound();
            DeliverResults(results, thumbnails, resultImage, width, height);
        }

        // The state shown now (Empty while not collecting), reported when it changed, as Android's
        private void RefreshScanLayoutState()
        {
            bool active = IsScanLayoutActive;
            ScanLayoutState state;
            bool stateChanged, activeChanged;
            lock (_layoutLock)
            {
                state = active ? _layoutCollector.Label?.ToState() ?? ScanLayoutState.Empty : ScanLayoutState.Empty;
                stateChanged = !state.SameAs(_scanLayoutState);
                if (stateChanged)
                    _scanLayoutState = state;
                activeChanged = active != _scanLayoutActive;
                _scanLayoutActive = active;
            }
            if (activeChanged)
                ScanLayoutActiveChanged?.Invoke(active);
            if (stateChanged)
                ScanLayoutStateChanged?.Invoke(state);
        }

        /// <summary>
        /// Build an OverlayData from the current config and latest decode results.
        /// Attach this to CameraPreview.Overlay before calling UpdateFrame.
        /// </summary>
        public OverlayData? BuildOverlay()
        {
            if (_config == null) return null;

            var overlay = new OverlayData();

            // Freeze state
            overlay.IsFrozen = _isFrozen;

            // ROI center mark controls center-only scan mode and should be visible on preview.
            overlay.RoiCenterMark = _config.DecoderConfig.RoiCenterMark;

            // Keep ROI geometry available even when ROI border is hidden so the center marker
            // can still be positioned correctly.
            // In percent of the frame drawn: with the view's size known (SetPreviewViewport), the region set on the view
            // mapped to the part of the frame the view shows, as the decoder reads it
            var lastFrame = _lastPreviewFrame;
            var roi = FrameRegionOfInterest(lastFrame?.Width ?? LastFrameWidth, lastFrame?.Height ?? LastFrameHeight);
            overlay.Roi = (roi.Left, roi.Top, roi.Width, roi.Height);

            overlay.LocationCornerRadius = Math.Max(0f, _config.LocationCornerRadius);

            // Frame candidates (none on a frozen image)
            if (!_isFrozen)
            {
                var boxes = _candidateBoxes.Snapshot(Environment.TickCount64);
                if (boxes.Length > 0)
                {
                    overlay.FrameCandidates = boxes
                        .Select(b => new FrameCandidateOverlayBox { Points = b.Points, Alpha = b.Alpha })
                        .ToArray();
                    overlay.FrameCandidateLineWidth = FrameCandidateLineWidth;
                }
            }

            // ROI
            if (_config.RegionOfInterestVisible)
            {
                overlay.RoiVisible = true;
                overlay.RoiLineWidth = (int)_config.RoiLineWidth;
                overlay.RoiColor = ParseArgbToBgra(_config.RoiLineColor);
                overlay.RoiDimColor = ParseArgbToBgra(_config.RoiOverlayBackgroundColor);
            }

            // AR mode overlay, with tracking: each box where the tracker has its code on this frame
            var arTracking = _arTracking;
            if (_config.IsARScanningModeEnabled && arTracking != null)
            {
                overlay.AREnabled = true;
                overlay.LocationEnabled = false;
                var arConfig = _config.ARConfig;
                // Frozen: the boxes stay as they were on the frozen frame
                if (!_isFrozen)
                    arTracking.Tick(lastFrame?.TimestampNs ?? 0);
                overlay.ARConfig = MakeAROverlayConfig(arConfig);
                overlay.AREntries = arTracking.DrawList(r => FormatARHeaderText(arConfig.HeaderTextFormat, r));
                overlay.SceneMotion = arTracking.SceneMotion;
            }
            else if (_config.IsARScanningModeEnabled && _arManager != null)
            {
                overlay.AREnabled = true;
                overlay.LocationEnabled = false; // Disable standard location when AR is active

                var arConfig = _config.ARConfig;
                // Glides, appearances and fades go on in time, not with decoded frames; time stands still on a frozen
                // image (its boxes stay as they were, to be selected)
                if (!_isFrozen)
                    _arManager.Advance(arConfig);
                var snapshot = _arManager.GetSnapshot(arConfig.DisplayOnlyMatchedResults);

                overlay.ARConfig = MakeAROverlayConfig(arConfig);

                overlay.AREntries = snapshot.Select(e => new AROverlayEntry
                {
                    Left = e.CurrentLocation.Left,
                    Top = e.CurrentLocation.Top,
                    Right = e.CurrentLocation.Right,
                    Bottom = e.CurrentLocation.Bottom,
                    P0 = e.CurrentLocation.P0,
                    P1 = e.CurrentLocation.P1,
                    P2 = e.CurrentLocation.P2,
                    P3 = e.CurrentLocation.P3,
                    HasPolygon = e.CurrentLocation.HasPolygon,
                    IsSelected = e.IsSelected,
                    Alpha = e.Alpha,
                    Zoom = e.Zoom,
                    HeaderText = e.Result != null ? FormatARHeaderText(arConfig.HeaderTextFormat, e.Result) : e.TextualData
                }).ToArray();
            }
            else
            {
                // Standard location overlay
                if (_config.LocationInPreviewEnabled)
                {
                    overlay.LocationEnabled = true;
                    overlay.LocationLineWidth = (int)_config.LocationLineWidth;
                    overlay.LocationColor = ParseArgbToBgra(_config.LocationLineColor);

                    // Show locations for 500ms after last decode
                    if (_lastLocations != null && (DateTime.UtcNow - _lastLocationTime).TotalMilliseconds < 500)
                    {
                        overlay.Locations = _lastLocations;
                    }
                }
            }

            // The scan layout's label being collected (AR mode), while it is in view
            if (BuildScanLayoutBoxes(_config) is { } layoutBoxes)
            {
                overlay.ScanLayoutBoxes = layoutBoxes;
                overlay.ScanLayoutLineWidth = Math.Max(2, (int)_config.ARConfig.SelectedLocationLineWidth);
                overlay.ScanLayoutCornerRadius = Math.Max(0f, _config.ARConfig.CornerRadius);
            }

            return overlay;
        }

        /// <summary>
        /// The outlines of the label being collected (AR mode, a scan layout set), until shortly after it was last in
        /// view: a field read green, one waiting for confirmation orange, one missing red where the layout expects it.
        /// </summary>
        private ScanLayoutOverlayBox[]? BuildScanLayoutBoxes(BarkoderConfig config)
        {
            if (!IsScanLayoutCollecting(config))
                return null;
            var seenMs = Interlocked.Read(ref _scanLayoutSeenMs);
            if (seenMs == 0 || Environment.TickCount64 - seenMs > ScanLayoutBoxesShownMs)
                return null;
            ScanLayoutLabel? label;
            lock (_layoutLock) label = _layoutCollector.Label;
            if (label == null)
                return null;

            var boxes = new List<ScanLayoutOverlayBox>();
            foreach (var field in label.Fields)
            {
                float[] c;
                (byte B, byte G, byte R, byte A) color;
                if (field.HasValue && field.Corners != null)
                {
                    c = field.Corners;
                    color = field.IsRead ? ScanLayoutReadColor : ScanLayoutUnconfirmedColor;
                }
                else if (field.Expected != null)
                {
                    c = field.Expected;
                    color = ScanLayoutMissingColor;
                }
                else
                {
                    continue;
                }
                boxes.Add(new ScanLayoutOverlayBox
                {
                    Points = new[] { new Models.PointF(c[0], c[1]), new Models.PointF(c[2], c[3]), new Models.PointF(c[4], c[5]), new Models.PointF(c[6], c[7]) },
                    Color = color
                });
            }
            return boxes.Count > 0 ? boxes.ToArray() : null;
        }

        private static AROverlayConfig MakeAROverlayConfig(BarkoderARConfig arConfig) => new()
        {
            SelectedColor = ParseArgbToBgra(arConfig.SelectedLocationColor),
            NonSelectedColor = ParseArgbToBgra(arConfig.NonSelectedLocationColor),
            SelectedLineWidth = (int)arConfig.SelectedLocationLineWidth,
            NonSelectedLineWidth = (int)arConfig.NonSelectedLocationLineWidth,
            LocationType = arConfig.LocationType,
            HeaderShowMode = arConfig.HeaderShowMode,
            HeaderHeight = arConfig.HeaderHeight,
            HeaderTextColorSelected = ParseArgbToBgra(arConfig.HeaderTextColorSelected),
            HeaderTextColorNonSelected = ParseArgbToBgra(arConfig.HeaderTextColorNonSelected),
            CornerRadius = Math.Max(0f, arConfig.CornerRadius)
        };

        private static readonly Regex HeaderPlaceholder = new(@"\[([^\]]+)\]", RegexOptions.Compiled);
        private static readonly Regex HeaderWhitespace = new(@"\s+", RegexOptions.Compiled);

        /// <summary>
        /// The AR header text from its format, e.g. "[barcode_type]: [barcode_text]" (Android BKDHeaderFormatter):
        /// [barcode_type] and [barcode_text] always; any other [key] is the result's extra of that key, and a key the
        /// result has no extra for takes its whole segment (the text around it up to the spaces) with it.
        /// </summary>
        internal static string FormatARHeaderText(string? format, BarcodeResult? result)
        {
            if (result == null || format == null) return "";
            var formatted = format
                .Replace("[barcode_type]", result.BarcodeTypeName ?? "")
                .Replace("[barcode_text]", result.TextualData ?? "");
            var extras = result.Extra ?? new Dictionary<string, string>();
            var placeholders = new HashSet<string>();
            foreach (Match m in HeaderPlaceholder.Matches(format))
            {
                var key = m.Groups[1].Value;
                if (key != "barcode_type" && key != "barcode_text") placeholders.Add(key);
            }
            foreach (var key in placeholders)
            {
                if (!extras.ContainsKey(key))
                    formatted = Regex.Replace(formatted, @"[^\s]*\s*\[" + Regex.Escape(key) + @"\][^\s]*", "").Trim();
            }
            foreach (var kv in extras)
            {
                if (kv.Key != null && kv.Value != null)
                    formatted = formatted.Replace("[" + kv.Key + "]", kv.Value);
            }
            return HeaderWhitespace.Replace(formatted, " ").Trim();
        }

        /// <summary>
        /// Toggle AR selection for a barcode at the given pixel coordinates.
        /// In streaming mode, emits updated selected results via the callback.
        /// Returns true if a barcode was found and toggled.
        /// </summary>
        public bool ARToggleSelectionAt(float x, float y)
        {
            if (_config == null || !_config.IsARScanningModeEnabled)
                return false;

            // NonInteractive and MatchFilter: manual taps are ignored.
            // MatchFilter selection is controlled only by native match state.
            if (_config.ARConfig.ARMode == BarkoderARMode.NonInteractive ||
                _config.ARConfig.ARMode == BarkoderARMode.MatchFilter)
                return false;

            // With tracking: the drawn box nearest the tap (its header, at least 44 x 44 DIPs on the screen)
            if (_arTracking != null)
                return _arTracking.HandleTap(x, y, MinTapTargetFramePixels());

            if (_arManager == null)
                return false;

            var key = _arManager.HitTest(x, y);
            if (key == null)
                return false;

            var (found, nowSelected) = _arManager.ToggleSelection(key, _config.ARConfig);
            if (!found)
                return false;

            // Play beep on selection
            if (nowSelected && _config.BeepOnSuccessEnabled)
                PlayBeepSound();

            // Streaming mode: emit updated selection
            if (!_config.ARConfig.EmitResultsAtSessionEndOnly)
            {
                EmitARSelectedResults(null, LastFrameWidth, LastFrameHeight);
            }

            // Check result limit after selection
            if (nowSelected && _config.ARConfig.ResultLimit > 0 &&
                _arManager.SelectedCount >= _config.ARConfig.ResultLimit)
            {
                if (!_config.ARConfig.ContinueScanningOnLimit)
                {
                    if (_config.ARConfig.EmitResultsAtSessionEndOnly)
                        EmitARSelectedResults(null, LastFrameWidth, LastFrameHeight);

                    RequestStop(emitDeferred: false);
                }
            }

            return true;
        }

        /// <summary>
        /// Get all selected AR results.
        /// </summary>
        public BarcodeResult[] GetARSelectedResults()
        {
            if (_arTracking != null)
                return _arTracking.GetSelectedResults();
            return _arManager?.GetSelectedResults() ?? Array.Empty<BarcodeResult>();
        }

        /// <summary>
        /// Reset the AR session (clear all cached barcodes).
        /// </summary>
        public void ResetARSession()
        {
            _arManager?.Clear();
            _arTracking?.Clear();
            lock (_recentScans) _recentScans.Clear();
        }

        /// <summary>
        /// Restart the AR session: clears its barcodes and their confirmation; scanning goes on.
        /// </summary>
        public void RestartARSession()
        {
            _arManager?.Clear();
            _arTracking?.Clear();
            _confirmation.Reset();
        }

        /// <summary>
        /// Select every barcode the AR view shows now (up to ARConfig.ResultLimit); the newly selected ones go to the
        /// result callback as a tap would send them. AR with tracking only.
        /// </summary>
        public void SelectVisibleBarcodes()
        {
            if (_config == null || !_config.IsARScanningModeEnabled || _isFrozen) return;
            _arTracking?.SelectVisibleBarcodes();
        }

        /// <summary>The AR tracker's version (bktrack BKT_VERSION); 0 when bktrack.dll is missing (AR without tracking).</summary>
        public static int ARTrackerVersion => BarkoderARTracker.Version;

        /// <summary>Whether AR boxes follow their barcodes with the tracker (the AR session has started with bktrack).</summary>
        public bool IsARTrackingActive => _arTracking != null;

        /// <summary>
        /// AR tracking time per camera frame over the last second: average and longest (ms) and frames; zeros without
        /// tracking.
        /// </summary>
        public (double AverageMs, double MaxMs, int Frames) GetARFrameTiming() =>
            _arTracking?.Tracker?.FrameTiming() ?? (0, 0, 0);

        /// <summary>
        /// The size of the view the camera preview fills (UniformToFill: the frame scaled to cover it and cropped), in
        /// the units taps come in. With it the region of interest (percent of the view, as on Android and iOS) is
        /// mapped to the part of the frame the view shows, for the decoder and the overlay; the AR tap targets are at
        /// least 44 x 44 of these units. 0: not known (the region is taken as percent of the whole frame).
        /// </summary>
        public void SetPreviewViewport(double viewWidth, double viewHeight)
        {
            _viewportWidth = viewWidth > 0 ? viewWidth : 0;
            _viewportHeight = viewHeight > 0 ? viewHeight : 0;
        }

        /// <summary>The part of a frame of this size the view shows (frame pixels x0, y0, x1, y1); null when not known.</summary>
        private double[]? VisibleFrameRect(int frameWidth, int frameHeight)
        {
            double vw = _viewportWidth, vh = _viewportHeight;
            if (vw <= 0 || vh <= 0 || frameWidth <= 0 || frameHeight <= 0) return null;
            double scale = Math.Max(vw / frameWidth, vh / frameHeight);
            double visibleW = vw / scale, visibleH = vh / scale;
            double x0 = (frameWidth - visibleW) / 2, y0 = (frameHeight - visibleH) / 2;
            return new[] { x0, y0, x0 + visibleW, y0 + visibleH };
        }

        /// <summary>
        /// The region of interest in percent of a frame of this size: the app's (percent of the view) mapped to the
        /// part of the frame the view shows; the app's as is while the view's size is not known.
        /// </summary>
        internal (float Left, float Top, float Width, float Height) FrameRegionOfInterest(int frameWidth, int frameHeight)
        {
            var roi = _config?.GetRegionOfInterest() ?? (0f, 0f, 100f, 100f);
            var v = VisibleFrameRect(frameWidth, frameHeight);
            if (v == null) return roi;
            double visibleW = v[2] - v[0], visibleH = v[3] - v[1];
            float left = (float)((v[0] + roi.Left / 100.0 * visibleW) / frameWidth * 100.0);
            float top = (float)((v[1] + roi.Top / 100.0 * visibleH) / frameHeight * 100.0);
            float width = (float)(roi.Width / 100.0 * visibleW / frameWidth * 100.0);
            float height = (float)(roi.Height / 100.0 * visibleH / frameHeight * 100.0);
            return (left, top, width, height);
        }

        /// <summary>The smallest AR tap target in frame pixels (44 view units).</summary>
        private double MinTapTargetFramePixels()
        {
            var frame = _lastPreviewFrame;
            int fw = frame?.Width ?? LastFrameWidth, fh = frame?.Height ?? LastFrameHeight;
            if (_viewportWidth <= 0 || _viewportHeight <= 0 || fw <= 0 || fh <= 0) return MinTapTargetDips;
            double scale = Math.Max(_viewportWidth / fw, _viewportHeight / fh);
            return MinTapTargetDips / scale;
        }

        /// <summary>
        /// Freeze the AR scanning: captures the current frame and stops decoding,
        /// but keeps AR overlays visible and interactive for selection.
        /// Shows a darkened frozen frame. Another call to UnfreezeScanning() resumes.
        /// </summary>
        public void FreezeScanning()
        {
            if (_config == null || !_config.IsARScanningModeEnabled) return;
            if (_config?.ARConfig.ARMode == BarkoderARMode.NonInteractive ||
                _config?.ARConfig.ARMode == BarkoderARMode.MatchFilter) return;
            if (_isFrozen) return;

            // The frame on the screen now (each frame is a new array: kept as it is)
            var frame = _lastPreviewFrame;
            if (frame != null)
            {
                _frozenFrameData = frame.Data;
                _frozenFrameWidth = frame.Width;
                _frozenFrameHeight = frame.Height;
            }
            else if (_lastFrameData != null)
            {
                _frozenFrameData = _lastFrameData;
                _frozenFrameWidth = LastFrameWidth;
                _frozenFrameHeight = LastFrameHeight;
            }
            _isFrozen = true;
            // With tracking: the boxes as they are on that frame
            _arTracking?.Freeze(frame?.TimestampNs ?? 0);
            ClearFrameCandidates();
        }

        /// <summary>
        /// Unfreeze the AR scanning: resumes live camera feed and decoding.
        /// </summary>
        public void UnfreezeScanning()
        {
            if (!_isFrozen) return;

            _isFrozen = false;
            _frozenFrameData = null;
            _arManager?.ResumeAfterFreeze();
            _arTracking?.Unfreeze();
        }

        /// <summary>
        /// A double tap at (x, y), frame pixels (ARConfig.DoubleTapToFreezeEnabled, as Android): away from the boxes it
        /// freezes the picture; on the frozen picture it goes back to the live camera. Taps on a box only select (the
        /// single tap before it did). Returns whether the freeze changed.
        /// </summary>
        public bool HandleARDoubleTap(float x, float y)
        {
            var config = _config;
            if (config == null || !config.IsARScanningModeEnabled || !config.ARConfig.DoubleTapToFreezeEnabled)
                return false;
            if (config.ARConfig.ARMode == BarkoderARMode.NonInteractive || config.ARConfig.ARMode == BarkoderARMode.MatchFilter)
                return false;
            if (_state != BarkoderState.Scanning || _stopRequested)
                return false;
            if (_arTracking != null && _arTracking.IsTapOnOverlay(x, y, MinTapTargetFramePixels()))
                return false;
            if (_isFrozen)
                UnfreezeScanning();
            else
                FreezeScanning();
            return true;
        }

        /// <summary>
        /// Toggle freeze/unfreeze state.
        /// Returns true if now frozen, false if now unfrozen.
        /// </summary>
        public bool ToggleFreeze()
        {
            if (_isFrozen)
            {
                UnfreezeScanning();
                return false;
            }
            else
            {
                FreezeScanning();
                return _isFrozen;
            }
        }

        /// <summary>
        /// Emit all currently selected AR results via the result callback.
        /// </summary>
        private void EmitARSelectedResults(byte[]? frameData, int width, int height)
        {
            if (_resultCallback == null || _arManager == null) return;

            BarcodeResult[] selectedResults;

            // MatchFilter mode: overlay selection is matched-only, but callback payload depends on
            // ReturnOnlyMatchedResults.
            if (_config?.ARConfig.ARMode == BarkoderARMode.MatchFilter &&
                _config.ARConfig.ReturnOnlyMatchedResults == false)
            {
                selectedResults = _arManager
                    .GetSnapshot(displayOnlyMatchedResults: false)
                    .Where(e => e.Result != null)
                    .Select(e => e.Result!)
                    .ToArray();
            }
            else
            {
                selectedResults = _arManager.GetSelectedResults();
            }

            if (selectedResults.Length == 0) return;

            if (_config?.ARConfig.ReturnOnlyMatchedResults == true)
            {
                selectedResults = selectedResults.Where(r => r.IsMatched).ToArray();
                if (selectedResults.Length == 0)
                    return;
            }

            // Use last stored frame if no frame provided
            var frame = frameData ?? _lastFrameData;

            // Build thumbnails if configured
            byte[][]? thumbnails = null;
            if (_config?.ARConfig.BarcodeThumbnailOnResult == true && frame != null)
            {
                thumbnails = CropThumbnails(selectedResults, frame, width, height);
            }

            // Build result image if configured
            byte[]? resultImage = null;
            if (_config?.ARConfig.ImageResultEnabled == true && frame != null)
            {
                resultImage = new byte[frame.Length];
                Buffer.BlockCopy(frame, 0, resultImage, 0, frame.Length);

                // Draw location overlays on the result image if configured
                if (_config.LocationInImageResultEnabled)
                {
                    DrawLocationsOnFrame(resultImage, width, height, selectedResults, _config);
                }
            }

            RememberResultFrame(frame, width, height);
            DeliverResults(selectedResults, thumbnails, resultImage, width, height);
        }

        /// <summary>
        /// Parse an ARGB hex color string (e.g. "#80FF0000") into a BGRA tuple.
        /// </summary>
        private static (byte B, byte G, byte R, byte A) ParseArgbToBgra(string argbHex)
        {
            if (string.IsNullOrEmpty(argbHex)) return (0, 0, 0, 255);
            argbHex = argbHex.TrimStart('#');
            if (argbHex.Length == 8) // AARRGGBB
            {
                byte a = Convert.ToByte(argbHex[..2], 16);
                byte r = Convert.ToByte(argbHex[2..4], 16);
                byte g = Convert.ToByte(argbHex[4..6], 16);
                byte b = Convert.ToByte(argbHex[6..8], 16);
                return (b, g, r, a);
            }
            if (argbHex.Length == 6) // RRGGBB
            {
                byte r = Convert.ToByte(argbHex[..2], 16);
                byte g = Convert.ToByte(argbHex[2..4], 16);
                byte b = Convert.ToByte(argbHex[4..6], 16);
                return (b, g, r, 255);
            }
            return (0, 0, 0, 255);
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _isDisposed = true;
                _scanCts?.Cancel();
                _stopRequested = true;
                _cameraManager.Dispose();
                _arTracking?.Release();
                _decoder.Dispose();
            }
        }

        // ---- Private ----

        /// <summary>
        /// Every camera frame, on the camera thread, before the preview draws it: the frame on the screen; in AR with
        /// tracking, tracked now, so the boxes drawn on it are where its codes are on it.
        /// </summary>
        private void OnCameraFrame(byte[] frameData, int width, int height, long timestampNs)
        {
            _lastPreviewFrame = new PreviewFrame(frameData, width, height, timestampNs);
            if (_state != BarkoderState.Scanning || _stopRequested) return;
            var config = _config;
            if (config == null || !config.IsARScanningModeEnabled) return;
            var tracking = EnsureARTracking();
            if (tracking == null) return;
            tracking.VisibleFrameRect = VisibleFrameRect(width, height);
            // Also while frozen: unfrozen, the boxes go on from where their codes are then
            tracking.PushFrame(frameData, width, height, timestampNs);
        }

        /// <summary>
        /// The AR manager with tracking, made on the first AR frame; null when bktrack.dll can't be used (AR then keys
        /// its boxes by barcode text, as before).
        /// </summary>
        private BarkoderARTrackingManager? EnsureARTracking()
        {
            var tracking = _arTracking;
            if (tracking != null || _arTrackingUnavailable || !ARTrackingEnabled) return tracking;
            lock (_arTrackingLock)
            {
                if (_arTracking != null || _arTrackingUnavailable || _isDisposed) return _arTracking;
                var config = _config;
                if (config == null) return null;
                var tracker = BarkoderARTracker.Create(config);
                if (tracker == null)
                {
                    _arTrackingUnavailable = true;
                    Debug.WriteLine("[Barkoder] AR tracking unavailable (bktrack.dll not loaded): boxes keyed by text");
                    return null;
                }
                _arTracking = new BarkoderARTrackingManager(_arHost, config, tracker, opt => _decoder.GetCustomOption(opt));
                return _arTracking;
            }
        }

        private void OnFrameArrived(byte[] frameData, int width, int height, long timestampNs)
        {
            if (_state != BarkoderState.Scanning || _stopRequested || _scanCts?.IsCancellationRequested == true)
                return;

            LastFrameWidth = width;
            LastFrameHeight = height;
            _lastFrameData = frameData;

            // When frozen, skip decoding but still render the frozen frame with AR overlays
            if (_isFrozen)
            {
                return;
            }

            try
            {
                var config = _config;
                if (config == null) return;

                // The region of interest is percent of the view: the decoder reads that part of the frame
                var roi = FrameRegionOfInterest(width, height);
                _decoder.SetRegionOfInterest(roi);

                var arActive = config.IsARScanningModeEnabled;
                var arTracking = arActive ? EnsureARTracking() : null;

                // AR SkipTrackedRegions: codes the tracker follows are not read again each frame
                IReadOnlyList<float[]>? skip = null;
                if (arTracking != null && config.ARConfig.SkipTrackedRegions)
                {
                    var regions = arTracking.SkipRegions(timestampNs);
                    if (regions.Length > 0) skip = regions;
                }

                // Scan layouts: a Reset or Accept has the decoder forget its labels before this frame
                if (_scanLayoutResetPending)
                {
                    _scanLayoutResetPending = false;
                    _decoder.ResetScanLayout();
                }

                // AR mode and close session on result are set on the config itself, not through Config: labels start
                // or stop being collected here then (stopping forgets the label, as a Config without them does)
                bool collecting = IsScanLayoutCollecting(config);
                bool wasCollecting;
                lock (_layoutLock)
                {
                    wasCollecting = _scanLayoutActive;
                    if (wasCollecting && !collecting)
                        _layoutCollector.Reset();
                }
                if (collecting != wasCollecting)
                    RefreshScanLayoutState();

                var results = _decoder.Decode(frameData, width, height, skip);

                // Report performance
                _performanceCallback?.Invoke(_cameraManager.CurrentFps, _decoder.CurrentDps);

                // null: the decoder was busy with another frame, nothing was decoded
                if (results != null)
                    UpdateFrameCandidateBoxes(results);

                if (_stopRequested || _isFrozen)
                    return;

                // Scan layouts in AR mode: the label's results (type Layout) are collected here and go out on Accept;
                // the AR boxes get the other results
                if (results != null && results.Length > 0 && IsScanLayoutCollecting(config))
                    results = CollectScanLayout(results, frameData, width, height, config);

                // AR with tracking: the tracker places, confirms and selects; results go out from the manager
                if (arTracking != null)
                {
                    if (results != null && results.Length > 0)
                        arTracking.OnDecoderResults(results, frameData, width, height, timestampNs,
                            BarkoderARTracker.DecodeRegion(roi, width, height));
                    return;
                }

                if (results != null && results.Length > 0)
                {
                    // Result confirmation: counts this frame's decodes of each barcode
                    var confirmationEnabled = ResultConfirmation.IsEnabled(
                        config.ResultConfirmationCount, config.ResultConfirmationMinDurationMs);
                    var confirmedResults = confirmationEnabled
                        ? _confirmation.ConfirmedResults(results, config.ResultConfirmationCount,
                            config.ResultConfirmationMinDurationMs, config.ResultConfirmationTimeoutMs,
                            config.ResultConfirmationResetOnNewBarcodeMs, Environment.TickCount64)
                        : results;

                    // Update location overlay data. Outside AR a barcode still being confirmed is left out completely,
                    // as on Android (AR draws it, not selected)
                    var locs = (arActive ? results : confirmedResults)
                        .Where(r => r.Location != null)
                        .Select(r => r.Location!)
                        .ToArray();
                    if (locs.Length > 0)
                    {
                        _lastLocations = locs;
                        _lastLocationTime = DateTime.UtcNow;
                    }

                    // AR mode without tracking (boxes keyed by text): update cache, skip normal result delivery
                    if (arActive)
                    {
                        _arManager ??= new BarkoderARManager();
                        // Barcodes still being confirmed are drawn but not selected
                        var newlySelected = _arManager.UpdateResults(results, config.ARConfig,
                            confirmationEnabled ? _confirmation.IsConfirmed : null);

                        // Streaming mode: emit when new barcodes are auto-selected
                        if (!config.ARConfig.EmitResultsAtSessionEndOnly && newlySelected.Count > 0)
                        {
                            EmitARSelectedResults(frameData, width, height);
                        }

                        // Check result limit
                        if (config.ARConfig.ResultLimit > 0 &&
                            _arManager.SelectedCount >= config.ARConfig.ResultLimit)
                        {
                            if (!config.ARConfig.ContinueScanningOnLimit)
                            {
                                if (config.ARConfig.EmitResultsAtSessionEndOnly)
                                    EmitARSelectedResults(frameData, width, height);

                                RequestStop(emitDeferred: false);
                            }
                        }

                        return; // Don't fall through to normal result delivery
                    }

                    // --- Normal (non-AR) scanning flow ---

                    if (confirmedResults.Length == 0)
                        return;

                    // Filter duplicates
                    var filteredResults = FilterDuplicates(confirmedResults);
                    if (filteredResults.Length == 0)
                        return;

                    if (config.DecoderConfig.ReturnOnlyMatchedResults)
                    {
                        filteredResults = filteredResults.Where(r => r.IsMatched).ToArray();
                        if (filteredResults.Length == 0)
                            return;
                    }

                    // Build result image if configured
                    byte[]? resultImage = null;
                    if (_config?.ImageResultEnabled == true)
                    {
                        if (_config.LocationInImageResultEnabled)
                        {
                            // Clone frame and draw location polygons on it
                            resultImage = new byte[frameData.Length];
                            Buffer.BlockCopy(frameData, 0, resultImage, 0, frameData.Length);
                            DrawLocationsOnFrame(resultImage, width, height, filteredResults, _config);
                        }
                        else
                        {
                            resultImage = frameData;
                        }
                    }

                    // Build thumbnails from barcode locations
                    byte[][]? thumbnails = null;
                    if (_config?.BarcodeThumbnailOnResult == true)
                    {
                        thumbnails = CropThumbnails(filteredResults, frameData, width, height);
                    }

                    // Extract MRZ sub-images (picture, signature, document, main)
                    var mrzImages = ExtractMrzImages(filteredResults, frameData, width, height);

                    // Play beep sound before delivering results
                    if (_config?.BeepOnSuccessEnabled == true)
                    {
                        PlayBeepSound();
                    }

                    RememberResultFrame(frameData, width, height);
                    DeliverResults(filteredResults, thumbnails, resultImage, width, height, mrzImages);

                    // Auto-close session if configured
                    if (config.CloseSessionOnResultEnabled)
                        RequestStop(emitDeferred: false);
                }
                else if (arActive && _arManager != null && results != null)
                {
                    // No results this frame — still update AR cache for fade-out
                    _arManager.UpdateResults(Array.Empty<BarcodeResult>(), config.ARConfig);
                }
            }
            catch
            {
                // Swallow decode errors to keep scanning
            }
        }

        /// <summary>
        /// The session ends by itself (close on result, AR result limit): frames stop being processed now; the camera
        /// stops on the UI thread, as when the app stops it. emitDeferred false: the deferred AR results are not sent
        /// again (they just were, or went out one by one).
        /// </summary>
        private void RequestStop(bool emitDeferred)
        {
            if (!emitDeferred) _skipDeferredEmit = true;
            _stopRequested = true;
            async void Stop(object? _)
            {
                try
                {
                    await StopScanning();
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"[Barkoder] stop failed: {e.Message}");
                }
            }
            if (_syncContext != null) _syncContext.Post(Stop, null);
            else _ = Task.Run(() => Stop(null));
        }

        /// <summary>What the AR manager with tracking asks of the view (Android BarkoderView's AR host).</summary>
        private sealed class ARHost : IARTrackingHost
        {
            private readonly BarkoderView _view;

            public ARHost(BarkoderView view) => _view = view;

            public void ArBeep() => PlayBeepSound();

            public void ArDeliverResults(ARPayload payload) => _view.DeliverARPayload(payload);

            public void ArEndSession(ARPayload payload)
            {
                // Deferred mode: the results once, at the limit, then the session ends
                _view.DeliverARPayload(payload);
                _view.RequestStop(emitDeferred: false);
            }

            public void ArResetSession()
            {
                _view._arTracking?.Clear();
                lock (_view._recentScans) _view._recentScans.Clear();
            }

            // Streaming mode: the results went out one by one, the session ends without sending them again
            public void ArStopWithoutEmit() => _view.RequestStop(emitDeferred: false);

            public void ArUnfreeze()
            {
                var context = _view._syncContext;
                if (context != null) context.Post(_ => _view.UnfreezeScanning(), null);
                else _view.UnfreezeScanning();
            }

            public byte[]? ArCropThumbnail(byte[] frame, int width, int height, double[] points) =>
                CropThumbnailAt(frame, width, height, points);
        }

        /// <summary>AR results to the app: the image, when there is one, a copy with the results' boxes drawn into it.</summary>
        private void DeliverARPayload(ARPayload payload)
        {
            if (_resultCallback == null) return;
            byte[]? image = null;
            if (payload.Image != null && payload.ImageWidth > 0 && payload.ImageHeight > 0)
            {
                image = payload.Image;
                if (payload.ImageResults is { Length: > 0 } && _config != null)
                {
                    image = (byte[])payload.Image.Clone();
                    DrawLocationsOnFrame(image, payload.ImageWidth, payload.ImageHeight, payload.ImageResults, _config);
                }
            }
            // The frame the results were read from: the payload's image when there is one, else the frame being decoded
            if (payload.Image != null && payload.ImageWidth > 0 && payload.ImageHeight > 0)
                RememberResultFrame(payload.Image, payload.ImageWidth, payload.ImageHeight);
            else
                RememberResultFrame(_lastFrameData, LastFrameWidth, LastFrameHeight);
            DeliverResults(payload.Results, payload.Thumbnails, image, payload.ImageWidth, payload.ImageHeight);
        }

        /// <summary>
        /// A thumbnail around four corners (x, y pairs, frame pixels), with a margin of 10 % of their mean size as
        /// Android's: [width LE][height LE][BGRA]; null when it falls outside the frame.
        /// </summary>
        internal static byte[]? CropThumbnailAt(byte[] frame, int width, int height, double[] points)
        {
            if (points.Length < 8 || width <= 0 || height <= 0 || frame.Length < width * height * 4) return null;
            double minX = points[0], maxX = points[0], minY = points[1], maxY = points[1];
            for (int k = 2; k < 8; k += 2)
            {
                minX = Math.Min(minX, points[k]);
                maxX = Math.Max(maxX, points[k]);
                minY = Math.Min(minY, points[k + 1]);
                maxY = Math.Max(maxY, points[k + 1]);
            }
            double margin = (maxX - minX + maxY - minY) / 2 * 0.10;
            return CropRect(frame, width, height, minX - margin, minY - margin, maxX + margin, maxY + margin);
        }

        private static byte[]? CropRect(byte[] frame, int width, int height, double minX, double minY, double maxX, double maxY)
        {
            int x0 = Math.Max(0, (int)Math.Floor(minX));
            int y0 = Math.Max(0, (int)Math.Floor(minY));
            int x1 = Math.Min(width, (int)Math.Ceiling(maxX));
            int y1 = Math.Min(height, (int)Math.Ceiling(maxY));
            int tw = x1 - x0, th = y1 - y0;
            if (tw <= 0 || th <= 0) return null;
            var thumb = new byte[8 + tw * th * 4];
            BitConverter.GetBytes(tw).CopyTo(thumb, 0);
            BitConverter.GetBytes(th).CopyTo(thumb, 4);
            int stride = width * 4;
            for (int row = 0; row < th; row++)
                Buffer.BlockCopy(frame, (y0 + row) * stride + x0 * 4, thumb, 8 + row * tw * 4, tw * 4);
            return thumb;
        }

        /// <summary>
        /// One decoded frame's candidates for the gray boxes: drawn while candidate detection is on; with it off, boxes
        /// still shown fade out. Where the frame read a code its box goes at once.
        /// </summary>
        private void UpdateFrameCandidateBoxes(BarcodeResult[] reads)
        {
            var candidates = _decoder.FrameCandidatesShown ? _decoder.GetFrameCandidates() : Array.Empty<FrameCandidate>();
            if (candidates.Length == 0 && !_candidateBoxes.HasBoxes)
                return;
            _candidateBoxes.Update(candidates, reads.Select(r => r.Location), Environment.TickCount64);
        }

        private void ClearFrameCandidates()
        {
            _decoder.ClearFrameCandidates();
            _candidateBoxes.Clear();
        }

        private BarcodeResult[] FilterDuplicates(BarcodeResult[] results)
        {
            if (_config == null) return results;

            var thresholdSeconds = _config.ThresholdBetweenDuplicatesScans;
            var now = DateTime.UtcNow;
            var filtered = new List<BarcodeResult>();

            lock (_recentScans)
            foreach (var result in results)
            {
                var key = $"{result.BarcodeTypeName}:{result.TextualData}";

                if (_recentScans.TryGetValue(key, out var lastTime))
                {
                    // Duplicate found — check threshold
                    if (thresholdSeconds < 0)
                    {
                        // Negative threshold: never accept duplicates again
                        continue;
                    }

                    var elapsed = now - lastTime;
                    if (elapsed.TotalSeconds > thresholdSeconds)
                    {
                        // Enough time has passed — re-accept and update timestamp
                        _recentScans[key] = now;
                        filtered.Add(result);
                    }
                    // else: too soon, skip
                }
                else
                {
                    // Completely new barcode
                    _recentScans[key] = now;
                    filtered.Add(result);
                }
            }

            return filtered.ToArray();
        }

        private static void DrawLocationsOnFrame(byte[] pixels, int width, int height, BarcodeResult[] results, BarkoderConfig config)
        {
            var color = ParseArgbToBgra(config.LocationLineColor);
            int baseThickness = Math.Max(1, (int)config.LocationLineWidth);

            // Scale thickness proportionally to image size so lines survive display downscaling
            int largerDim = Math.Max(width, height);
            int thickness = largerDim > 1000
                ? Math.Max(baseThickness, (int)(baseThickness * (largerDim / 1000.0)))
                : baseThickness;

            foreach (var result in results)
            {
                // Draw main barcode location
                var loc = result.Location;
                if (loc != null)
                {
                    DrawLocationPolygon(pixels, width, height, loc, color, thickness);
                }

                // Draw MRZ zone locations (picture, signature, document, etc.)
                if (result.MrzLocations != null)
                {
                    foreach (var (name, zoneLoc) in result.MrzLocations)
                    {
                        DrawLocationPolygon(pixels, width, height, zoneLoc, color, thickness);
                    }
                }
            }
        }

        private static void DrawLocationPolygon(byte[] pixels, int width, int height,
            BarcodeLocation loc, (byte B, byte G, byte R, byte A) color, int thickness)
        {
            DrawLineOnBuffer(pixels, width, height, loc.TopLeft, loc.TopRight, color, thickness);
            DrawLineOnBuffer(pixels, width, height, loc.TopRight, loc.BottomRight, color, thickness);
            DrawLineOnBuffer(pixels, width, height, loc.BottomRight, loc.BottomLeft, color, thickness);
            DrawLineOnBuffer(pixels, width, height, loc.BottomLeft, loc.TopLeft, color, thickness);
        }

        private static void DrawLineOnBuffer(byte[] pixels, int w, int h,
            Models.PointF p1, Models.PointF p2,
            (byte B, byte G, byte R, byte A) color, int thickness)
        {
            // Use floating-point DDA line algorithm for gap-free thick lines
            float x0 = p1.X, y0 = p1.Y;
            float x1 = p2.X, y1 = p2.Y;
            float fdx = x1 - x0, fdy = y1 - y0;
            int steps = (int)Math.Max(Math.Abs(fdx), Math.Abs(fdy));
            if (steps == 0) steps = 1;
            float xInc = fdx / steps;
            float yInc = fdy / steps;
            int half = thickness / 2;
            float a = color.A / 255f;
            float invA = 1f - a;

            float cx = x0, cy = y0;
            for (int s = 0; s <= steps; s++)
            {
                int ix = (int)Math.Round(cx);
                int iy = (int)Math.Round(cy);
                for (int ty = -half; ty <= half; ty++)
                    for (int tx = -half; tx <= half; tx++)
                    {
                        int px = ix + tx, py = iy + ty;
                        if (px >= 0 && px < w && py >= 0 && py < h)
                        {
                            int i = (py * w + px) * 4;
                            pixels[i] = (byte)(pixels[i] * invA + color.B * a);
                            pixels[i + 1] = (byte)(pixels[i + 1] * invA + color.G * a);
                            pixels[i + 2] = (byte)(pixels[i + 2] * invA + color.R * a);
                            pixels[i + 3] = 255;
                        }
                    }
                cx += xInc;
                cy += yInc;
            }
        }

        private static byte[][]? CropThumbnails(BarcodeResult[] results, byte[] frameData, int width, int height)
        {
            var thumbnails = new List<byte[]>();
            int stride = width * 4;

            foreach (var result in results)
            {
                var loc = result.Location;
                if (loc == null) continue;

                // Compute bounding box from the four corner points
                float minX = Math.Min(Math.Min(loc.TopLeft.X, loc.TopRight.X), Math.Min(loc.BottomLeft.X, loc.BottomRight.X));
                float maxX = Math.Max(Math.Max(loc.TopLeft.X, loc.TopRight.X), Math.Max(loc.BottomLeft.X, loc.BottomRight.X));
                float minY = Math.Min(Math.Min(loc.TopLeft.Y, loc.TopRight.Y), Math.Min(loc.BottomLeft.Y, loc.BottomRight.Y));
                float maxY = Math.Max(Math.Max(loc.TopLeft.Y, loc.TopRight.Y), Math.Max(loc.BottomLeft.Y, loc.BottomRight.Y));

                // Add 10% padding
                float pw = (maxX - minX) * 0.1f;
                float ph = (maxY - minY) * 0.1f;

                int x0 = Math.Max(0, (int)(minX - pw));
                int y0 = Math.Max(0, (int)(minY - ph));
                int x1 = Math.Min(width, (int)(maxX + pw));
                int y1 = Math.Min(height, (int)(maxY + ph));

                int tw = x1 - x0;
                int th = y1 - y0;
                if (tw <= 0 || th <= 0) continue;

                // Crop: copy BGRA8 rows into a new buffer prefixed with width/height
                // Format: [4 bytes width LE][4 bytes height LE][BGRA8 pixel data]
                var thumbData = new byte[8 + tw * th * 4];
                BitConverter.GetBytes(tw).CopyTo(thumbData, 0);
                BitConverter.GetBytes(th).CopyTo(thumbData, 4);

                for (int row = 0; row < th; row++)
                {
                    int srcOffset = (y0 + row) * stride + x0 * 4;
                    int dstOffset = 8 + row * tw * 4;
                    Buffer.BlockCopy(frameData, srcOffset, thumbData, dstOffset, tw * 4);
                }

                thumbnails.Add(thumbData);
            }

            return thumbnails.Count > 0 ? thumbnails.ToArray() : null;
        }

        private static void PlayBeepSound()
        {
#if WINDOWS
            try
            {
                if (_beepFilePath == null)
                {
                    var assembly = Assembly.GetExecutingAssembly();
                    var resourceName = assembly.GetManifestResourceNames()
                        .FirstOrDefault(n => n.EndsWith("beep.wav", StringComparison.OrdinalIgnoreCase));

                    if (resourceName == null) return;

                    var tempPath = Path.Combine(Path.GetTempPath(), "barkoder_beep.wav");
                    using var stream = assembly.GetManifestResourceStream(resourceName);
                    if (stream == null) return;

                    using var fs = File.Create(tempPath);
                    stream.CopyTo(fs);
                    _beepFilePath = tempPath;
                }

                var player = new MediaPlayer();
                player.Source = MediaSource.CreateFromUri(new Uri(_beepFilePath));
                player.MediaEnded += (s, e) => player.Dispose();
                player.MediaFailed += (s, e) => player.Dispose();
                player.Play();
            }
            catch
            {
                // Silently ignore beep errors
            }
#endif
        }

        /// <summary>Diagnostics and tests: what goes to the result callback, before the pictures become ImageSources.
        /// Set by reflection (no InternalsVisibleTo), hence the explicit initializer.</summary>
        internal Action<BarcodeResult[], byte[][]?, byte[]?, int, int>? RawDeliveryHook = null;

        private void DeliverResults(BarcodeResult[] results, byte[][]? rawThumbnails, byte[]? rawResultImage, int frameWidth, int frameHeight,
            List<(string Name, byte[] RawData)>? mrzImages = null)
        {
            if (_resultCallback == null) return;
            RawDeliveryHook?.Invoke(results, rawThumbnails, rawResultImage, frameWidth, frameHeight);

            // Convert raw BGRA8 to ImageSource on the UI thread
            if (_syncContext != null)
            {
                _syncContext.Post(async _ =>
                {
                    var resultImage = rawResultImage != null
                        ? await Bgra8ToImageSourceAsync(rawResultImage, frameWidth, frameHeight)
                        : null;

                    ImageSource[]? thumbnails = null;
                    if (rawThumbnails != null)
                    {
                        thumbnails = new ImageSource[rawThumbnails.Length];
                        for (int i = 0; i < rawThumbnails.Length; i++)
                        {
                            var thumb = rawThumbnails[i];
                            if (thumb.Length < 8) continue;
                            int tw = BitConverter.ToInt32(thumb, 0);
                            int th = BitConverter.ToInt32(thumb, 4);
                            var pixels = new byte[thumb.Length - 8];
                            Buffer.BlockCopy(thumb, 8, pixels, 0, pixels.Length);
                            thumbnails[i] = await Bgra8ToImageSourceAsync(pixels, tw, th);
                        }
                    }

                    // Convert MRZ images to BKImageDescriptors
                    await PopulateMrzImageDescriptors(results, mrzImages);

                    _resultCallback?.Invoke(results, thumbnails, resultImage);
                }, null);
            }
            else
            {
                _resultCallback.Invoke(results, null, null);
            }
        }

        /// <summary>
        /// Convert raw BGRA8 pixel data to a MAUI ImageSource.
        /// </summary>
        private static async Task<ImageSource?> Bgra8ToImageSourceAsync(byte[] bgra8, int width, int height)
        {
            if (width <= 0 || height <= 0 || bgra8.Length < width * height * 4)
                return null;

#if WINDOWS
            var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
            bitmap.CopyFromBuffer(bgra8.AsBuffer());

            using var stream = new global::Windows.Storage.Streams.InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
            bitmap.Dispose();

            stream.Seek(0);
            var bytes = new byte[stream.Size];
            await stream.ReadAsync(bytes.AsBuffer(), (uint)stream.Size, global::Windows.Storage.Streams.InputStreamOptions.None);

            return ImageSource.FromStream(() => new MemoryStream(bytes));
#else
            return null;
#endif
        }

        // ---- MRZ Image Extraction Helpers ----

        /// <summary>
        /// Crop a rectangular region from a BGRA8 frame based on a BarcodeLocation polygon.
        /// Returns raw BGRA8 data prefixed with [width:int32LE][height:int32LE], same format as CropThumbnails.
        /// </summary>
        private static byte[]? CropToLocation(byte[] frameData, int frameWidth, int frameHeight, BarcodeLocation loc)
        {
            float minX = Math.Min(Math.Min(loc.TopLeft.X, loc.TopRight.X), Math.Min(loc.BottomLeft.X, loc.BottomRight.X));
            float maxX = Math.Max(Math.Max(loc.TopLeft.X, loc.TopRight.X), Math.Max(loc.BottomLeft.X, loc.BottomRight.X));
            float minY = Math.Min(Math.Min(loc.TopLeft.Y, loc.TopRight.Y), Math.Min(loc.BottomLeft.Y, loc.BottomRight.Y));
            float maxY = Math.Max(Math.Max(loc.TopLeft.Y, loc.TopRight.Y), Math.Max(loc.BottomLeft.Y, loc.BottomRight.Y));

            int x0 = Math.Max(0, (int)minX);
            int y0 = Math.Max(0, (int)minY);
            int x1 = Math.Min(frameWidth, (int)Math.Ceiling(maxX));
            int y1 = Math.Min(frameHeight, (int)Math.Ceiling(maxY));

            int tw = x1 - x0;
            int th = y1 - y0;
            if (tw <= 0 || th <= 0) return null;

            int stride = frameWidth * 4;
            var data = new byte[8 + tw * th * 4];
            BitConverter.GetBytes(tw).CopyTo(data, 0);
            BitConverter.GetBytes(th).CopyTo(data, 4);

            for (int row = 0; row < th; row++)
            {
                int srcOffset = (y0 + row) * stride + x0 * 4;
                int dstOffset = 8 + row * tw * 4;
                Buffer.BlockCopy(frameData, srcOffset, data, dstOffset, tw * 4);
            }

            return data;
        }

        /// <summary>
        /// Extract MRZ sub-images (picture, signature, document, main) from frame data for IDDocument results.
        /// Returns a list of (name, rawBgra8WithHeader) tuples.
        /// </summary>
        private static List<(string Name, byte[] RawData)>? ExtractMrzImages(
            BarcodeResult[] results, byte[] frameData, int width, int height)
        {
            List<(string, byte[])>? allImages = null;

            foreach (var result in results)
            {
                if (result.BarcodeTypeName != "MRZ" || result.MrzLocations == null || result.MrzLocations.Count == 0)
                    continue;

                var images = new List<(string, byte[])>();

                foreach (var (name, loc) in result.MrzLocations)
                {
                    var cropped = CropToLocation(frameData, width, height, loc);
                    if (cropped != null)
                        images.Add((name, cropped));
                }

                // Also add main thumbnail from the barcode location itself
                if (result.Location != null)
                {
                    var mainCrop = CropToLocation(frameData, width, height, result.Location);
                    if (mainCrop != null && !images.Any(i => i.Item1 == "main"))
                        images.Add(("main", mainCrop));
                }

                if (images.Count > 0)
                {
                    allImages ??= new List<(string, byte[])>();
                    allImages.AddRange(images);
                }
            }

            return allImages;
        }

        /// <summary>
        /// Scale down BGRA8 raw pixel data using nearest-neighbor interpolation.
        /// </summary>
        private static byte[] ScaleBgra8(byte[] src, int srcW, int srcH, int dstW, int dstH)
        {
            var dst = new byte[dstW * dstH * 4];
            float xRatio = (float)srcW / dstW;
            float yRatio = (float)srcH / dstH;

            for (int y = 0; y < dstH; y++)
            {
                int srcY = Math.Min((int)(y * yRatio), srcH - 1);
                for (int x = 0; x < dstW; x++)
                {
                    int srcX = Math.Min((int)(x * xRatio), srcW - 1);
                    int srcIdx = (srcY * srcW + srcX) * 4;
                    int dstIdx = (y * dstW + x) * 4;
                    dst[dstIdx] = src[srcIdx];
                    dst[dstIdx + 1] = src[srcIdx + 1];
                    dst[dstIdx + 2] = src[srcIdx + 2];
                    dst[dstIdx + 3] = src[srcIdx + 3];
                }
            }

            return dst;
        }

        /// <summary>
        /// Deliver ScanImage results with ImageSource conversion on UI thread.
        /// </summary>
        private static void DeliverScanImageResults(
            SynchronizationContext? syncContext,
            BarkoderResultCallback resultCallback,
            BarcodeResult[] results,
            byte[][]? rawThumbnails,
            byte[]? rawResultImage,
            int imgWidth,
            int imgHeight,
            List<(string Name, byte[] RawData)>? mrzImages = null)
        {
            if (syncContext != null)
            {
                syncContext.Post(async _ =>
                {
                    try
                    {
                    var resultImage = rawResultImage != null
                        ? await Bgra8ToImageSourceAsync(rawResultImage, imgWidth, imgHeight)
                        : null;

                    ImageSource[]? thumbnails = null;
                    if (rawThumbnails != null)
                    {
                        thumbnails = new ImageSource[rawThumbnails.Length];
                        for (int i = 0; i < rawThumbnails.Length; i++)
                        {
                            var thumb = rawThumbnails[i];
                            if (thumb.Length < 8) continue;
                            int tw = BitConverter.ToInt32(thumb, 0);
                            int th = BitConverter.ToInt32(thumb, 4);
                            var px = new byte[thumb.Length - 8];
                            Buffer.BlockCopy(thumb, 8, px, 0, px.Length);
                            thumbnails[i] = await Bgra8ToImageSourceAsync(px, tw, th);
                        }
                    }

                    // Convert MRZ images to BKImageDescriptors
                    await PopulateMrzImageDescriptors(results, mrzImages);

                    resultCallback(results, thumbnails, resultImage);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Barkoder] DeliverScanImageResults error: {ex}");
                        resultCallback(results, null, null);
                    }
                }, null);
            }
            else
            {
                resultCallback(results, null, null);
            }
        }

        /// <summary>
        /// Simple callback delivery without image conversion (for empty/error results).
        /// </summary>
        private static void DeliverScanImageCallback(
            SynchronizationContext? syncContext,
            BarkoderResultCallback resultCallback,
            BarcodeResult[] results,
            ImageSource[]? thumbnails,
            ImageSource? resultImage)
        {
            if (syncContext != null)
            {
                syncContext.Post(_ => resultCallback(results, thumbnails, resultImage), null);
            }
            else
            {
                resultCallback(results, thumbnails, resultImage);
            }
        }

        /// <summary>
        /// Convert raw MRZ image data to BKImageDescriptor objects and assign to the MRZ results.
        /// Must be called on UI thread (for ImageSource creation).
        /// </summary>
        private static async Task PopulateMrzImageDescriptors(
            BarcodeResult[] results, List<(string Name, byte[] RawData)>? mrzImages)
        {
            if (mrzImages == null || mrzImages.Count == 0)
                return;

            var descriptors = new List<BKImageDescriptor>();
            foreach (var (name, rawData) in mrzImages)
            {
                if (rawData.Length < 8) continue;
                int tw = BitConverter.ToInt32(rawData, 0);
                int th = BitConverter.ToInt32(rawData, 4);
                var pixels = new byte[rawData.Length - 8];
                Buffer.BlockCopy(rawData, 8, pixels, 0, pixels.Length);
                var imgSrc = await Bgra8ToImageSourceAsync(pixels, tw, th);
                descriptors.Add(new BKImageDescriptor(name, imgSrc));
            }

            if (descriptors.Count > 0)
            {
                // Assign to the first MRZ result
                var mrzResult = results.FirstOrDefault(r => r.BarcodeTypeName == "MRZ");
                if (mrzResult != null)
                    mrzResult.Images = descriptors;
            }
        }

        private void EnsureNotDisposed()
        {
            if (_isDisposed)
                throw new ObjectDisposedException(nameof(BarkoderView));
        }

        private void EnsureConfigSet()
        {
            if (_config == null)
                throw new InvalidOperationException("Config must be set before starting the scanner. Set the Config property first.");
        }
    }
}
