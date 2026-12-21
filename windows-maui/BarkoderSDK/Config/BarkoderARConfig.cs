using Barkoder.Windows.Models;

namespace Barkoder.Windows.Config
{
    /// <summary>
    /// Configuration for AR (Augmented Reality) overlay mode.
    /// Mirrors BarkoderARConfig from Android/iOS SDKs.
    /// </summary>
    public class BarkoderARConfig
    {
        /// <summary>
        /// Overall AR behavior mode.
        /// </summary>
        public BarkoderARMode ARMode { get; set; } = BarkoderARMode.Off;

        /// <summary>
        /// Overlay color for selected barcodes (ARGB hex). Default: green #FF4FC778.
        /// </summary>
        public string SelectedLocationColor { get; set; } = "#FF4FC778";

        /// <summary>
        /// Overlay color for non-selected barcodes (ARGB hex). Default: red #FFCC0119.
        /// </summary>
        public string NonSelectedLocationColor { get; set; } = "#FFCC0119";

        /// <summary>
        /// Line width for selected barcode overlays.
        /// </summary>
        public float SelectedLocationLineWidth { get; set; } = 2.0f;

        /// <summary>
        /// Line width for non-selected barcode overlays.
        /// </summary>
        public float NonSelectedLocationLineWidth { get; set; } = 2.0f;

        /// <summary>
        /// Type of location overlay (none, tight polygon, or bounding box).
        /// </summary>
        public BarkoderARLocationType LocationType { get; set; } = BarkoderARLocationType.BoundingBox;

        /// <summary>
        /// When to show header text above barcodes.
        /// </summary>
        public BarkoderARHeaderShowMode HeaderShowMode { get; set; } = BarkoderARHeaderShowMode.OnSelected;

        /// <summary>
        /// Height of the header bar above the barcode overlay.
        /// </summary>
        public float HeaderHeight { get; set; } = 19.0f;

        /// <summary>
        /// Maximum font size for header text.
        /// </summary>
        public float HeaderMaxTextHeight { get; set; } = 20.0f;

        /// <summary>
        /// Minimum font size for header text.
        /// </summary>
        public float HeaderMinTextHeight { get; set; } = 7.0f;

        /// <summary>
        /// Header text color for selected barcodes (ARGB hex). Default: black.
        /// </summary>
        public string HeaderTextColorSelected { get; set; } = "#FF000000";

        /// <summary>
        /// Header text color for non-selected barcodes (ARGB hex). Default: white.
        /// </summary>
        public string HeaderTextColorNonSelected { get; set; } = "#FFFFFFFF";

        /// <summary>
        /// Horizontal margin inside the header bar.
        /// </summary>
        public float HeaderHorizontalTextMargin { get; set; } = 5.0f;

        /// <summary>
        /// Vertical margin inside the header bar.
        /// </summary>
        public float HeaderVerticalTextMargin { get; set; } = 3.0f;

        /// <summary>
        /// Header text format string. Supports placeholders: [barcode_text], [barcode_type].
        /// </summary>
        public string HeaderTextFormat { get; set; } = "[barcode_text]";

        /// <summary>
        /// Delay in milliseconds before expired results are removed from the overlay.
        /// </summary>
        public int ResultDisappearanceDelayMs { get; set; } = 800;

        /// <summary>
        /// Interpolation speed for overlay position transitions (0.1 - 1.0).
        /// </summary>
        public float LocationTransitionSpeed { get; set; } = 0.3f;

        /// <summary>
        /// Overlay refresh rate (smooth ~60fps or normal ~30fps).
        /// </summary>
        public BarkoderAROverlayRefresh OverlayRefresh { get; set; } = BarkoderAROverlayRefresh.Smooth;

        /// <summary>
        /// Enable double-tap to freeze/unfreeze scanning.
        /// </summary>
        public bool DoubleTapToFreezeEnabled { get; set; } = true;

        /// <summary>
        /// Capture image when a barcode is selected in AR mode.
        /// </summary>
        public bool ImageResultEnabled { get; set; } = false;

        /// <summary>
        /// Generate a thumbnail crop of selected barcodes.
        /// </summary>
        public bool BarcodeThumbnailOnResult { get; set; } = false;

        /// <summary>
        /// Maximum results per AR session (0 = unlimited).
        /// </summary>
        public int ResultLimit { get; set; } = 0;

        /// <summary>
        /// Continue scanning after result limit is reached (only for InteractiveDisabled mode).
        /// </summary>
        public bool ContinueScanningOnLimit { get; set; } = false;

        /// <summary>
        /// If true, emit results only when the AR session ends.
        /// </summary>
        public bool EmitResultsAtSessionEndOnly { get; set; } = false;

        /// <summary>
        /// Return only matched results from AR-selected output.
        /// </summary>
        public bool ReturnOnlyMatchedResults { get; set; } = false;

        /// <summary>
        /// Draw overlays only for matched results while AR is active.
        /// </summary>
        public bool DisplayOnlyMatchedResults { get; set; } = false;

        // ---- Native SDK 2.0 / Android 1.7.3 AR settings (defaults as on Android) ----

        private float _locationTransitionAcceleration = 0.3f;
        private float _locationTransitionDeceleration = 0.5f;

        /// <summary>
        /// How slowly a box starts its glide to a new position (0..1): the glide follows the CSS curve
        /// cubic-bezier(acceleration, 0, 1 - deceleration, 1). Default: 0.3.
        /// </summary>
        public float LocationTransitionAcceleration
        {
            get => _locationTransitionAcceleration;
            set => _locationTransitionAcceleration = Math.Clamp(value, 0f, 1f);
        }

