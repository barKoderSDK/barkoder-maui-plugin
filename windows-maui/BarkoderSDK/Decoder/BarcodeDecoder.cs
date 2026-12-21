using BarkoderNET;
using Barkoder.Windows.Config;
using Barkoder.Windows.Models;
using System.Reflection;
using System.Text.Json;

using SdkDecoderType = Barkoder.Windows.Models.DecoderType;
using SdkDecodingSpeed = Barkoder.Windows.Models.DecodingSpeed;
using SdkFormattingType = Barkoder.Windows.Models.FormattingType;
using SdkPointF = Barkoder.Windows.Models.PointF;
using SdkFrameCandidate = Barkoder.Windows.Models.FrameCandidate;

namespace Barkoder.Windows.Decoder
{
    /// <summary>
    /// Barcode decoder that processes camera frames using the native BarkoderNET engine.
    /// </summary>
    internal class BarcodeDecoder : IDisposable
    {
        private BarkoderNET.Config? _nativeConfig;
        private readonly object _decodeLock = new();
        // The native config is changed (ApplyConfig, custom options, the region of interest) and freed (Dispose) only
        // between decodes: a decode reads it all the way through
        private readonly object _configLock = new();
        private bool _isDecoding;

        // What ApplyConfig set last on its own, so that a custom option the app set (center_only_scan, candidate_detect,
        // tight_1d_location) stays until the setting behind it changes
        private BarkoderRoiCenterMark? _appliedRoiCenterMark;
        private bool? _appliedFrameCandidates;
        private bool _appliedArTight1d;
        // The scan layout set last (null: none set on this native config yet)
        private string? _appliedScanLayout;
        // The region of interest set last (percent of the frame); BarkoderView maps the app's to the frame shown
        private (float Left, float Top, float Width, float Height)? _appliedRoi;
        private bool _isDisposed;
        private bool _matchApiValidated;

        // Frame candidates: read right after each decode, on the decoding thread (BarkoderNET keeps them per thread),
        // and kept for GetFrameCandidates. The decoder computes them with the custom option "candidate_detect" (they are
        // drawn then) and with the global auto boost.
        private volatile bool _frameCandidatesEnabled;
        private volatile SdkFrameCandidate[] _lastFrameCandidates = Array.Empty<SdkFrameCandidate>();

        // Performance tracking
        private int _decodeCount;
        private DateTime _lastDpsTime = DateTime.UtcNow;
        private double _currentDps;

        public double CurrentDps => _currentDps;

        /// <summary>
        /// Whether the native decoder has been initialized.
        /// </summary>
        public bool IsInitialized => _nativeConfig != null;

        /// <summary>
        /// Initialize the native decoder with a license key.
        /// Must be called before Decode(). Returns error message if license is invalid (SDK works in demo mode).
        /// </summary>
        public string? Initialize(string licenseKey)
        {
            lock (_configLock)
            {
                if (_nativeConfig != null)
                {
                    _nativeConfig.Dispose();
                    _nativeConfig = null;
                }

                var result = BarkoderNET.Config.InitializeWithLicenseKey(licenseKey);
                _nativeConfig = result.Configuration;
                _matchApiValidated = false;
                _appliedRoiCenterMark = null;
                _appliedFrameCandidates = null;
                _appliedArTight1d = false;
                _appliedScanLayout = null;
                _appliedRoi = null;
                // A new native config: the app's custom options are gone with the old one
                _appCustomOptions.Clear();
                _appCustomStringOptions.Clear();

                return result.Success ? null : result.ErrorMessage;
            }
        }

        /// <summary>
        /// Apply SDK DecoderConfig to the native BarkoderNET.Config.
        /// </summary>
        public void ApplyConfig(DecoderConfig decoderConfig, BarkoderConfig? barkoderConfig = null)
        {
            lock (_configLock)
                ApplyConfigLocked(decoderConfig, barkoderConfig);
        }

        private void ApplyConfigLocked(DecoderConfig decoderConfig, BarkoderConfig? barkoderConfig)
        {
            if (_nativeConfig == null)
                throw new InvalidOperationException("Decoder not initialized. Call Initialize() first.");

            // AR scanning (Android BarkoderARManager.applyARConfigDefaults), on the native config only: the AR overlay
            // needs every result in every frame (no duplicates withheld, no caching, all results, matching through
            // IsMatched), tight 1D locations, and no ID documents or Dotcode
            var ar = barkoderConfig != null && barkoderConfig.IsARScanningModeEnabled;

            var matchApisRequired = IsMatchApiRequired(decoderConfig);
            if (!EnsureMatchApisAvailable(matchApisRequired))
            {
                // Match APIs are not available and not required for this configuration.
                // Continue applying non-match settings to avoid startup-time crashes.
                System.Diagnostics.Debug.WriteLine("[Barkoder] Match APIs unavailable; continuing without MatchFilter/ReturnOnlyMatchedResults.");
            }

            // Enable/disable decoders
            var enabledDecoders = decoderConfig.GetEnabledDecoders();
            var nativeDecoders = new List<BarkoderNET.DecoderType>();
            foreach (var dt in enabledDecoders)
            {
                if (ar && (dt == SdkDecoderType.IDDocument || dt == SdkDecoderType.DotCode))
                    continue;
                var native = MapToNativeDecoderType(dt);
                if (native != null)
                    nativeDecoders.Add(native.Value);
            }
            System.Diagnostics.Debug.WriteLine($"[Barkoder] Enabling {nativeDecoders.Count} decoders: {string.Join(", ", nativeDecoders)}");
            _nativeConfig.SetEnabledDecoders(nativeDecoders);

            // Apply decoding speed
            _nativeConfig.DecodingSpeed = MapDecodingSpeed(decoderConfig.DecodingSpeed);

            // Apply formatting
            _nativeConfig.Formatting = MapFormatting(decoderConfig.Formatting);

            // Apply encoding (an empty one too: the app clears its charset)
            var charset = decoderConfig.EncodingCharacterSet ?? string.Empty;
            if (charset != (_nativeConfig.EncodingCharacterSet ?? string.Empty))
                _nativeConfig.EncodingCharacterSet = charset;

            // Apply max results
            _nativeConfig.MaximumResultsCount = ar ? barkoderConfig!.ARConfig.DecoderMaxResults : decoderConfig.MaximumResultsCount;

            // Apply misshaped 1D
            _nativeConfig.EnableMisshaped1D = decoderConfig.EnableMisshaped1D ? 1 : 0;

            // Apply UPC/EAN deblur
            _nativeConfig.UpcEanDeblur = decoderConfig.UpcEanDeblur ? 1 : 0;

            // Apply composite
            _nativeConfig.EnableComposite = decoderConfig.CompositeCodesEnabled ? 1 : 0;

            // Apply VIN restrictions
            _nativeConfig.EnableVINRestrictions = decoderConfig.EnableVINRestrictions ? 1 : 0;

            // Apply ROI center mark behavior through custom option.
            // POINT/CROSSHAIR enable center-only scanning; NONE disables it.
            // Only when the mark changed: a center_only_scan the app set itself (SetCustomOption) stays otherwise.
            var roiCenterMarkEnabled = decoderConfig.RoiCenterMark == BarkoderRoiCenterMark.Point ||
                                       decoderConfig.RoiCenterMark == BarkoderRoiCenterMark.Crosshair;
            if (_appliedRoiCenterMark != decoderConfig.RoiCenterMark)
            {
                try
                {
                    _nativeConfig.SetCustomOption("center_only_scan", roiCenterMarkEnabled ? 1 : 0);
                    _appliedRoiCenterMark = decoderConfig.RoiCenterMark;
                    System.Diagnostics.Debug.WriteLine(
                        $"[Barkoder] Applied center_only_scan={(roiCenterMarkEnabled ? 1 : 0)} (RoiCenterMark={decoderConfig.RoiCenterMark})");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] Failed to apply center_only_scan: {ex.Message}");
                }
            }

