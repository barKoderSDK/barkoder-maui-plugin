using System.Globalization;
using System.Text.Json;
using Barkoder.Windows.Config;
using Barkoder.Windows.Decoder;
using Barkoder.Windows.Models;

namespace Barkoder.Windows.Utils
{
    /// <summary>
    /// Static utility methods for the Barkoder SDK.
    /// Mirrors BarkoderHelper from the Android/iOS SDKs.
    /// </summary>
    public static class BarkoderHelper
    {
        /// <summary>
        /// Scan barcodes from an image file (PNG, JPEG, BMP, etc.).
        /// Decodes raw BGRA8 pixel data.
        /// </summary>
        /// <param name="bgra8Data">Raw BGRA8 pixel bytes of the image.</param>
        /// <param name="width">Image width in pixels.</param>
        /// <param name="height">Image height in pixels.</param>
        /// <param name="config">Barkoder configuration with enabled decoders.</param>
        /// <param name="resultCallback">Callback to receive results.</param>
        public static void ScanImage(byte[] bgra8Data, int width, int height, BarkoderConfig config, BarkoderResultCallback resultCallback)
        {
            if (bgra8Data == null) throw new ArgumentNullException(nameof(bgra8Data));
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (resultCallback == null) throw new ArgumentNullException(nameof(resultCallback));

            using var decoder = new BarcodeDecoder();
            decoder.Initialize(config.LicenseKey);
            decoder.ApplyConfig(config.DecoderConfig, config);

            var results = decoder.Decode(bgra8Data, width, height);
            resultCallback.Invoke(results ?? Array.Empty<BarcodeResult>(), null, null);
        }

        // ---- Templates ----

        /// <summary>
        /// Apply a predefined template (an entry of templates.json, the same file as Android's): the template goes
        /// through <see cref="ApplyConfigSettingsFromJson"/>, so it disables every decoder, enables its own, and sets
        /// its general settings, colors and flags (and its AR settings, for <see cref="BarkoderConfigTemplate.AR"/>).
        /// Settings a template doesn't name keep their value.
        /// </summary>
        /// <exception cref="ArgumentException">The template is not in templates.json or one of its values is not correct.</exception>
        /// <exception cref="FileNotFoundException">templates.json is neither embedded in the SDK nor next to the app.</exception>
        public static void ApplyConfigSettingsFromTemplate(BarkoderConfig config, BarkoderConfigTemplate template)
            => ApplyConfigSettingsFromTemplate(config, GetTemplateKey(template));

        /// <summary>
        /// Apply the template of templates.json with this key ("all", "qr", "pdf_optimized", "postal_codes", "ar", ...),
        /// as <see cref="ApplyConfigSettingsFromTemplate(BarkoderConfig, BarkoderConfigTemplate)"/>.
        /// </summary>
        /// <exception cref="ArgumentException">The template is not in templates.json or one of its values is not correct.</exception>
        /// <exception cref="FileNotFoundException">templates.json is neither embedded in the SDK nor next to the app.</exception>
        public static void ApplyConfigSettingsFromTemplate(BarkoderConfig config, string templateKey)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (string.IsNullOrWhiteSpace(templateKey)) throw new ArgumentException("Template key cannot be empty.", nameof(templateKey));

            using var templates = ParseJson(LoadTemplatesText());
            if (templates.RootElement.ValueKind != JsonValueKind.Object
                || !TryGet(templates.RootElement, templateKey, out var template))
                throw new ArgumentException("Template " + templateKey + " not found");

            ApplyJsonToConfig(config, RequireObject(template, templateKey));
        }

        /// <summary>
        /// The key of a template in templates.json (Android's BarkoderConfigTemplate.getKey()).
        /// </summary>
        public static string GetTemplateKey(BarkoderConfigTemplate template) => template switch
        {
            BarkoderConfigTemplate.All => "all",
            BarkoderConfigTemplate.QR => "qr",
            BarkoderConfigTemplate.Retail1D => "retail_1d",
            BarkoderConfigTemplate.Industrial1D => "industrial_1d",
            BarkoderConfigTemplate.All2D => "all_2d",
            BarkoderConfigTemplate.PDF417 => "pdf_optimized",
            BarkoderConfigTemplate.DotCode => "dotcode",
            BarkoderConfigTemplate.DPM => "dpm",
            BarkoderConfigTemplate.VIN => "vin",
            BarkoderConfigTemplate.All1D => "all_1d",
            BarkoderConfigTemplate.MRZ => "mrz",
            BarkoderConfigTemplate.GalleryScan => "gallery_scan",
            BarkoderConfigTemplate.Composite => "composite",
            BarkoderConfigTemplate.PostalCodes => "postal_codes",
            BarkoderConfigTemplate.AR => "ar",
            _ => throw new ArgumentOutOfRangeException(nameof(template), template, "Unknown template.")
        };

        private const string TemplatesResourceName = "Barkoder.Windows.Resources.templates.json";
        private const string TemplatesFileName = "templates.json";
        private static readonly object TemplatesLock = new();
        private static string? _templatesText;