        /// <summary>
        /// How softly a box ends its glide to a new position (0..1). Default: 0.5.
        /// </summary>
        public float LocationTransitionDeceleration
        {
            get => _locationTransitionDeceleration;
            set => _locationTransitionDeceleration = Math.Clamp(value, 0f, 1f);
        }

        /// <summary>
        /// A box moving farther than this many barcode sizes appears again in place instead of gliding. Default: 2.0.
        /// </summary>
        public float GlideMaxJump { get; set; } = 2.0f;

        /// <summary>
        /// How long (ms) a box takes to appear (fade in and settle onto its barcode). Default: 150.
        /// </summary>
        public int AppearDurationMs { get; set; } = 150;

        /// <summary>
        /// The size a new box starts at, in percent of its barcode's (it settles onto the barcode). Default: 108.
        /// </summary>
        public int AppearStartPercent { get; set; } = 108;

        /// <summary>
        /// The curve a new box settles on: 0 smoothstep, 1 linear, 2 ease-out quadratic, 3 ease-out cubic,
        /// 4 ease-out quintic. Default: 0.
        /// </summary>
        public int AppearCurve { get; set; } = 0;

        /// <summary>
        /// Corner radius of the AR boxes, in frame pixels (0: sharp). Default: 4.0.
        /// </summary>
        public float CornerRadius { get; set; } = 4.0f;

        // The settings below drive the AR tracker (bktrack, the same as on Android and iOS: bktrack.dll ships with the
        // SDK). Without it (a broken install) AR falls back to boxes keyed by barcode text, which ignores them.

        /// <summary>
        /// Move boxes with the camera by the gyroscope between frames. Desktop cameras have none: kept so a
        /// configuration carries over, no effect on Windows. Default: false.
        /// </summary>
        public bool UseGyroscope { get; set; } = false;

        /// <summary>
        /// Diagnostics: draw the camera motion the tracker measures (a 3 x 3 grid of arrows, dots carried by the
        /// motion, the motion and the time per frame as text). Default: false.
        /// </summary>
        public bool ShowSceneMotion { get; set; } = false;

        /// <summary>
        /// Hide the box of a barcode while it is outside the part of the frame the decoder reads (the region of
        /// interest; single-line and centre-only scanning: their line and centre); it stays tracked and selected.
        /// Default: true.
        /// </summary>
        public bool HideOutsideScanArea { get; set; } = true;

        /// <summary>
        /// Prototype: the decoder skips the codes the tracker holds steadily (read and confirmed, tracked, read in the
        /// last SkipRefreshMs), so it only looks for new codes. Default: false.
        /// </summary>
        public bool SkipTrackedRegions { get; set; } = false;

        /// <summary>SkipTrackedRegions: a held code is shown to the decoder again this long after its last read (ms). Default: 1500.</summary>
        public int SkipRefreshMs { get; set; } = 1500;

        /// <summary>
        /// SkipTrackedRegions: the decoder's maximum results count while skipping (a decode stops after this many);
        /// 0: AR's own, 200. Default: 0.
        /// </summary>
        public int SkipMaxResults { get; set; } = 0;

        /// <summary>
        /// SkipTrackedRegions: held codes are skipped only while the camera moves slower than this percent of the
        /// image's long side a frame. Default: 5.0.
        /// </summary>
        public float SkipMaxSpeedPercent { get; set; } = 5.0f;

        /// <summary>
        /// SkipTrackedRegions: a held code's look must have been confirmed in the last 300 ms also while the camera
        /// moves (off: only while it is still). Default: false.
        /// </summary>
        public bool SkipLookWhileMoving { get; set; } = false;

        /// <summary>Diagnostics (SkipTrackedRegions): a box the decoder skipped on its last frame is drawn a shade darker. Default: true.</summary>
        public bool ShowSkippedShade { get; set; } = true;

        /// <summary>
        /// A box hidden as lost (a fast move) is shown again only once the camera moves slower than this percent of
        /// the image's long side a frame (0: at once): after a fast move it would show where its code was a few frames
        /// ago and fly onto it. Default: 2.0.
        /// </summary>
        public float RevealMaxSpeedPercent { get; set; } = 2.0f;

        /// <summary>
        /// A tracked box is drawn ahead by its own velocity for the frame it is drawn on, at most this long (ms). On
        /// Windows the tracker runs on the frame drawn, so this applies only when it falls behind. Default: 120.
        /// </summary>
        public int PredictionMaxMs { get; set; } = 120;

        /// <summary>
        /// The time limit of one camera frame's decoding in AR mode (ms): when it is up, the frame gives the results
        /// read so far. 0: no limit. Not applied while a scan layout is set, nor outside AR mode (as on Android).
        /// Default: 400 (Android and iOS BarkoderArConfig.decodingTimeoutMs).
        /// </summary>
        public int DecodingTimeoutMs { get; set; } = 400;

        /// <summary>
        /// The decoder's maximum results count in AR mode: 200, or SkipMaxResults while SkipTrackedRegions is on
        /// (Android BarkoderArConfig.decoderMaxResults).
        /// </summary>
        internal int DecoderMaxResults => SkipTrackedRegions && SkipMaxResults > 0 ? SkipMaxResults : 200;

        /// <summary>The decoder's time limit a frame in AR mode: DecodingTimeoutMs, a negative one as 0 (no limit).</summary>
        internal int DecoderTimeoutMs => Math.Max(0, DecodingTimeoutMs);

        /// <summary>Accept a scan layout as soon as it is complete (scan layouts are not in the Windows native SDK yet). Default: false.</summary>
        public bool ScanLayoutAutoAccept { get; set; } = false;

        /// <summary>Draw a scan layout's text inside its box (scan layouts are not in the Windows native SDK yet). Default: true.</summary>
        public bool ScanLayoutTextInside { get; set; } = true;
    }
}