            // Apply match-filter settings when supported by the underlying BarkoderNET package.
            // Reflection keeps this wrapper compatible with older package versions.
            if (!SetNativeStringPropertyIfAvailable(_nativeConfig, "MatchFilter", decoderConfig.MatchFilter))
            {
                if (matchApisRequired)
                throw new MissingMemberException("BarkoderNET.Config.MatchFilter is required but not writable.");
                System.Diagnostics.Debug.WriteLine("[Barkoder] Skipping MatchFilter apply because native property is unavailable.");
            }

            LogNativePropertyValue(_nativeConfig, "MatchFilter");
            System.Diagnostics.Debug.WriteLine($"[Barkoder] Applied MatchFilter config: {decoderConfig.MatchFilter}");

            if (!SetNativeBoolPropertyIfAvailable(_nativeConfig, "ReturnOnlyMatchedResults", !ar && decoderConfig.ReturnOnlyMatchedResults))
            {
                if (matchApisRequired)
                throw new MissingMemberException("BarkoderNET.Config.ReturnOnlyMatchedResults is required but not writable as bool/int/nint.");
                System.Diagnostics.Debug.WriteLine("[Barkoder] Skipping ReturnOnlyMatchedResults apply because native property is unavailable.");
            }

            LogNativePropertyValue(_nativeConfig, "ReturnOnlyMatchedResults");
            System.Diagnostics.Debug.WriteLine($"[Barkoder] Applied ReturnOnlyMatchedResults config: {decoderConfig.ReturnOnlyMatchedResults}");

            // Apply duplicates delay
            _nativeConfig.DuplicatesDelayMs = ar ? 0 : decoderConfig.DuplicatesDelayMs;

            // Apply ROI from BarkoderConfig if provided
            if (barkoderConfig != null)
            {
                SetRegionOfInterestLocked(barkoderConfig.GetRegionOfInterest());
            }

            // Apply per-decoder configs
            ApplyPerDecoderConfigs(decoderConfig);

            // Apply global options from BarkoderConfig
            if (barkoderConfig != null)
            {
                SetGlobalOptionIfChanged(_nativeConfig, BKGlobalOption.SetMaximumThreads, barkoderConfig.ThreadsLimit);
                SetGlobalOptionIfChanged(_nativeConfig, BKGlobalOption.MulticodeCachingEnabled, !ar && barkoderConfig.MulticodeCachingEnabled ? 1 : 0);
                SetGlobalOptionIfChanged(_nativeConfig, BKGlobalOption.MulticodeCachingDuration, ar ? 0 : barkoderConfig.MulticodeCachingDuration);

                // Candidate detection, as Android's BarkoderConfig.setFrameCandidatesEnabled (only when the setting
                // changed: the app's own SetCustomOption("candidate_detect", ...) stays otherwise)
                if (_appliedFrameCandidates != barkoderConfig.FrameCandidatesEnabled)
                {
                    SetCustomOption(FrameCandidatesOption, barkoderConfig.FrameCandidatesEnabled ? 1 : 0);
                    _appliedFrameCandidates = barkoderConfig.FrameCandidatesEnabled;
                }
            }

            // Scan layouts: only when the layout changed (setting it again would start its labels over). A layout's
            // fields are read by OCR Text, which needs the OCR functionality on (as the SDK's image scan has it).
            var scanLayout = decoderConfig.ScanLayout ?? string.Empty;
            if (scanLayout != _appliedScanLayout)
            {
                try
                {
                    _nativeConfig.ScanLayout = scanLayout;
                    if (scanLayout.Length > 0)
                        _nativeConfig.SetCustomOption("enable_ocr_functionality", 1);
                    _appliedScanLayout = scanLayout;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] ScanLayout: {ex.Message}");
                }
            }