        /// <summary>
        /// templates.json: the SDK's embedded resource, else Resources\templates.json (or templates.json) next to the
        /// app or the SDK assembly.
        /// </summary>
        private static string LoadTemplatesText()
        {
            lock (TemplatesLock)
            {
                if (_templatesText != null)
                    return _templatesText;

                var assembly = typeof(BarkoderHelper).Assembly;
                var resourceName = assembly.GetManifestResourceNames()
                    .OrderByDescending(n => n == TemplatesResourceName)
                    .FirstOrDefault(n => n.EndsWith(TemplatesFileName, StringComparison.OrdinalIgnoreCase));
                if (resourceName != null)
                {
                    using var stream = assembly.GetManifestResourceStream(resourceName);
                    if (stream != null)
                    {
                        using var reader = new StreamReader(stream);
                        return _templatesText = reader.ReadToEnd();
                    }
                }

                string? assemblyDirectory = null;
                try { assemblyDirectory = Path.GetDirectoryName(assembly.Location); } catch { }

                foreach (var directory in new[] { AppContext.BaseDirectory, assemblyDirectory })
                {
                    if (string.IsNullOrEmpty(directory))
                        continue;

                    foreach (var path in new[] { Path.Combine(directory, "Resources", TemplatesFileName), Path.Combine(directory, TemplatesFileName) })
                    {
                        if (File.Exists(path))
                            return _templatesText = File.ReadAllText(path);
                    }
                }

                throw new FileNotFoundException(
                    "templates.json is neither embedded in BarkoderSDK (" + TemplatesResourceName + ") nor next to the app (Resources\\templates.json).",
                    TemplatesFileName);
            }
        }

        // ---- Import config ----

        /// <summary>
        /// Apply configuration from a JSON string. The schema is Android's (BarkoderHelper.applyJsonToConfig): the same
        /// JSON as Android's export, the templates and the MAUI plugin's ConfigureBarkoder.
        /// <list type="bullet">
        /// <item>"decoder": disables every decoder, then each symbology node (keyed by its type name, "QR", "Code 128",
        /// "Data Matrix", "rMQR", ...) sets enabled, minimumLength/maximumLength, checksum, expandToUPCA, dpmMode,
        /// masterChecksum and effort/smartGrid/deblur; "decoder.general" sets the general settings.</item>
        /// <item>"arConfig": the AR settings.</item>
        /// <item>Top level: colors (ARGB ints, as Android, or "#AARRGGBB"), widths and flags.</item>
        /// </list>
        /// Keys missing from the JSON (or null) keep their value. The earlier Windows keys (regionOfInterest{},
        /// enabledDecoders[], top-level formattingType, threadsLimit, powerSavingMode) still apply.
        /// As on Android, the settings before a bad value stay applied.
        /// </summary>
        /// <exception cref="ArgumentException">The JSON can't be parsed or a value is not correct (wrong type, out of range).</exception>
        public static void ApplyConfigSettingsFromJson(BarkoderConfig config, string jsonString)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (string.IsNullOrWhiteSpace(jsonString)) throw new ArgumentException("JSON string cannot be empty.", nameof(jsonString));

            using var json = ParseJson(jsonString);
            ApplyJsonToConfig(config, json.RootElement);
        }

        /// <summary>
        /// Apply configuration from a JSON file (see <see cref="ApplyConfigSettingsFromJson"/>).
        /// </summary>
        public static async Task ApplyConfigSettingsFromFile(BarkoderConfig config, string filePath)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("Config file not found.", filePath);

            var json = await File.ReadAllTextAsync(filePath);
            ApplyConfigSettingsFromJson(config, json);
        }

        private static JsonDocument ParseJson(string json)
        {
            try
            {
                return JsonDocument.Parse(json, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                });
            }
            catch (JsonException ex)
            {
                throw new ArgumentException("The config JSON is not correct. " + ex.Message, ex);
            }
        }

        private static void ApplyJsonToConfig(BarkoderConfig config, JsonElement json)
        {
            if (json.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("The config JSON is not correct. It must be an object.");

            if (TryGet(json, "decoder", out var v))
                ApplyDecoderSettings(config, RequireObject(v, "decoder"));

            if (TryGet(json, "arConfig", out v))
                ApplyARSettings(config.ARConfig, RequireObject(v, "arConfig"));

            if (TryGet(json, "locationLineColor", out v))
                config.LocationLineColor = GetColor(v, "locationLineColor");

            if (TryGet(json, "locationLineWidth", out v))
                config.LocationLineWidth = GetFloat(v, "locationLineWidth");

            if (TryGet(json, "roiLineColor", out v))
                config.RoiLineColor = GetColor(v, "roiLineColor");

            if (TryGet(json, "roiLineWidth", out v))
                config.RoiLineWidth = GetFloat(v, "roiLineWidth");

            if (TryGet(json, "roiOverlayBackgroundColor", out v))
                config.RoiOverlayBackgroundColor = GetColor(v, "roiOverlayBackgroundColor");

            if (TryGet(json, "closeSessionOnResultEnabled", out v))
                config.CloseSessionOnResultEnabled = GetBool(v, "closeSessionOnResultEnabled");

            if (TryGet(json, "imageResultEnabled", out v))
                config.ImageResultEnabled = GetBool(v, "imageResultEnabled");

            if (TryGet(json, "locationInImageResultEnabled", out v))
                config.LocationInImageResultEnabled = GetBool(v, "locationInImageResultEnabled");

            if (TryGet(json, "locationInPreviewEnabled", out v))
                config.LocationInPreviewEnabled = GetBool(v, "locationInPreviewEnabled");

            if (TryGet(json, "pinchToZoomEnabled", out v))
                config.PinchToZoomEnabled = GetBool(v, "pinchToZoomEnabled");

            if (TryGet(json, "regionOfInterestVisible", out v))
                config.RegionOfInterestVisible = GetBool(v, "regionOfInterestVisible");

            // roiCenterMark (roiCenterMarkEnabled: the earlier key): a bool (true: POINT), an index or a name
            if (TryGet(json, "roiCenterMark", out v) || TryGet(json, "roiCenterMarkEnabled", out v))
                config.DecoderConfig.RoiCenterMark = GetRoiCenterMark(v);

            if (TryGet(json, "barkoderResolution", out v))
                config.BarkoderResolution = GetResolution(v, "barkoderResolution");

            if (TryGet(json, "beepOnSuccessEnabled", out v))
                config.BeepOnSuccessEnabled = GetBool(v, "beepOnSuccessEnabled");

            if (TryGet(json, "vibrateOnSuccessEnabled", out v))
                config.VibrateOnSuccessEnabled = GetBool(v, "vibrateOnSuccessEnabled");

            // No camera open delay on Windows: checked as Android checks it, not kept
            if (TryGet(json, "cameraOpenDelayMs", out v) && GetInt(v, "cameraOpenDelayMs") < 0)
                throw NodeError("cameraOpenDelayMs", "cameraOpenDelayMs must be >= 0");

            if (TryGet(json, "thresholdBetweenDuplicatesScans", out v))
                config.ThresholdBetweenDuplicatesScans = GetInt(v, "thresholdBetweenDuplicatesScans");

            if (TryGet(json, "barcodeThumbnailOnResult", out v))
                config.BarcodeThumbnailOnResult = GetBool(v, "barcodeThumbnailOnResult");

            // 0 none, 1 and 2 the two animations (Android keeps any int: one it doesn't know animates nothing)
            if (TryGet(json, "scanningIndicatorAnimation", out v))
            {
                var animation = GetInt(v, "scanningIndicatorAnimation");
                config.ScanningIndicatorAnimation = Enum.IsDefined(typeof(ScanningIndicatorAnimation), animation)
                    ? (ScanningIndicatorAnimation)animation
                    : ScanningIndicatorAnimation.None;
            }

            if (TryGet(json, "scanningIndicatorWidth", out v))
                config.ScanningIndicatorWidth = GetFloat(v, "scanningIndicatorWidth");

            if (TryGet(json, "scanningIndicatorColor", out v))
                config.ScanningIndicatorColor = GetColor(v, "scanningIndicatorColor");

            if (TryGet(json, "scanningIndicatorAlwaysVisible", out v))
                config.ScanningIndicatorAlwaysVisible = GetBool(v, "scanningIndicatorAlwaysVisible");

            ApplyLegacySettings(config, json);
        }

        /// <summary>
        /// The flat keys this helper read before it read Android's schema (none of them is Android's).
        /// </summary>
        private static void ApplyLegacySettings(BarkoderConfig config, JsonElement json)
        {
            if (TryGet(json, "regionOfInterest", out var v))
            {
                var roi = RequireObject(v, "regionOfInterest");
                var left = GetFloat(Require(roi, "left", "regionOfInterest"), "regionOfInterest.left");
                var top = GetFloat(Require(roi, "top", "regionOfInterest"), "regionOfInterest.top");
                var width = GetFloat(Require(roi, "width", "regionOfInterest"), "regionOfInterest.width");
                var height = GetFloat(Require(roi, "height", "regionOfInterest"), "regionOfInterest.height");
                try
                {
                    config.SetRegionOfInterest(left, top, width, height);
                }
                catch (ArgumentException ex)
                {
                    throw NodeError("regionOfInterest", ex.Message, ex);
                }
            }

            if (TryGet(json, "enabledDecoders", out v) && v.ValueKind == JsonValueKind.Array)
            {
                var types = new List<DecoderType>();
                foreach (var d in v.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.String
                        && Enum.TryParse<DecoderType>(d.GetString(), true, out var dt)
                        && Enum.IsDefined(typeof(DecoderType), dt))
                        types.Add(dt);
                }
                config.DecoderConfig.SetEnabledDecoders(types.ToArray());
            }

            if (TryGet(json, "formattingType", out v))
            {
                if (v.ValueKind == JsonValueKind.String)
                {
                    config.DecoderConfig.Formatting = FormattingTypeParser.FromString(v.GetString());
                }
                else if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var formattingTypeInt))
                {
                    config.DecoderConfig.Formatting = Enum.IsDefined(typeof(FormattingType), formattingTypeInt)
                        ? (FormattingType)formattingTypeInt
                        : FormattingType.Automatic;
                }
            }

            if (TryGet(json, "threadsLimit", out v))
                config.ThreadsLimit = ClampThreadsLimit(GetInt(v, "threadsLimit"));

            if (TryGet(json, "powerSavingMode", out v))
            {
                try
                {
                    config.PowerSavingMode = GetInt(v, "powerSavingMode");
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    throw NodeError("powerSavingMode", "Must be between 0 and 4.", ex);
                }
            }
        }

        private static void ApplyDecoderSettings(BarkoderConfig config, JsonElement decoderJson)
        {
            ApplySymbologySettings(config.DecoderConfig, decoderJson);

            if (TryGet(decoderJson, "general", out var general))
                ApplyGeneralSettings(config, RequireObject(general, "general"));
        }

        private static void ApplyARSettings(BarkoderARConfig ar, JsonElement arObj)
        {
            if (TryGet(arObj, "arMode", out var v))
                ar.ARMode = EnumFromIndex<BarkoderARMode>(v, "arMode");

            if (TryGet(arObj, "resultDisappearanceDelayMs", out v))
                ar.ResultDisappearanceDelayMs = GetInt(v, "resultDisappearanceDelayMs");

            // 0.1 .. 1.0, clamped as Android's (and iOS') setter clamps it
            if (TryGet(arObj, "locationTransitionSpeed", out v))
                ar.LocationTransitionSpeed = Math.Clamp(GetFloat(v, "locationTransitionSpeed"), 0.1f, 1.0f);

            // 0 .. 1, the properties clamp them
            if (TryGet(arObj, "locationTransitionAcceleration", out v))
                ar.LocationTransitionAcceleration = GetFloat(v, "locationTransitionAcceleration");

            if (TryGet(arObj, "locationTransitionDeceleration", out v))
                ar.LocationTransitionDeceleration = GetFloat(v, "locationTransitionDeceleration");

            if (TryGet(arObj, "useGyroscope", out v))
                ar.UseGyroscope = GetBool(v, "useGyroscope");

            if (TryGet(arObj, "hideOutsideScanArea", out v))
                ar.HideOutsideScanArea = GetBool(v, "hideOutsideScanArea");

            if (TryGet(arObj, "scanLayoutAutoAccept", out v))
                ar.ScanLayoutAutoAccept = GetBool(v, "scanLayoutAutoAccept");

            if (TryGet(arObj, "scanLayoutTextInside", out v))
                ar.ScanLayoutTextInside = GetBool(v, "scanLayoutTextInside");

            if (TryGet(arObj, "decodingTimeoutMs", out v))
                ar.DecodingTimeoutMs = GetInt(v, "decodingTimeoutMs");

            // Templates use "overlayFPS", the export "overlayRefresh"
            if (TryGet(arObj, "overlayRefresh", out v))
                ar.OverlayRefresh = EnumFromIndex<BarkoderAROverlayRefresh>(v, "overlayRefresh");
            else if (TryGet(arObj, "overlayFPS", out v))
                ar.OverlayRefresh = EnumFromIndex<BarkoderAROverlayRefresh>(v, "overlayFPS");

            if (TryGet(arObj, "locationType", out v))
                ar.LocationType = EnumFromIndex<BarkoderARLocationType>(v, "locationType");

            if (TryGet(arObj, "doubleTapToFreezeEnabled", out v))
                ar.DoubleTapToFreezeEnabled = GetBool(v, "doubleTapToFreezeEnabled");

            if (TryGet(arObj, "headerShowMode", out v))
                ar.HeaderShowMode = EnumFromIndex<BarkoderARHeaderShowMode>(v, "headerShowMode");

            if (TryGet(arObj, "selectedLocationColor", out v))
                ar.SelectedLocationColor = GetColor(v, "selectedLocationColor");

            if (TryGet(arObj, "nonSelectedLocationColor", out v))
                ar.NonSelectedLocationColor = GetColor(v, "nonSelectedLocationColor");

            if (TryGet(arObj, "selectedLocationLineWidth", out v))
                ar.SelectedLocationLineWidth = GetFloat(v, "selectedLocationLineWidth");

            if (TryGet(arObj, "nonSelectedLocationLineWidth", out v))
                ar.NonSelectedLocationLineWidth = GetFloat(v, "nonSelectedLocationLineWidth");

            if (TryGet(arObj, "headerHeight", out v))
                ar.HeaderHeight = GetFloat(v, "headerHeight");

            if (TryGet(arObj, "headerMaxTextHeight", out v))
                ar.HeaderMaxTextHeight = GetFloat(v, "headerMaxTextHeight");

            if (TryGet(arObj, "headerMinTextHeight", out v))
                ar.HeaderMinTextHeight = GetFloat(v, "headerMinTextHeight");

            if (TryGet(arObj, "headerTextColorSelected", out v))
                ar.HeaderTextColorSelected = GetColor(v, "headerTextColorSelected");

            if (TryGet(arObj, "headerTextColorNonSelected", out v))
                ar.HeaderTextColorNonSelected = GetColor(v, "headerTextColorNonSelected");

            if (TryGet(arObj, "headerHorizontalTextMargin", out v))
                ar.HeaderHorizontalTextMargin = GetFloat(v, "headerHorizontalTextMargin");

            if (TryGet(arObj, "headerVerticalTextMargin", out v))
                ar.HeaderVerticalTextMargin = GetFloat(v, "headerVerticalTextMargin");

            if (TryGet(arObj, "headerTextFormat", out v))
                ar.HeaderTextFormat = GetString(v);
        }

        // The symbologies in Android's order; the JSON key is the native type name (Android's SpecificConfig.typeName)
        private static readonly (DecoderType Type, string TypeName)[] Symbologies =
        {
            (DecoderType.Aztec, "Aztec"),
            (DecoderType.MaxiCode, "MaxiCode"),
            (DecoderType.AztecCompact, "Aztec Compact"),
            (DecoderType.QR, "QR"),
            (DecoderType.QRMicro, "QR Micro"),
            (DecoderType.Code128, "Code 128"),
            (DecoderType.Code93, "Code 93"),
            (DecoderType.Code39, "Code 39"),
            (DecoderType.Codabar, "Codabar"),
            (DecoderType.Code11, "Code 11"),
            (DecoderType.Msi, "MSI"),
            (DecoderType.UPCa, "Upc-A"),
            (DecoderType.UPCe, "Upc-E"),
            (DecoderType.UPCe1, "Upc-E1"),
            (DecoderType.EAN13, "Ean-13"),
            (DecoderType.EAN8, "Ean-8"),
            (DecoderType.PDF417, "PDF 417"),
            (DecoderType.PDF417Micro, "PDF 417 Micro"),
            (DecoderType.DataMatrix, "Data Matrix"),
            (DecoderType.Code25, "Code 25"),
            (DecoderType.Interleaved2of5, "Interleaved 2 of 5"),
            (DecoderType.ITF14, "ITF 14"),
            (DecoderType.IATA25, "IATA 25"),
            (DecoderType.Matrix25, "Matrix 25"),
            (DecoderType.Datalogic25, "Datalogic 25"),
            (DecoderType.COOP25, "COOP 25"),
            (DecoderType.Code32, "Code 32"),
            (DecoderType.Telepen, "Telepen"),
            (DecoderType.DotCode, "Dotcode"),
            (DecoderType.Databar14, "Databar 14"),
            (DecoderType.DatabarExpanded, "Databar Expanded"),
            (DecoderType.DatabarLimited, "Databar Limited"),
            (DecoderType.PostalIMB, "Intelligent Mail"),
            (DecoderType.Postnet, "Postnet"),
            (DecoderType.Planet, "Planet"),
            (DecoderType.AustralianPost, "Australian Post"),
            (DecoderType.RoyalMail, "Royal Mail"),
            (DecoderType.KIX, "PostNL KIX"),
            (DecoderType.JapanesePost, "Japanese Post"),
            (DecoderType.IDDocument, "ID Document"),
            (DecoderType.OCRText, "OCR Text"),
            (DecoderType.RMQR, "rMQR"),
            (DecoderType.Pharmacode, "Pharmacode"),
            (DecoderType.PharmacodeTwoTrack, "Pharmacode Two-Track"),
            (DecoderType.UPU4State, "UPU 4-State"),
            (DecoderType.CanadaPost, "Canada Post"),
            (DecoderType.HanXin, "Han Xin"),
            (DecoderType.Mailmark, "Mailmark"),
            (DecoderType.CEPNet, "CEPNet"),
        };

        // The types with a length range (Android's specificConfigSupportLengthRange): the number of bars for Pharmacode
        private static readonly HashSet<DecoderType> LengthRangeTypes = new()
        {
            DecoderType.Code128, DecoderType.Code93, DecoderType.Code39, DecoderType.Codabar, DecoderType.Code11,
            DecoderType.Msi, DecoderType.Code25, DecoderType.Interleaved2of5, DecoderType.IATA25, DecoderType.Matrix25,
            DecoderType.Datalogic25, DecoderType.COOP25, DecoderType.Code32, DecoderType.Telepen,
            DecoderType.Pharmacode, DecoderType.PharmacodeTwoTrack
        };

        private static void ApplySymbologySettings(DecoderConfig decoderConfig, JsonElement decoderJson)
        {
            // Disable all by default. Only those who are specified in the JSON will be enabled
            decoderConfig.SetEnabledDecoders();

            foreach (var (type, typeName) in Symbologies)
                ApplySpecificConfig(decoderConfig, type, typeName, decoderJson);
        }

        private static string? ResolveJsonKey(string typeName, JsonElement decoderJson)
        {
            if (TryGet(decoderJson, typeName, out _))
                return typeName;

            // Known alternative names (alias -> canonical typeName)
            if (typeName == "Data Matrix" && TryGet(decoderJson, "Datamatrix", out _))
                return "Datamatrix";
            if (typeName == "Data Matrix" && TryGet(decoderJson, "DataMatrix", out _))
                return "DataMatrix";

            return null;
        }

        private static void ApplySpecificConfig(DecoderConfig dc, DecoderType type, string typeName, JsonElement decoderJson)
        {
            var jsonKey = ResolveJsonKey(typeName, decoderJson);
            if (jsonKey != null)
            {
                var node = RequireObject(decoderJson.GetProperty(jsonKey), jsonKey);

                if (TryGet(node, "enabled", out var v))
                    SetEnabled(dc, type, GetBool(v, typeName + " enabled"));

                var minLength = -1;
                var maxLength = -1;

                if (TryGet(node, "minimumLength", out v))
                    minLength = GetInt(v, typeName + " minimumLength");
                if (TryGet(node, "maximumLength", out v))
                    maxLength = GetInt(v, typeName + " maximumLength");

                if (minLength != -1 && maxLength != -1)
                {
                    // As the native setLengthRange: no negative values, and a maximum (if any) not below the minimum
                    if (minLength < 0 || maxLength < 0 || (minLength > 0 && maxLength > 0 && maxLength < minLength))
                        throw new ArgumentException(typeName + " length range nodes are not correct (" + minLength + " .. " + maxLength + ")");

                    if (LengthRangeTypes.Contains(type))
                        dc.SetLengthRange(type, minLength, maxLength);
                }

                if (TryGet(node, "checksum", out v))
                    ApplyChecksum(dc, type, typeName, GetInt(v, typeName + " checksum"));

                if (TryGet(node, "expandToUPCA", out v))
                {
                    var expandToUPCA = GetBool(v, typeName + " expandToUPCA");
                    if (type == DecoderType.UPCe)
                        dc.UpcEExpandToUPCA = expandToUPCA;
                    else if (type == DecoderType.UPCe1)
                        dc.UpcE1ExpandToUPCA = expandToUPCA;
                }

                if (TryGet(node, "dpmMode", out v))
                {
                    var dpmMode = GetInt(v, typeName + " dpmMode") == 1 ? 1 : 0;
                    if (type == DecoderType.DataMatrix)
                        dc.DataMatrixDpmMode = dpmMode;
                    else if (type == DecoderType.QR)
                        dc.QrDpmMode = dpmMode;
                    else if (type == DecoderType.QRMicro)
                        dc.QrMicroDpmMode = dpmMode;
                }

                ApplyEffortLevels(dc, type, typeName, node);

                if (type == DecoderType.IDDocument && TryGet(node, "masterChecksum", out v))
                    dc.IdDocumentMasterChecksum = GetInt(v, typeName + " masterChecksum") == 1;
            }

            // The earlier names of Intelligent Mail and PostNL KIX (the templates' and the MAUI plugin's): enabled only
            if (type == DecoderType.PostalIMB && TryGet(decoderJson, "Postal IMB", out var alias))
            {
                if (TryGet(RequireObject(alias, "Postal IMB"), "enabled", out var v))
                    SetEnabled(dc, type, GetBool(v, "Postal IMB enabled"));
            }

            if (type == DecoderType.KIX && TryGet(decoderJson, "KIX", out alias))
            {
                if (TryGet(RequireObject(alias, "KIX"), "enabled", out var v))
                    SetEnabled(dc, type, GetBool(v, "KIX enabled"));
            }
        }

        private static void SetEnabled(DecoderConfig dc, DecoderType type, bool enabled)
        {
            if (enabled)
                dc.EnableDecoder(type);
            else
                dc.DisableDecoder(type);
        }

        private static void ApplyChecksum(DecoderConfig dc, DecoderType type, string typeName, int checksum)
        {
            switch (type)
            {
                case DecoderType.Msi:
                    dc.MsiChecksum = (MsiChecksumType)ChecksumOf(checksum, Enum.GetValues<MsiChecksumType>().Length, typeName);
                    break;
                case DecoderType.Code11:
                    dc.Code11Checksum = (Code11ChecksumType)ChecksumOf(checksum, Enum.GetValues<Code11ChecksumType>().Length, typeName);
                    break;
                case DecoderType.Code39:
                    dc.Code39Checksum = (Code39ChecksumType)ChecksumOf(checksum, Enum.GetValues<Code39ChecksumType>().Length, typeName);
                    break;
                case DecoderType.Code25:
                case DecoderType.Interleaved2of5:
                case DecoderType.IATA25:
                case DecoderType.Matrix25:
                case DecoderType.Datalogic25:
                case DecoderType.COOP25:
                    // Android's StandardChecksumType (0 disabled, 1 enabled): checked, but the Windows config has no
                    // checksum for the 2 of 5 types yet
                    ChecksumOf(checksum, 2, typeName);
                    break;
            }
        }

        private static int ChecksumOf(int checksum, int count, string typeName)
        {
            if (checksum < 0 || checksum >= count)
                throw new ArgumentException(typeName + " checksum node is not correct. Value " + checksum + " is out of range");
            return checksum;
        }

        /// <summary>
        /// The decoding effort, module grid and deblur levels of QR, Data Matrix, PDF417 and Aztec (keys effort, smartGrid,
        /// deblur): -1 = by the decoding speed (effort, smartGrid), 0 = plain decoder (effort) or off; a value out of its
        /// range is refused, as the other nodes' are
        /// </summary>
        private static void ApplyEffortLevels(DecoderConfig dc, DecoderType type, string typeName, JsonElement node)
        {
            switch (type)
            {
                case DecoderType.QR:
                    dc.QrEffort = LevelOf(node, "effort", -1, 3, dc.QrEffort, typeName);
                    dc.QrSmartGrid = LevelOf(node, "smartGrid", -1, 3, dc.QrSmartGrid, typeName);
                    dc.QrDeblur = LevelOf(node, "deblur", 0, 3, dc.QrDeblur, typeName);
                    break;
                case DecoderType.DataMatrix:
                    dc.DataMatrixEffort = LevelOf(node, "effort", -1, 2, dc.DataMatrixEffort, typeName);
                    dc.DataMatrixSmartGrid = LevelOf(node, "smartGrid", -1, 3, dc.DataMatrixSmartGrid, typeName);
                    dc.DataMatrixDeblur = LevelOf(node, "deblur", 0, 3, dc.DataMatrixDeblur, typeName);
                    break;
                case DecoderType.PDF417:
                    dc.Pdf417Effort = LevelOf(node, "effort", -1, 3, dc.Pdf417Effort, typeName);
                    dc.Pdf417Deblur = LevelOf(node, "deblur", 0, 3, dc.Pdf417Deblur, typeName);
                    break;
                case DecoderType.Aztec:
                    dc.AztecSmartGrid = LevelOf(node, "smartGrid", -1, 3, dc.AztecSmartGrid, typeName);
                    dc.AztecDeblur = LevelOf(node, "deblur", 0, 2, dc.AztecDeblur, typeName);
                    break;
            }
        }

        private static int? LevelOf(JsonElement node, string key, int min, int max, int? current, string typeName)
        {
            if (!TryGet(node, key, out var v))
                return current;

            var level = GetInt(v, typeName + " " + key);
            if (level < min || level > max)
                throw new ArgumentException(typeName + " " + key + " node is not correct (" + min + " .. " + max + "). Value " + level + " is out of range");
            return level;
        }

        private static void ApplyGeneralSettings(BarkoderConfig config, JsonElement generalObj)
        {
            var dc = config.DecoderConfig;

            // Config exported on a device with more cores must still import, use as many cores as available
            if (TryGet(generalObj, "maxThreads", out var v))
                config.ThreadsLimit = ClampThreadsLimit(GetInt(v, "maxThreads"));

            // Templates keep this value in decoder.general, export writes it to both places
            if (TryGet(generalObj, "thresholdBetweenDuplicatesScans", out v))
                config.ThresholdBetweenDuplicatesScans = GetInt(v, "thresholdBetweenDuplicatesScans");

            if (TryGet(generalObj, "decodingSpeed", out v))
                dc.DecodingSpeed = EnumFromIndex<DecodingSpeed>(v, "decodingSpeed");

            if (TryGet(generalObj, "roi_x", out _) || TryGet(generalObj, "roi_y", out _)
                || TryGet(generalObj, "roi_w", out _) || TryGet(generalObj, "roi_h", out _))
            {
                var left = GetInt(Require(generalObj, "roi_x", "ROI"), "roi_x");
                var top = GetInt(Require(generalObj, "roi_y", "ROI"), "roi_y");
                var width = GetInt(Require(generalObj, "roi_w", "ROI"), "roi_w");
                var height = GetInt(Require(generalObj, "roi_h", "ROI"), "roi_h");
                SetRegionOfInterestAsAndroid(config, left, top, width, height);
            }

            if (TryGet(generalObj, "formattingType", out v))
                dc.Formatting = EnumFromIndex<FormattingType>(v, "formattingType");

            if (TryGet(generalObj, "duplicatesDelayMs", out v))
                dc.DuplicatesDelayMs = GetInt(v, "duplicatesDelayMs");

            // An int on Android (1: on)
            if (TryGet(generalObj, "enableComposite", out v))
                dc.CompositeCodesEnabled = GetInt(v, "enableComposite") != 0;

            if (TryGet(generalObj, "encodingCharacterSet", out v))
                dc.EncodingCharacterSet = GetString(v);

            if (TryGet(generalObj, "multicodeCachingEnabled", out v))
                config.MulticodeCachingEnabled = GetBool(v, "multicodeCachingEnabled");

            if (TryGet(generalObj, "multicodeCachingDuration", out v))
                config.MulticodeCachingDuration = GetInt(v, "multicodeCachingDuration");

            if (TryGet(generalObj, "enableMisshaped1D", out v))
                dc.EnableMisshaped1D = GetBool(v, "enableMisshaped1D");

            if (TryGet(generalObj, "upcEanDeblur", out v))
                dc.UpcEanDeblur = GetBool(v, "upcEanDeblur");

            if (TryGet(generalObj, "enableVINRestrictions", out v))
                dc.EnableVINRestrictions = GetBool(v, "enableVINRestrictions");

            if (TryGet(generalObj, "maximumResultsCount", out v))
                dc.MaximumResultsCount = GetInt(v, "maximumResultsCount");

            // "scanLayout": scan layouts are not in the Windows native SDK yet

            if (TryGet(generalObj, "resultConfirmationCount", out v))
                config.ResultConfirmationCount = GetInt(v, "resultConfirmationCount");

            if (TryGet(generalObj, "resultConfirmationMinDurationMs", out v))
                config.ResultConfirmationMinDurationMs = GetInt(v, "resultConfirmationMinDurationMs");

            if (TryGet(generalObj, "resultConfirmationTimeoutMs", out v))
                config.ResultConfirmationTimeoutMs = GetInt(v, "resultConfirmationTimeoutMs");

            if (TryGet(generalObj, "resultConfirmationResetOnNewBarcodeMs", out v))
                config.ResultConfirmationResetOnNewBarcodeMs = GetInt(v, "resultConfirmationResetOnNewBarcodeMs");
        }

        /// <summary>
        /// The region of interest with Android's checks (BarkoderConfig.setRegionOfInterest).
        /// </summary>
        private static void SetRegionOfInterestAsAndroid(BarkoderConfig config, float left, float top, float width, float height)
        {
            string? error = null;
            if (left < 0 || left > 99 || top < 0 || top > 99)
                error = "left and top must be between 0 and 99";
            else if (width > 100 || width <= 0 || height > 100 || height <= 0)
                error = "width and height must be between 1 and 100";
            else if (left + width > 100 || top + height > 100)
                error = "left + width and top + height must be <= 100";

            if (error != null)
                throw new ArgumentException("ROI nodes are not correct. " + error);

            config.SetRegionOfInterest(left, top, width, height);
        }

        /// <summary>
        /// Android's clampThreadsLimit: at least 1, at most the number of cores (ThreadsLimit refuses more).
        /// </summary>
        private static int ClampThreadsLimit(int requested)
            => Math.Max(1, Math.Min(requested, Environment.ProcessorCount));

        private static BarkoderRoiCenterMark GetRoiCenterMark(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.True:
                    return BarkoderRoiCenterMark.Point;
                case JsonValueKind.False:
                    return BarkoderRoiCenterMark.None;
                case JsonValueKind.Number:
                    var ordinal = GetInt(value, "roiCenterMark");
                    return Enum.IsDefined(typeof(BarkoderRoiCenterMark), ordinal)
                        ? (BarkoderRoiCenterMark)ordinal
                        : BarkoderRoiCenterMark.None;
                default:
                    return BarkoderRoiCenterMarkParser.FromString(GetString(value));
            }
        }

        /// <summary>
        /// Android's BarkoderResolution by index: HD, FHD, UHD, NORMAL (deprecated, HD), HIGH (deprecated, FHD).
        /// </summary>
        private static BarkoderResolution GetResolution(JsonElement value, string key)
        {
            var index = GetInt(value, key);
            return index switch
            {
                0 => BarkoderResolution.HD,
                1 => BarkoderResolution.FHD,
                2 => BarkoderResolution.UHD,
                3 => BarkoderResolution.HD,
                4 => BarkoderResolution.FHD,
                _ => throw NodeError(key, "Value " + index + " is out of range")
            };
        }

        // ---- JSON values, read as Android's org.json reads them ----

        /// <summary>
        /// A key that is there and not null (a null value keeps the current setting).
        /// </summary>
        private static bool TryGet(JsonElement obj, string key, out JsonElement value)
        {
            if (obj.TryGetProperty(key, out value) && value.ValueKind != JsonValueKind.Null)
                return true;

            value = default;
            return false;
        }

        private static JsonElement Require(JsonElement obj, string key, string node)
        {
            if (!TryGet(obj, key, out var value))
                throw NodeError(node, "No value for " + key);
            return value;
        }

        private static JsonElement RequireObject(JsonElement value, string key)
        {
            if (value.ValueKind != JsonValueKind.Object)
                throw NodeError(key, "Value " + Raw(value) + " is not an object");
            return value;
        }

        private static ArgumentException NodeError(string key, string detail, Exception? inner = null)
            => new(key + " node is not correct. " + detail, inner);

        private static string Raw(JsonElement value)
        {
            var raw = value.GetRawText();
            return raw.Length > 64 ? raw[..64] + "..." : raw;
        }

        private static T EnumFromIndex<T>(JsonElement value, string key) where T : struct, Enum
        {
            var values = Enum.GetValues<T>();
            var index = GetInt(value, key);
            if (index < 0 || index >= values.Length)
                throw NodeError(key, "Value " + index + " is out of range");
            return values[index];
        }

        /// <summary>
        /// A number (a fraction is cut off) or a string holding one, as org.json's getInt.
        /// </summary>
        private static int GetInt(JsonElement value, string key)
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var l))
                return unchecked((int)l);

            if (TryGetDouble(value, out var d))
            {
                // Java's (int) of a double
                if (double.IsNaN(d)) return 0;
                if (d >= int.MaxValue) return int.MaxValue;
                if (d <= int.MinValue) return int.MinValue;
                return (int)d;
            }

            throw NodeError(key, "Value " + Raw(value) + " is not a number");
        }

        private static float GetFloat(JsonElement value, string key)
        {
            if (TryGetDouble(value, out var d))
                return (float)d;

            throw NodeError(key, "Value " + Raw(value) + " is not a number");
        }

        private static bool TryGetDouble(JsonElement value, out double d)
        {
            d = 0;
            if (value.ValueKind == JsonValueKind.Number)
                return value.TryGetDouble(out d);
            if (value.ValueKind == JsonValueKind.String)
                return double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            return false;
        }

        /// <summary>
        /// true / false, or a string "true" / "false", as org.json's getBoolean.
        /// </summary>
        private static bool GetBool(JsonElement value, string key)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.True:
                    return true;
                case JsonValueKind.False:
                    return false;
                case JsonValueKind.String:
                    var s = value.GetString();
                    if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
                    if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
                    break;
            }

            throw NodeError(key, "Value " + Raw(value) + " is not a boolean");
        }

        /// <summary>
        /// A string, or the JSON text of another value, as org.json's getString.
        /// </summary>
        private static string GetString(JsonElement value)
            => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

        /// <summary>
        /// A color as the config keeps it ("#AARRGGBB"): an ARGB int as Android's (4291559705 or -3407591 for
        /// #FFCC0119), or a "#AARRGGBB" / "#RRGGBB" string.
        /// </summary>
        private static string GetColor(JsonElement value, string key)
        {
            if (value.ValueKind == JsonValueKind.String && value.GetString()?.Trim() is { } text && text.StartsWith('#'))
            {
                var hex = text[1..];
                if ((hex.Length == 6 || hex.Length == 8)
                    && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var parsed))
                    return "#" + (hex.Length == 6 ? 0xFF000000u | parsed : parsed).ToString("X8", CultureInfo.InvariantCulture);

                throw NodeError(key, "Value " + Raw(value) + " is not a color (#AARRGGBB or #RRGGBB)");
            }

            long argb;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var l))
                argb = l;
            else if (TryGetDouble(value, out var d) && Math.Abs(d) <= uint.MaxValue)
                argb = (long)d;
            else
                throw NodeError(key, "Value " + Raw(value) + " is not a color (an ARGB int)");

            // The low 32 bits, as Java's intValue: 4291559705 and -3407591 are both #FFCC0119
            return "#" + unchecked((uint)argb).ToString("X8", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Predefined configuration templates matching iOS/Android SDKs (the entries of templates.json).
    /// </summary>
    public enum BarkoderConfigTemplate
    {
        /// <summary>"all": the common symbologies (not Dotcode, ID Document, OCR Text, Han Xin, Pharmacode or most postal types).</summary>
        All,
        /// <summary>"qr": QR, QR Micro and rMQR.</summary>
        QR,
        /// <summary>"retail_1d": UPC-A, UPC-E, EAN-13, EAN-8 and Databar 14.</summary>
        Retail1D,
        /// <summary>"industrial_1d": the industrial 1D types.</summary>
        Industrial1D,
        /// <summary>"all_2d": Aztec, Aztec Compact, MaxiCode, QR, QR Micro, Data Matrix and rMQR.</summary>
        All2D,
        /// <summary>"pdf_optimized" (Android's PDF_OPTIMIZED): PDF417 and PDF417 Micro.</summary>
        PDF417,
        /// <summary>"dotcode": Dotcode in a narrow region of interest.</summary>
        DotCode,
        /// <summary>"dpm": Data Matrix, QR and QR Micro in DPM mode.</summary>
        DPM,
        /// <summary>"vin": VIN codes (Code 39, Code 128, Data Matrix, QR, OCR Text) with the VIN restrictions.</summary>
        VIN,
        /// <summary>"all_1d": the 1D types.</summary>
        All1D,
        /// <summary>"mrz": ID Document.</summary>
        MRZ,
        /// <summary>"gallery_scan": most symbologies at the rigorous decoding speed, with composite codes, for still images.</summary>
        GalleryScan,
        /// <summary>"composite": GS1 composite codes.</summary>
        Composite,
        /// <summary>"postal_codes": the postal types.</summary>
        PostalCodes,
        /// <summary>"ar": AR mode (interactive, not auto-selected) with QR and the retail and Code 128/39 types.</summary>
        AR
    }
}