            // AR: tight 1D locations (boxes on the bars, not the quiet zones); off again when AR ends
            if (ar != _appliedArTight1d)
            {
                try
                {
                    _nativeConfig.SetCustomOption("tight_1d_location", ar ? 1 : 0);
                    _appliedArTight1d = ar;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] tight_1d_location: {ex.Message}");
                }
            }

            // Each frame's decoding stops after DecoderConfig.DecodingTimeoutMs; in AR mode without a scan layout after
            // ARConfig.DecodingTimeoutMs instead (Android applies the AR one to its per-frame config copy the same way).
            // The native Config.DecodingTimeoutMs (BarkoderNET 2.0.37; Android and iOS: Config.decodingTimeoutMs); a
            // negative one is 0, no limit.
            _nativeConfig.DecodingTimeoutMs = ar && scanLayout.Length == 0
                ? barkoderConfig!.ARConfig.DecoderTimeoutMs
                : Math.Max(0, decoderConfig.DecodingTimeoutMs);
        }

        /// <summary>
        /// The region of interest the decoder reads, in percent of the frame (BarkoderView maps the app's region, set
        /// on the view, to the part of the frame the view shows). Set only when it changed.
        /// </summary>
        public void SetRegionOfInterest((float Left, float Top, float Width, float Height) roi)
        {
            lock (_configLock)
                SetRegionOfInterestLocked(roi);
        }

        private void SetRegionOfInterestLocked((float Left, float Top, float Width, float Height) roi)
        {
            if (_nativeConfig == null || _appliedRoi == roi) return;
            _nativeConfig.RegionOfInterest = new BarkoderNET.Rect
            {
                Left = roi.Left,
                Top = roi.Top,
                Width = roi.Width,
                Height = roi.Height
            };
            _appliedRoi = roi;
        }

        /// <summary>The region of interest the decoder reads now, percent of the frame; null before the first.</summary>
        public (float Left, float Top, float Width, float Height)? AppliedRegionOfInterest
        {
            get
            {
                lock (_configLock) return _appliedRoi;
            }
        }

        private const string FrameCandidatesOption = "candidate_detect";

        // The app-wide options a BarkoderConfig sets (ThreadsLimit, multicode caching) are set only when the value to set
        // changed: one the app set itself (BarkoderGlobal.SetGlobalOption) stays until then. Process-wide, as the options.
        private static readonly object GlobalOptionsLock = new();
        private static readonly Dictionary<BKGlobalOption, int> AppliedGlobalOptions = new();

        internal static void SetGlobalOptionIfChanged(BarkoderNET.Config nativeConfig, BKGlobalOption option, int value)
        {
            lock (GlobalOptionsLock)
            {
                if (AppliedGlobalOptions.TryGetValue(option, out var applied) && applied == value)
                    return;
                nativeConfig.SetGlobalOption(option, value);
                AppliedGlobalOptions[option] = value;
            }
        }

        // The custom options the app set on this decoder (SetCustomOption / SetCustomOptionString), in order, for the
        // copies of its settings an image is decoded with (BarkoderView.DecodeImageAsync)
        private readonly List<(string Option, int Value)> _appCustomOptions = new();
        private readonly List<(string Option, string Value)> _appCustomStringOptions = new();

        /// <summary>The custom options the app set, in the order it set them (a copy).</summary>
        internal ((string Option, int Value)[] Ints, (string Option, string Value)[] Strings) AppCustomOptions
        {
            get
            {
                lock (_configLock) return (_appCustomOptions.ToArray(), _appCustomStringOptions.ToArray());
            }
        }

        /// <summary>
        /// Whether a match filter is set (Android BarkoderConfig.hasActiveMatchFilter: a filter that is not empty).
        /// </summary>
        internal static bool HasMatchFilter(string? matchFilter) => ParseMatchFilterItems(matchFilter ?? string.Empty).Length > 0;

        /// <summary>
        /// A native config for one image (BarkoderView.DecodeImageAsync), from the license key: the view's decoder
        /// settings as the camera's decoder has them outside AR, over the whole image (region of interest 0, 0, 100, 100)
        /// with up to 200 results, the image's rotation (DecoderConfig.FrameRotation), then the custom options the app
        /// set. Null when the native library gives no config. The caller disposes it.
        /// </summary>
        internal static BarkoderNET.Config? CreateImageConfig(BarkoderConfig config,
            ((string Option, int Value)[] Ints, (string Option, string Value)[] Strings) customOptions)
        {
            var nativeConfig = BarkoderNET.Config.InitializeWithLicenseKey(config.LicenseKey).Configuration;
            if (nativeConfig == null) return null;

            var decoderConfig = config.DecoderConfig;
            var nativeDecoders = new List<BarkoderNET.DecoderType>();
            foreach (var dt in decoderConfig.GetEnabledDecoders())
            {
                if (MapToNativeDecoderType(dt) is { } native)
                    nativeDecoders.Add(native);
            }
            nativeConfig.SetEnabledDecoders(nativeDecoders);
            nativeConfig.DecodingSpeed = MapDecodingSpeed(decoderConfig.DecodingSpeed);
            nativeConfig.Formatting = MapFormatting(decoderConfig.Formatting);
            if (!string.IsNullOrEmpty(decoderConfig.EncodingCharacterSet))
                nativeConfig.EncodingCharacterSet = decoderConfig.EncodingCharacterSet;
            nativeConfig.MaximumResultsCount = 200;
            nativeConfig.EnableMisshaped1D = decoderConfig.EnableMisshaped1D ? 1 : 0;
            nativeConfig.UpcEanDeblur = decoderConfig.UpcEanDeblur ? 1 : 0;
            nativeConfig.EnableComposite = decoderConfig.CompositeCodesEnabled ? 1 : 0;
            nativeConfig.EnableVINRestrictions = decoderConfig.EnableVINRestrictions ? 1 : 0;
            nativeConfig.DuplicatesDelayMs = decoderConfig.DuplicatesDelayMs;
            if (decoderConfig.RoiCenterMark is BarkoderRoiCenterMark.Point or BarkoderRoiCenterMark.Crosshair)
                nativeConfig.SetCustomOption("center_only_scan", 1);
            nativeConfig.MatchFilter = decoderConfig.MatchFilter ?? string.Empty;
            nativeConfig.ReturnOnlyMatchedResults = decoderConfig.ReturnOnlyMatchedResults;
            ApplyPerDecoderConfigs(nativeConfig, decoderConfig);
            nativeConfig.FrameRotation = decoderConfig.FrameRotation;
            nativeConfig.RegionOfInterest = new BarkoderNET.Rect { Left = 0, Top = 0, Width = 100, Height = 100 };
            ApplyScanLayout(nativeConfig, decoderConfig.ScanLayout);
            nativeConfig.DecodingTimeoutMs = Math.Max(0, decoderConfig.DecodingTimeoutMs);

            foreach (var (option, value) in customOptions.Ints)
            {
                try { nativeConfig.SetCustomOption(option, value); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Barkoder] Image custom option {option}: {ex.Message}"); }
            }
            foreach (var (option, value) in customOptions.Strings)
            {
                try { nativeConfig.SetCustomOptionString(option, value); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Barkoder] Image custom option {option}: {ex.Message}"); }
            }
            return nativeConfig;
        }

        /// <summary>
        /// A scan layout on a native config of its own (an image's): set with the OCR functionality its text fields are
        /// read with. Nothing for an empty layout.
        /// </summary>
        internal static void ApplyScanLayout(BarkoderNET.Config nativeConfig, string? scanLayout)
        {
            if (string.IsNullOrEmpty(scanLayout))
                return;
            try
            {
                nativeConfig.ScanLayout = scanLayout;
                nativeConfig.SetCustomOption("enable_ocr_functionality", 1);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] Image ScanLayout: {ex.Message}");
            }
        }

        private static bool IsMatchApiRequired(DecoderConfig decoderConfig)
        {
            if (decoderConfig.ReturnOnlyMatchedResults)
                return true;

            return ParseMatchFilterItems(decoderConfig.MatchFilter).Length > 0;
        }

        private bool EnsureMatchApisAvailable(bool strict)
        {
            if (_matchApiValidated || _nativeConfig == null)
                return true;

            var barkoderAsm = typeof(BarkoderNET.Config).Assembly;
            var barkoderAsmVersion = barkoderAsm.GetName().Version;
            System.Diagnostics.Debug.WriteLine(
                $"[Barkoder] BarkoderNET assembly loaded: {barkoderAsm.FullName}, Version={barkoderAsmVersion}, Location={barkoderAsm.Location}");

            var minRequiredVersion = new Version(1, 7, 3, 0);
            if (barkoderAsmVersion == null || barkoderAsmVersion < minRequiredVersion)
            {
                if (!strict)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Barkoder] Match APIs not available on loaded BarkoderNET version {barkoderAsmVersion}; strict mode is disabled.");
                    return false;
                }

                throw new MissingMemberException(
                    $"BarkoderNET.OCR 1.7.3+ is required for MatchFilter APIs. Loaded version: {barkoderAsmVersion}");
            }

            var configType = _nativeConfig.GetType();

            var matchFilterProp = configType.GetProperty("MatchFilter", BindingFlags.Public | BindingFlags.Instance);
            if (matchFilterProp == null || !matchFilterProp.CanWrite)
            {
                if (!strict)
                {
                    System.Diagnostics.Debug.WriteLine("[Barkoder] MatchFilter property missing in native config; strict mode is disabled.");
                    return false;
                }
                throw new MissingMemberException("BarkoderNET.Config.MatchFilter is missing. Use BarkoderNET.OCR 1.7.3+.");
            }

            bool matchFilterTypeSupported =
                matchFilterProp.PropertyType == typeof(string) ||
                matchFilterProp.PropertyType == typeof(string[]) ||
                matchFilterProp.PropertyType == typeof(List<string>) ||
                typeof(IEnumerable<string>).IsAssignableFrom(matchFilterProp.PropertyType);

            if (!matchFilterTypeSupported)
            {
                if (!strict)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Barkoder] MatchFilter property has unsupported type '{matchFilterProp.PropertyType.FullName}'; strict mode is disabled.");
                    return false;
                }
                throw new MissingMemberException($"BarkoderNET.Config.MatchFilter has unsupported type '{matchFilterProp.PropertyType.FullName}'.");
            }

            System.Diagnostics.Debug.WriteLine(
                $"[Barkoder] Match API Config.MatchFilter property type: {matchFilterProp.PropertyType.FullName}");

            var returnOnlyMatchedProp = configType.GetProperty("ReturnOnlyMatchedResults", BindingFlags.Public | BindingFlags.Instance);
            if (returnOnlyMatchedProp == null || !returnOnlyMatchedProp.CanWrite)
            {
                if (!strict)
                {
                    System.Diagnostics.Debug.WriteLine("[Barkoder] ReturnOnlyMatchedResults property missing in native config; strict mode is disabled.");
                    return false;
                }
                throw new MissingMemberException("BarkoderNET.Config.ReturnOnlyMatchedResults is missing. Use BarkoderNET.OCR 1.7.3+.");
            }

            bool returnTypeSupported =
                returnOnlyMatchedProp.PropertyType == typeof(bool) ||
                returnOnlyMatchedProp.PropertyType == typeof(int) ||
                returnOnlyMatchedProp.PropertyType == typeof(nint);

            if (!returnTypeSupported)
            {
                if (!strict)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Barkoder] ReturnOnlyMatchedResults property has unsupported type '{returnOnlyMatchedProp.PropertyType.FullName}'; strict mode is disabled.");
                    return false;
                }
                throw new MissingMemberException($"BarkoderNET.Config.ReturnOnlyMatchedResults has unsupported type '{returnOnlyMatchedProp.PropertyType.FullName}'.");
            }

            System.Diagnostics.Debug.WriteLine(
                $"[Barkoder] Match API Config.ReturnOnlyMatchedResults property type: {returnOnlyMatchedProp.PropertyType.FullName}");

            var isMatchedProp = typeof(BaseResult).GetProperty("IsMatched", BindingFlags.Public | BindingFlags.Instance);
            if (isMatchedProp == null || !isMatchedProp.CanRead)
            {
                if (!strict)
                {
                    System.Diagnostics.Debug.WriteLine("[Barkoder] BaseResult.IsMatched is missing; strict mode is disabled.");
                    return false;
                }
                throw new MissingMemberException("BarkoderNET.BaseResult.IsMatched is missing. Use BarkoderNET.OCR 1.7.3+.");
            }

            System.Diagnostics.Debug.WriteLine(
                $"[Barkoder] Match API BaseResult.IsMatched property type: {isMatchedProp.PropertyType.FullName}");

            _matchApiValidated = true;
            return true;
        }

        private static void LogNativePropertyValue(object target, string propertyName)
        {
            try
            {
                var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
                if (prop == null)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] Native property '{propertyName}' not found for read-back.");
                    return;
                }

                var value = prop.GetValue(target);
                string printable = value switch
                {
                    null => "<null>",
                    string s => s,
                    IEnumerable<string> seq => "[" + string.Join(", ", seq) + "]",
                    _ => value.ToString() ?? "<null>"
                };

                System.Diagnostics.Debug.WriteLine(
                    $"[Barkoder] Native property '{propertyName}' applied value: {printable} (Type={prop.PropertyType.FullName})");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] Failed reading native property '{propertyName}': {ex.Message}");
            }
        }

        private static bool SetNativeStringPropertyIfAvailable(object target, string propertyName, string value)
        {
            var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null || !prop.CanWrite)
                return false;

            var text = value ?? string.Empty;

            // Most common case.
            if (prop.PropertyType == typeof(string))
            {
                prop.SetValue(target, text);
                return true;
            }

            // Newer native builds may expose MatchFilter as a string collection.
            var items = ParseMatchFilterItems(text);

            if (prop.PropertyType == typeof(string[]))
            {
                prop.SetValue(target, items);
                return true;
            }

            if (prop.PropertyType == typeof(List<string>))
            {
                prop.SetValue(target, items.ToList());
                return true;
            }

            // Try interface assignment if the concrete type accepts IEnumerable<string>/ICollection<string>.
            if (typeof(IEnumerable<string>).IsAssignableFrom(prop.PropertyType))
            {
                prop.SetValue(target, items);
                return true;
            }

            return false;
        }

        private static string[] ParseMatchFilterItems(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return Array.Empty<string>();

            // Expected format: JSON array (e.g. ["978...","123..."]).
            try
            {
                var parsed = JsonSerializer.Deserialize<string[]>(raw);
                if (parsed != null)
                    return parsed.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            }
            catch
            {
                // Fall back to delimiter-based parse.
            }

            var trimmed = raw.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
                trimmed = trimmed[1..^1];

            return trimmed
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim().Trim('"', '\''))
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();
        }

        private static bool SetNativeBoolPropertyIfAvailable(object target, string propertyName, bool value)
        {
            var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (prop == null || !prop.CanWrite)
                return false;

            if (prop.PropertyType == typeof(bool))
            {
                prop.SetValue(target, value);
                return true;
            }

            if (prop.PropertyType == typeof(int))
            {
                prop.SetValue(target, value ? 1 : 0);
                return true;
            }

            if (prop.PropertyType == typeof(nint))
            {
                prop.SetValue(target, (nint)(value ? 1 : 0));
                return true;
            }

            return false;
        }

        /// <summary>
        /// Attempt to decode barcodes from a BGRA8 camera frame.
        /// Returns null if no barcode found or if already busy decoding.
        /// </summary>
        public BarcodeResult[]? Decode(byte[] bgra8Data, int width, int height) => Decode(bgra8Data, width, height, null);

        private long _framesDecoded, _resultsRead;

        /// <summary>Diagnostics: frames decoded and results read since the decoder was made.</summary>
        internal (long Frames, long Results) DecodeCounts => (Interlocked.Read(ref _framesDecoded), Interlocked.Read(ref _resultsRead));

        /// <summary>
        /// The same, leaving out the given regions (4 corners each, x0 y0 ... x3 y3 in frame pixels: codes the AR tracker
        /// holds; the decoder reads no region and returns no result they cover above skip_locations_cover percent).
        /// </summary>
        public BarcodeResult[]? Decode(byte[] bgra8Data, int width, int height, IReadOnlyList<float[]>? skipRegions)
        {
            if (_nativeConfig == null) return null;

            // Skip if already decoding (non-blocking)
            if (_isDecoding) return null;

            lock (_decodeLock)
            {
                if (_isDecoding) return null;
                _isDecoding = true;
            }

            try
            {
                // Track DPS
                _decodeCount++;
                var now = DateTime.UtcNow;
                var elapsed = (now - _lastDpsTime).TotalSeconds;
                if (elapsed >= 1.0)
                {
                    _currentDps = _decodeCount / elapsed;
                    _decodeCount = 0;
                    _lastDpsTime = now;
                }

                List<BaseResult>? nativeResults;
                lock (_configLock)
                {
                    if (_nativeConfig == null) return null;
                    if (skipRegions is { Count: > 0 })
                    {
                        var skip = skipRegions.Where(q => q != null && q.Length >= 8).Select(q => new BarkoderNET.BKLocation(
                            new BKPoint(q[0], q[1], 1, true), new BKPoint(q[2], q[3], 1, true),
                            new BKPoint(q[4], q[5], 1, true), new BKPoint(q[6], q[7], 1, true))).ToList();
                        nativeResults = BarkoderNET.Barkoder.DecodeImageMemory(
                            _nativeConfig, bgra8Data, width, height, BKColorFormat.BGRA, skip);
                    }
                    else
                    {
                        nativeResults = BarkoderNET.Barkoder.DecodeImageMemory(
                            _nativeConfig, bgra8Data, width, height, BKColorFormat.BGRA);
                    }

                    // Thread-local in the native library: read on this thread, right after the decode
                    CaptureFrameCandidates();
                }

                Interlocked.Increment(ref _framesDecoded);
                if (nativeResults == null || nativeResults.Count == 0) return Array.Empty<BarcodeResult>();
                Interlocked.Add(ref _resultsRead, nativeResults.Count);

                // Suppress GC finalizer to prevent native crash in Result_Destroy
                foreach (var nr in nativeResults)
                    GC.SuppressFinalize(nr);

                var results = nativeResults.Select(MapFromNativeResult).ToArray();

                return results;
            }
            finally
            {
                lock (_decodeLock)
                {
                    _isDecoding = false;
                }
            }
        }

        /// <summary>
        /// The candidates the decoder found in the last decoded frame: computed with candidate detection
        /// (BarkoderConfig.FrameCandidatesEnabled) or auto boost on, empty otherwise. Never null.
        /// </summary>
        public SdkFrameCandidate[] GetFrameCandidates() => (SdkFrameCandidate[])_lastFrameCandidates.Clone();

        /// <summary>
        /// Whether candidate detection (custom option "candidate_detect") is on: the candidates are drawn then.
        /// </summary>
        public bool FrameCandidatesShown => _frameCandidatesEnabled;

        /// <summary>
        /// Forget the last frame's candidates (scanning paused or stopped, a frozen image).
        /// </summary>
        public void ClearFrameCandidates() => _lastFrameCandidates = Array.Empty<SdkFrameCandidate>();

        private void CaptureFrameCandidates()
        {
            try
            {
                var native = BarkoderNET.Barkoder.GetFrameCandidates();
                _lastFrameCandidates = native == null || native.Length == 0
                    ? Array.Empty<SdkFrameCandidate>()
                    : native.Where(c => c != null).Select(MapFrameCandidate).ToArray();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] GetFrameCandidates failed: {ex.Message}");
                _lastFrameCandidates = Array.Empty<SdkFrameCandidate>();
            }
        }

        private static SdkFrameCandidate MapFrameCandidate(BarkoderNET.FrameCandidate c) => new SdkFrameCandidate
        {
            Id = c.Id,
            Points = c.Points?.Select(p => new SdkPointF(p.X, p.Y)).ToArray() ?? Array.Empty<SdkPointF>(),
            State = c.State,
            AgeMs = c.AgeMs,
            Frames = c.Frames,
            Score = c.Score,
            SymbologyClass = c.SymbologyClass,
            ClassProb = c.ClassProb?.ToArray() ?? Array.Empty<float>(),
            DpmProb = c.DpmProb
        };

        /// <summary>
        /// Decode barcodes from raw grayscale (luminance) data.
        /// </summary>
        public BarcodeResult[]? DecodeGrayscale(byte[] grayscale, int width, int height)
        {
            if (_nativeConfig == null) return null;

            // Under the config lock, as Decode: a config change on another thread replaces the native config
            List<BaseResult>? nativeResults;
            lock (_configLock)
            {
                if (_nativeConfig == null) return null;
                nativeResults = BarkoderNET.Barkoder.DecodeImageMemory(
                    _nativeConfig, grayscale, width, height, BKColorFormat.Grayscale);
            }

            if (nativeResults == null || nativeResults.Count == 0) return null;

            // Suppress GC finalizer to prevent native crash in Result_Destroy
            foreach (var nr in nativeResults)
                GC.SuppressFinalize(nr);

            var results = nativeResults.Select(MapFromNativeResult).ToArray();

            return results;
        }

        /// <summary>
        /// Get the native BarkoderNET library version.
        /// </summary>
        public static string GetLibVersion() => BarkoderNET.Barkoder.GetLibVersion();

        /// <summary>
        /// Check if the native decoder is currently busy.
        /// </summary>
        public static bool IsDecoderBusy() => BarkoderNET.Barkoder.IsDecoderBusy();

        /// <summary>
        /// Check if a string is VIN compliant.
        /// </summary>
        public static bool IsStringVINCompliant(string vinString, int checkLevel = 1)
            => BarkoderNET.Barkoder.IsStringVINCompliant(vinString, checkLevel);

        // ---- Scan layouts ----

        /// <summary>
        /// Checks a scan layout without setting it: empty when the native library can use it (an empty layout is
        /// valid: none), else what is wrong with it.
        /// </summary>
        public static string CheckScanLayout(string? layout) =>
            BarkoderNET.Config.CheckScanLayout(layout ?? string.Empty) ?? string.Empty;

        /// <summary>
        /// Forgets everything the frames collected of their labels: the next frame starts anew. Between decodes (it
        /// waits for one being read).
        /// </summary>
        public void ResetScanLayout()
        {
            lock (_configLock)
            {
                if (_nativeConfig == null) return;
                try { _nativeConfig.ResetScanLayout(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Barkoder] ResetScanLayout: {ex.Message}"); }
            }
        }

        /// <summary>
        /// Tracked anchor: where the anchor barcode of the label being collected is in the next frame decoded (its
        /// corners x0, y0 .. x3, y3 in that frame's pixels, in the order of the anchor's location), for a frame that
        /// may not decode it. Used by the next frame only. An empty text clears a hint not taken yet; a text without
        /// 8 corners is ignored.
        /// </summary>
        public void SetScanLayoutAnchor(string? text, float[]? corners)
        {
            bool hasText = !string.IsNullOrEmpty(text);
            if (hasText && corners is not { Length: >= 8 })
                return;
            lock (_configLock)
            {
                if (_nativeConfig == null) return;
                try
                {
                    _nativeConfig.SetScanLayoutAnchor(hasText ? text! : string.Empty,
                        hasText ? corners!.Take(8).ToArray() : new float[8]);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Barkoder] SetScanLayoutAnchor: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// For tools such as a layout editor: reads a BGRA8 image <paramref name="frames"/> times (1 to 10) with
        /// <paramref name="layout"/> and gives back the layout pass's JSON report; an empty layout reads every text line
        /// around the barcodes. On a native config of the image's own (as DecodeImageAsync's: the view's decoder
        /// settings over the whole image, with OCR), so the camera's is not touched. Empty when it can't run.
        /// </summary>
        internal static string AnalyzeScanLayout(BarkoderConfig config,
            ((string Option, int Value)[] Ints, (string Option, string Value)[] Strings) customOptions,
            byte[] bgra8Data, int width, int height, string? layout, int frames)
        {
            using var nativeConfig = CreateImageConfig(config, customOptions);
            if (nativeConfig == null)
                return string.Empty;
            nativeConfig.SetCustomOption("enable_ocr_functionality", 1);
            return BarkoderNET.Barkoder.AnalyzeScanLayout(nativeConfig, bgra8Data, width, height, BKColorFormat.BGRA,
                layout ?? string.Empty, Math.Clamp(frames, 1, 10)) ?? string.Empty;
        }

        /// <summary>
        /// Get the device ID from the native decoder (for licensing).
        /// </summary>
        public string? GetDeviceId() => _nativeConfig != null ? BarkoderNET.Config.GetDeviceId() : null;

        /// <summary>
        /// Get license info string.
        /// </summary>
        public string? GetLicenseInfo() => _nativeConfig != null ? BarkoderNET.Config.GetLicenseInfo() : null;

        /// <summary>
        /// Get license error message if any.
        /// </summary>
        public string? GetLicenseErrorMessage() => _nativeConfig != null ? BarkoderNET.Config.GetLicenseErrorMessage() : null;

        /// <summary>
        /// Set a custom native option by name.
        /// </summary>
        public int SetCustomOption(string option, int value)
        {
            lock (_configLock)
            {
                if (_nativeConfig == null)
                    throw new InvalidOperationException("Decoder not initialized.");
                var result = _nativeConfig.SetCustomOption(option, value);
                if (option == FrameCandidatesOption)
                    _frameCandidatesEnabled = value != 0;
                return result;
            }
        }

        /// <summary>
        /// Set a custom native option that takes a string value.
        /// </summary>
        public int SetCustomOptionString(string option, string value)
        {
            lock (_configLock)
            {
                if (_nativeConfig == null)
                    throw new InvalidOperationException("Decoder not initialized.");
                return _nativeConfig.SetCustomOptionString(option, value ?? string.Empty);
            }
        }

        /// <summary>
        /// A custom option the app sets (BarkoderView.SetCustomOption): set, and kept for the image decodes' copies of
        /// the settings.
        /// </summary>
        internal int SetAppCustomOption(string option, int value)
        {
            lock (_configLock)
            {
                var result = SetCustomOption(option, value);
                _appCustomOptions.RemoveAll(o => o.Option == option);
                _appCustomOptions.Add((option, value));
                return result;
            }
        }

        /// <summary>A text custom option the app sets (BarkoderView.SetCustomOptionString), as SetAppCustomOption.</summary>
        internal int SetAppCustomOptionString(string option, string value)
        {
            lock (_configLock)
            {
                var result = SetCustomOptionString(option, value);
                _appCustomStringOptions.RemoveAll(o => o.Option == option);
                _appCustomStringOptions.Add((option, value ?? string.Empty));
                return result;
            }
        }

        /// <summary>
        /// Get the string value of a custom native option.
        /// </summary>
        public string GetCustomOptionString(string option)
        {
            lock (_configLock)
            {
                if (_nativeConfig == null)
                    throw new InvalidOperationException("Decoder not initialized.");
                return _nativeConfig.GetCustomOptionString(option) ?? string.Empty;
            }
        }

        /// <summary>
        /// Get a custom native option by name.
        /// </summary>
        public int GetCustomOption(string option)
        {
            lock (_configLock)
            {
                if (_nativeConfig == null)
                    throw new InvalidOperationException("Decoder not initialized.");
                return _nativeConfig.GetCustomOption(option);
            }
        }

        public void Dispose()
        {
            lock (_configLock)
            {
                if (!_isDisposed)
                {
                    _isDisposed = true;
                    _nativeConfig?.Dispose();
                    _nativeConfig = null;
                }
            }
        }

        // --- Mapping helpers ---

        internal static BarcodeResult MapFromNativeResult(BaseResult nr)
        {
            var result = new BarcodeResult
            {
                TextualData = nr.TextualData ?? "",
                BarcodeTypeName = nr.BarcodeTypeName ?? "",
                Extra = new Dictionary<string, string>()
            };

            // A scan layout's result has no decoder type of its own (BarkoderNET.DecoderType has no Layout)
            try
            {
                result.BarcodeType = nr.BarcodeType == BarkoderNET.BarcodeType.Layout
                    ? SdkDecoderType.Layout
                    : MapFromNativeDecoderType(nr.DecoderType);
            }
            catch { }
            // 0 .. 1 for OCR Text and Layout results, 0 for barcodes
            try { result.Confidence = nr.Confidence; } catch { }
            try { result.IsGS1 = nr.IsGS1; } catch { }
            try { result.HasLinkage = nr.HasLinkage; } catch { }
            try { result.IsCached = nr.IsCached; } catch { }
            try { result.TimestampMs = nr.TimestampMs; } catch { }
            try { result.BinaryData = nr.BinaryData; } catch { }
            try { result.CharacterSet = nr.CharacterSet ?? ""; } catch { }

            // Match-filter state may not exist on older BarkoderNET builds.
            try
            {
                var isMatchedProp = nr.GetType().GetProperty("IsMatched");
                if (isMatchedProp != null)
                {
                    var raw = isMatchedProp.GetValue(nr);
                    if (raw is bool b)
                        result.IsMatched = b;
                    else if (raw is int i)
                        result.IsMatched = i != 0;
                    else if (raw is long l)
                        result.IsMatched = l != 0;
                    else if (raw is string s && bool.TryParse(s, out var parsed))
                        result.IsMatched = parsed;
                }
            }
            catch { }

            // Extra data (GS1, ID document fields, etc.)
            try
            {
                var extra = nr.GetExtraData();
                if (extra != null)
                {
                    result.Extra = extra;

                    // Fallback for older/native variants that expose match state via extras.
                    if (!result.IsMatched)
                    {
                        if (extra.TryGetValue("isMatched", out var matched) ||
                            extra.TryGetValue("matched", out matched) ||
                            extra.TryGetValue("is_matched", out matched))
                        {
                            if (bool.TryParse(matched, out var matchedBool))
                                result.IsMatched = matchedBool;
                            else if (int.TryParse(matched, out var matchedInt))
                                result.IsMatched = matchedInt != 0;
                        }

                        if (!result.IsMatched)
                        {
                            foreach (var kv in extra)
                            {
                                if (kv.Key.IndexOf("match", StringComparison.OrdinalIgnoreCase) < 0)
                                    continue;

                                var value = kv.Value;
                                if (bool.TryParse(value, out var boolVal))
                                {
                                    result.IsMatched = boolVal;
                                    break;
                                }

                                if (int.TryParse(value, out var intVal))
                                {
                                    result.IsMatched = intVal != 0;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            // Location — BKPoint[4] corners (available since BarkoderNET 1.7.1)
            try
            {
                var loc = nr.Location;
                if (loc != null && loc.Length >= 4)
                {
                    result.Location = new BarcodeLocation(
                        new SdkPointF(loc[0].X, loc[0].Y),
                        new SdkPointF(loc[1].X, loc[1].Y),
                        new SdkPointF(loc[2].X, loc[2].Y),
                        new SdkPointF(loc[3].X, loc[3].Y));

                    // Center from corners
                    result.LocationCenter = new SdkPointF(
                        (loc[0].X + loc[1].X + loc[2].X + loc[3].X) / 4f,
                        (loc[0].Y + loc[1].Y + loc[2].Y + loc[3].Y) / 4f);
                }
            }
            catch { }

            // MRZ zone locations — use native GetLocationsFromExtras (available since BarkoderNET.OCR 1.7.2)
            try
            {
                var nativeLocations = nr.GetLocationsFromExtras();
                if (nativeLocations != null && nativeLocations.Count > 0)
                {
                    result.MrzLocations = new List<(string, BarcodeLocation)>();
                    foreach (var bkLoc in nativeLocations)
                    {
                        if (bkLoc.Points != null && bkLoc.Points.Length >= 4)
                        {
                            var sdkLoc = new BarcodeLocation(
                                new SdkPointF(bkLoc.Points[0].X, bkLoc.Points[0].Y),
                                new SdkPointF(bkLoc.Points[1].X, bkLoc.Points[1].Y),
                                new SdkPointF(bkLoc.Points[2].X, bkLoc.Points[2].Y),
                                new SdkPointF(bkLoc.Points[3].X, bkLoc.Points[3].Y));
                            result.MrzLocations.Add((bkLoc.LocationName ?? "", sdkLoc));
                        }
                    }
                }
            }
            catch { }

            return result;
        }

        internal static BarkoderNET.DecoderType? MapToNativeDecoderType(SdkDecoderType type) => type switch
        {
            SdkDecoderType.Aztec => BarkoderNET.DecoderType.Aztec,
            SdkDecoderType.AztecCompact => BarkoderNET.DecoderType.AztecCompact,
            SdkDecoderType.QR => BarkoderNET.DecoderType.QR,
            SdkDecoderType.QRMicro => BarkoderNET.DecoderType.QRMicro,
            SdkDecoderType.Code128 => BarkoderNET.DecoderType.Code128,
            SdkDecoderType.Code93 => BarkoderNET.DecoderType.Code93,
            SdkDecoderType.Code39 => BarkoderNET.DecoderType.Code39,
            SdkDecoderType.Codabar => BarkoderNET.DecoderType.Codabar,
            SdkDecoderType.Code11 => BarkoderNET.DecoderType.Code11,
            SdkDecoderType.Msi => BarkoderNET.DecoderType.Msi,
            SdkDecoderType.UPCa => BarkoderNET.DecoderType.UpcA,
            SdkDecoderType.UPCe => BarkoderNET.DecoderType.UpcE,
            SdkDecoderType.UPCe1 => BarkoderNET.DecoderType.UpcE1,
            SdkDecoderType.EAN13 => BarkoderNET.DecoderType.Ean13,
            SdkDecoderType.EAN8 => BarkoderNET.DecoderType.Ean8,
            SdkDecoderType.PDF417 => BarkoderNET.DecoderType.PDF417,
            SdkDecoderType.PDF417Micro => BarkoderNET.DecoderType.PDF417Micro,
            SdkDecoderType.DataMatrix => BarkoderNET.DecoderType.Datamatrix,
            SdkDecoderType.Code25 => BarkoderNET.DecoderType.Code25,
            SdkDecoderType.Interleaved2of5 => BarkoderNET.DecoderType.Interleaved25,
            SdkDecoderType.ITF14 => BarkoderNET.DecoderType.ITF14,
            SdkDecoderType.IATA25 => BarkoderNET.DecoderType.IATA25,
            SdkDecoderType.Matrix25 => BarkoderNET.DecoderType.Matrix25,
            SdkDecoderType.Datalogic25 => BarkoderNET.DecoderType.Datalogic25,
            SdkDecoderType.COOP25 => BarkoderNET.DecoderType.COOP25,
            SdkDecoderType.Code32 => BarkoderNET.DecoderType.Code32,
            SdkDecoderType.Telepen => BarkoderNET.DecoderType.Telepen,
            SdkDecoderType.DotCode => BarkoderNET.DecoderType.Dotcode,
            SdkDecoderType.IDDocument => BarkoderNET.DecoderType.IDDocument,
            SdkDecoderType.Databar14 => BarkoderNET.DecoderType.Databar14,
            SdkDecoderType.DatabarLimited => BarkoderNET.DecoderType.DatabarLimited,
            SdkDecoderType.DatabarExpanded => BarkoderNET.DecoderType.DatabarExpanded,
            SdkDecoderType.PostalIMB => BarkoderNET.DecoderType.PostalIMB,
            SdkDecoderType.Postnet => BarkoderNET.DecoderType.Postnet,
            SdkDecoderType.Planet => BarkoderNET.DecoderType.Planet,
            SdkDecoderType.AustralianPost => BarkoderNET.DecoderType.AustralianPost,
            SdkDecoderType.RoyalMail => BarkoderNET.DecoderType.RoyalMail,
            SdkDecoderType.KIX => BarkoderNET.DecoderType.KIX,
            SdkDecoderType.JapanesePost => BarkoderNET.DecoderType.JapanesePost,
            SdkDecoderType.MaxiCode => BarkoderNET.DecoderType.MaxiCode,
            SdkDecoderType.OCRText => BarkoderNET.DecoderType.OCRText,
            SdkDecoderType.RMQR => BarkoderNET.DecoderType.RMQR,
            SdkDecoderType.Pharmacode => BarkoderNET.DecoderType.Pharmacode,
            SdkDecoderType.PharmacodeTwoTrack => BarkoderNET.DecoderType.PharmacodeTwoTrack,
            SdkDecoderType.UPU4State => BarkoderNET.DecoderType.UPU4State,
            SdkDecoderType.CanadaPost => BarkoderNET.DecoderType.CanadaPost,
            SdkDecoderType.HanXin => BarkoderNET.DecoderType.HanXin,
            SdkDecoderType.Mailmark => BarkoderNET.DecoderType.Mailmark,
            SdkDecoderType.CEPNet => BarkoderNET.DecoderType.CEPNet,
            _ => null
        };

        internal static SdkDecoderType MapFromNativeDecoderType(BarkoderNET.DecoderType type) => type switch
        {
            BarkoderNET.DecoderType.Aztec => SdkDecoderType.Aztec,
            BarkoderNET.DecoderType.AztecCompact => SdkDecoderType.AztecCompact,
            BarkoderNET.DecoderType.QR => SdkDecoderType.QR,
            BarkoderNET.DecoderType.QRMicro => SdkDecoderType.QRMicro,
            BarkoderNET.DecoderType.Code128 => SdkDecoderType.Code128,
            BarkoderNET.DecoderType.Code93 => SdkDecoderType.Code93,
            BarkoderNET.DecoderType.Code39 => SdkDecoderType.Code39,
            BarkoderNET.DecoderType.Codabar => SdkDecoderType.Codabar,
            BarkoderNET.DecoderType.Code11 => SdkDecoderType.Code11,
            BarkoderNET.DecoderType.Msi => SdkDecoderType.Msi,
            BarkoderNET.DecoderType.UpcA => SdkDecoderType.UPCa,
            BarkoderNET.DecoderType.UpcE => SdkDecoderType.UPCe,
            BarkoderNET.DecoderType.UpcE1 => SdkDecoderType.UPCe1,
            BarkoderNET.DecoderType.Ean13 => SdkDecoderType.EAN13,
            BarkoderNET.DecoderType.Ean8 => SdkDecoderType.EAN8,
            BarkoderNET.DecoderType.PDF417 => SdkDecoderType.PDF417,
            BarkoderNET.DecoderType.PDF417Micro => SdkDecoderType.PDF417Micro,
            BarkoderNET.DecoderType.Datamatrix => SdkDecoderType.DataMatrix,
            BarkoderNET.DecoderType.Code25 => SdkDecoderType.Code25,
            BarkoderNET.DecoderType.Interleaved25 => SdkDecoderType.Interleaved2of5,
            BarkoderNET.DecoderType.ITF14 => SdkDecoderType.ITF14,
            BarkoderNET.DecoderType.IATA25 => SdkDecoderType.IATA25,
            BarkoderNET.DecoderType.Matrix25 => SdkDecoderType.Matrix25,
            BarkoderNET.DecoderType.Datalogic25 => SdkDecoderType.Datalogic25,
            BarkoderNET.DecoderType.COOP25 => SdkDecoderType.COOP25,
            BarkoderNET.DecoderType.Code32 => SdkDecoderType.Code32,
            BarkoderNET.DecoderType.Telepen => SdkDecoderType.Telepen,
            BarkoderNET.DecoderType.Dotcode => SdkDecoderType.DotCode,
            BarkoderNET.DecoderType.IDDocument => SdkDecoderType.IDDocument,
            BarkoderNET.DecoderType.Databar14 => SdkDecoderType.Databar14,
            BarkoderNET.DecoderType.DatabarLimited => SdkDecoderType.DatabarLimited,
            BarkoderNET.DecoderType.DatabarExpanded => SdkDecoderType.DatabarExpanded,
            BarkoderNET.DecoderType.PostalIMB => SdkDecoderType.PostalIMB,
            BarkoderNET.DecoderType.Postnet => SdkDecoderType.Postnet,
            BarkoderNET.DecoderType.Planet => SdkDecoderType.Planet,
            BarkoderNET.DecoderType.AustralianPost => SdkDecoderType.AustralianPost,
            BarkoderNET.DecoderType.RoyalMail => SdkDecoderType.RoyalMail,
            BarkoderNET.DecoderType.KIX => SdkDecoderType.KIX,
            BarkoderNET.DecoderType.JapanesePost => SdkDecoderType.JapanesePost,
            BarkoderNET.DecoderType.MaxiCode => SdkDecoderType.MaxiCode,
            BarkoderNET.DecoderType.OCRText => SdkDecoderType.OCRText,
            BarkoderNET.DecoderType.RMQR => SdkDecoderType.RMQR,
            BarkoderNET.DecoderType.Pharmacode => SdkDecoderType.Pharmacode,
            BarkoderNET.DecoderType.PharmacodeTwoTrack => SdkDecoderType.PharmacodeTwoTrack,
            BarkoderNET.DecoderType.UPU4State => SdkDecoderType.UPU4State,
            BarkoderNET.DecoderType.CanadaPost => SdkDecoderType.CanadaPost,
            BarkoderNET.DecoderType.HanXin => SdkDecoderType.HanXin,
            BarkoderNET.DecoderType.Mailmark => SdkDecoderType.Mailmark,
            BarkoderNET.DecoderType.CEPNet => SdkDecoderType.CEPNet,
            _ => SdkDecoderType.QR
        };

        internal static BarkoderNET.DecodingSpeed MapDecodingSpeed(SdkDecodingSpeed speed) => speed switch
        {
            SdkDecodingSpeed.Fast => BarkoderNET.DecodingSpeed.Fast,
            SdkDecodingSpeed.Normal => BarkoderNET.DecodingSpeed.Normal,
            SdkDecodingSpeed.Slow => BarkoderNET.DecodingSpeed.Slow,
            SdkDecodingSpeed.Rigorous => BarkoderNET.DecodingSpeed.Rigorous,
            _ => BarkoderNET.DecodingSpeed.Normal
        };

        internal static BarkoderNET.Formatting MapFormatting(SdkFormattingType formatting) => formatting switch
        {
            SdkFormattingType.Disabled => BarkoderNET.Formatting.Disabled,
            SdkFormattingType.Automatic => BarkoderNET.Formatting.Automatic,
            SdkFormattingType.GS1 => BarkoderNET.Formatting.GS1,
            SdkFormattingType.AAMVA => BarkoderNET.Formatting.AAMVA,
            SdkFormattingType.SADL => BarkoderNET.Formatting.SADL,
            SdkFormattingType.BCBP => BarkoderNET.Formatting.BCBP,
            _ => BarkoderNET.Formatting.Automatic
        };

        private void ApplyPerDecoderConfigs(DecoderConfig config)
        {
            if (_nativeConfig == null) return;
            ApplyPerDecoderConfigs(_nativeConfig, config);
        }

        internal static void ApplyPerDecoderConfigs(BarkoderNET.Config nativeConfig, DecoderConfig config)
        {
            // QR
            nativeConfig.QR.DpmMode = config.QrDpmMode;
            nativeConfig.QR.MultiPartMerge = config.QrMultiPartMerge;

            // QR Micro
            nativeConfig.QRMicro.DpmMode = config.QrMicroDpmMode;

            // DataMatrix
            nativeConfig.Datamatrix.DpmMode = config.DataMatrixDpmMode;

            // Code39
            nativeConfig.Code39.Checksum = (BarkoderNET.Code39Config.ChecksumType)(int)config.Code39Checksum;

            // Code11
            nativeConfig.Code11.Checksum = (BarkoderNET.Code11Config.ChecksumType)(int)config.Code11Checksum;

            // MSI
            nativeConfig.Msi.Checksum = (BarkoderNET.MsiConfig.ChecksumType)(int)config.MsiChecksum;

            // UPC-E
            nativeConfig.UpcE.ExpandToUPCA = config.UpcEExpandToUPCA;

            // UPC-E1
            nativeConfig.UpcE1.ExpandToUPCA = config.UpcE1ExpandToUPCA;

            // ID Document
            if (config.IdDocumentMasterChecksum is bool masterChecksum)
                nativeConfig.IDDocument.MasterChecksum = masterChecksum
                    ? BarkoderNET.IDDocumentConfig.ChecksumType.Enabled
                    : BarkoderNET.IDDocumentConfig.ChecksumType.Disabled;

            // Native SDK 2.0 settings: only those set; the others keep the native default
            if (config.Code128Deblur is int code128Deblur) nativeConfig.Code128Deblur = code128Deblur;
            if (config.QrDeblur is int qrDeblur) nativeConfig.QR.Deblur = qrDeblur;
            if (config.QrEffort is int qrEffort) nativeConfig.QR.Effort = qrEffort;
            if (config.QrSmartGrid is int qrSmartGrid) nativeConfig.QR.SmartGrid = qrSmartGrid;
            if (config.DataMatrixDeblur is int dmDeblur) nativeConfig.Datamatrix.Deblur = dmDeblur;
            if (config.DataMatrixEffort is int dmEffort) nativeConfig.Datamatrix.Effort = dmEffort;
            if (config.DataMatrixSmartGrid is int dmSmartGrid) nativeConfig.Datamatrix.SmartGrid = dmSmartGrid;
            if (config.AztecDeblur is int aztecDeblur) nativeConfig.Aztec.Deblur = aztecDeblur;
            if (config.AztecSmartGrid is int aztecSmartGrid) nativeConfig.Aztec.SmartGrid = aztecSmartGrid;
            if (config.Pdf417Deblur is int pdfDeblur) nativeConfig.PDF417.Deblur = pdfDeblur;
            if (config.Pdf417Effort is int pdfEffort) nativeConfig.PDF417.Effort = pdfEffort;
            if (config.OcrTextLanguages is { } languages)
                nativeConfig.OCRText.Languages = languages.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();

            foreach (var (type, method) in config.GetDecodingMethods())
            {
                if (GetSpecificConfig(nativeConfig, type) is { } specificConfig)
                    specificConfig.DecodingMethod = (BarkoderNET.DecodingMethod)(int)method;
            }

            foreach (var (type, range) in config.GetLengthRanges())
            {
                // The native library rejects a range it can't take (ArgumentException): the other settings still apply
                try
                {
                    if (GetSpecificConfig(nativeConfig, type) is { } specificConfig)
                        specificConfig.SetLengthRange(range.Min, range.Max);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Barkoder] Length range {range.Min}..{range.Max} not applied to {type}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// The native per-symbology config of a decoder type.
        /// </summary>
        internal static BarkoderNET.SpecificConfig? GetSpecificConfig(BarkoderNET.Config c, SdkDecoderType type) => type switch
        {
            SdkDecoderType.Aztec => c.Aztec,
            SdkDecoderType.AztecCompact => c.AztecCompact,
            SdkDecoderType.QR => c.QR,
            SdkDecoderType.QRMicro => c.QRMicro,
            SdkDecoderType.Code128 => c.Code128,
            SdkDecoderType.Code93 => c.Code93,
            SdkDecoderType.Code39 => c.Code39,
            SdkDecoderType.Codabar => c.Codabar,
            SdkDecoderType.Code11 => c.Code11,
            SdkDecoderType.Msi => c.Msi,
            SdkDecoderType.UPCa => c.UpcA,
            SdkDecoderType.UPCe => c.UpcE,
            SdkDecoderType.UPCe1 => c.UpcE1,
            SdkDecoderType.EAN13 => c.Ean13,
            SdkDecoderType.EAN8 => c.Ean8,
            SdkDecoderType.PDF417 => c.PDF417,
            SdkDecoderType.PDF417Micro => c.PDF417Micro,
            SdkDecoderType.DataMatrix => c.Datamatrix,
            SdkDecoderType.Code25 => c.Code25,
            SdkDecoderType.Interleaved2of5 => c.Interleaved25,
            SdkDecoderType.ITF14 => c.ITF14,
            SdkDecoderType.IATA25 => c.IATA25,
            SdkDecoderType.Matrix25 => c.Matrix25,
            SdkDecoderType.Datalogic25 => c.Datalogic25,
            SdkDecoderType.COOP25 => c.COOP25,
            SdkDecoderType.Code32 => c.Code32,
            SdkDecoderType.Telepen => c.Telepen,
            SdkDecoderType.DotCode => c.Dotcode,
            SdkDecoderType.IDDocument => c.IDDocument,
            SdkDecoderType.Databar14 => c.Databar14,
            SdkDecoderType.DatabarLimited => c.DatabarLimited,
            SdkDecoderType.DatabarExpanded => c.DatabarExpanded,
            SdkDecoderType.PostalIMB => c.PostalIMB,
            SdkDecoderType.Postnet => c.Postnet,
            SdkDecoderType.Planet => c.Planet,
            SdkDecoderType.AustralianPost => c.AustralianPost,
            SdkDecoderType.RoyalMail => c.RoyalMail,
            SdkDecoderType.KIX => c.KIX,
            SdkDecoderType.JapanesePost => c.JapanesePost,
            SdkDecoderType.MaxiCode => c.MaxiCode,
            SdkDecoderType.OCRText => c.OCRText,
            SdkDecoderType.RMQR => c.RMQR,
            SdkDecoderType.Pharmacode => c.Pharmacode,
            SdkDecoderType.PharmacodeTwoTrack => c.PharmacodeTwoTrack,
            SdkDecoderType.UPU4State => c.UPU4State,
            SdkDecoderType.CanadaPost => c.CanadaPost,
            SdkDecoderType.HanXin => c.HanXin,
            SdkDecoderType.Mailmark => c.Mailmark,
            SdkDecoderType.CEPNet => c.CEPNet,
            _ => null
        };

    }
}
