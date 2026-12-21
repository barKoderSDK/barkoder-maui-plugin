using Barkoder.Windows.Models;

namespace Barkoder.Windows.Config
{
    /// <summary>
    /// Decoder-level configuration controlling which barcode types are enabled
    /// and their individual settings. Maps to BarkoderNET.Config properties.
    /// </summary>
    public class DecoderConfig
    {
        private readonly HashSet<DecoderType> _enabledDecoders = new();

        // ---- Decoder Enable/Disable ----

        public void EnableDecoder(DecoderType type) => _enabledDecoders.Add(type);

        public void DisableDecoder(DecoderType type) => _enabledDecoders.Remove(type);

        public void SetEnabledDecoders(params DecoderType[] types)
        {
            _enabledDecoders.Clear();
            foreach (var type in types)
                _enabledDecoders.Add(type);
        }

        public IReadOnlySet<DecoderType> GetEnabledDecoders() => _enabledDecoders;

        public bool IsDecoderEnabled(DecoderType type) => _enabledDecoders.Contains(type);

        // ---- General Decoding Settings ----

        /// <summary>
        /// Decoding speed preset. Default: Normal.
        /// </summary>
        public DecodingSpeed DecodingSpeed { get; set; } = DecodingSpeed.Normal;

        /// <summary>
        /// Result formatting mode. Default: Automatic.
        /// </summary>
        public FormattingType Formatting { get; set; } = FormattingType.Automatic;

        /// <summary>
        /// Maximum number of barcodes to return per frame. Default: 10.
        /// </summary>
        public int MaximumResultsCount { get; set; } = 10;

        /// <summary>
        /// Override character encoding for barcode data.
        /// </summary>
        public string EncodingCharacterSet { get; set; } = string.Empty;

        /// <summary>
        /// Suppress duplicate results within this many milliseconds. Default: 0 (disabled).
        /// </summary>
        public int DuplicatesDelayMs { get; set; } = 0;

        /// <summary>
        /// The time limit of one frame's decoding, in milliseconds; when it is up, the frame gives the results read so
        /// far. Default: 0 (no limit). In AR mode without a scan layout BarkoderARConfig.DecodingTimeoutMs applies
        /// instead (the native Config.DecodingTimeoutMs; Android and iOS: Config.decodingTimeoutMs).
        /// </summary>
        public int DecodingTimeoutMs { get; set; } = 0;

        /// <summary>
        /// Enable detection of damaged/misshaped 1D barcodes. Default: false.
        /// </summary>
        public bool EnableMisshaped1D { get; set; } = false;

        /// <summary>
        /// Enable UPC/EAN deblurring for better decoding of blurry barcodes. Default: false.
        /// </summary>
        public bool UpcEanDeblur { get; set; } = false;

        /// <summary>
        /// Enable composite barcode decoding. Default: false.
        /// </summary>
        public bool CompositeCodesEnabled { get; set; } = false;

        /// <summary>
        /// Enable VIN format validation. Default: false.
        /// </summary>
        public bool EnableVINRestrictions { get; set; } = false;

        /// <summary>
        /// JSON array of strings used by the native decoder match filter.
        /// Example: ["9780201379624", "1234567890128"].
        /// </summary>
        public string MatchFilter { get; set; } = string.Empty;

        /// <summary>
        /// If true, return only results marked as matched by the decoder.
        /// </summary>
        public bool ReturnOnlyMatchedResults { get; set; } = false;

        /// <summary>
        /// ROI center mark mode used to control center-only scanning behavior.
        /// NONE disables center-only scanning. Default: NONE.
        /// </summary>
        public BarkoderRoiCenterMark RoiCenterMark { get; set; } = BarkoderRoiCenterMark.None;

        /// <summary>
        /// Clockwise rotation in degrees (0, 90, 180 or 270) that turns the images given to the decoder upright as the
        /// user sees them (native Config.frameRotation); Pharmacode is read left to right as it shows upright. For images
        /// (BarkoderView.ScanImage, BarkoderView.DecodeImageAsync): the camera's frames are upright, the camera's decoder
        /// keeps 0. Default: 0.
        /// </summary>
        public int FrameRotation { get; set; } = 0;

        // ---- Per-Decoder Settings ----

        /// <summary>
        /// QR Direct Part Marking mode (0 = off, 1 = on). Default: 0.
        /// </summary>
        public int QrDpmMode { get; set; } = 0;

        /// <summary>
        /// QR multi-part (structured append) merge. Default: false.
        /// </summary>
        public bool QrMultiPartMerge { get; set; } = false;

        /// <summary>
        /// QR Micro DPM mode (0 = off, 1 = on). Default: 0.
        /// </summary>
        public int QrMicroDpmMode { get; set; } = 0;

        /// <summary>
        /// DataMatrix DPM mode (0 = off, 1 = on). Default: 0.
        /// </summary>
        public int DataMatrixDpmMode { get; set; } = 0;

        /// <summary>
        /// Code39 checksum mode. Default: Disabled.
        /// </summary>
        public Code39ChecksumType Code39Checksum { get; set; } = Code39ChecksumType.Disabled;

        /// <summary>
        /// Code11 checksum mode. Default: Disabled.
        /// </summary>
        public Code11ChecksumType Code11Checksum { get; set; } = Code11ChecksumType.Disabled;

        /// <summary>
        /// MSI checksum mode. Default: Disabled.
        /// </summary>
        public MsiChecksumType MsiChecksum { get; set; } = MsiChecksumType.Disabled;

        /// <summary>
        /// Expand UPC-E to UPC-A in results. Default: false.
        /// </summary>
        public bool UpcEExpandToUPCA { get; set; } = false;

        /// <summary>
        /// Expand UPC-E1 to UPC-A in results. Default: false.
        /// </summary>
        public bool UpcE1ExpandToUPCA { get; set; } = false;

        /// <summary>
        /// ID Document master checksum (MRZ). Null keeps the native default.
        /// </summary>
        public bool? IdDocumentMasterChecksum { get; set; }

        // ---- Native SDK 2.0 per-symbology settings ----
        // Null keeps the native library's own default (deblur 0, effort -1, smart grid -1).

        /// <summary>Deblur level for Code 128.</summary>
        public int? Code128Deblur { get; set; }

        /// <summary>Deblur level for QR.</summary>
        public int? QrDeblur { get; set; }

        /// <summary>Decoding effort for QR.</summary>
        public int? QrEffort { get; set; }

        /// <summary>Smart grid for QR.</summary>
        public int? QrSmartGrid { get; set; }

        /// <summary>Deblur level for Datamatrix.</summary>
        public int? DataMatrixDeblur { get; set; }

        /// <summary>Decoding effort for Datamatrix.</summary>
        public int? DataMatrixEffort { get; set; }

        /// <summary>Smart grid for Datamatrix.</summary>
        public int? DataMatrixSmartGrid { get; set; }

        /// <summary>Deblur level for Aztec.</summary>
        public int? AztecDeblur { get; set; }

        /// <summary>Smart grid for Aztec.</summary>
        public int? AztecSmartGrid { get; set; }

        /// <summary>Deblur level for PDF417.</summary>
        public int? Pdf417Deblur { get; set; }

        /// <summary>Decoding effort for PDF417.</summary>
        public int? Pdf417Effort { get; set; }

        /// <summary>
        /// The languages OCR Text reads (see BarkoderGlobal.GetAvailableTextLanguages). Null keeps the native default.
        /// </summary>
        public IReadOnlyList<string>? OcrTextLanguages { get; set; }

        /// <summary>
        /// Scan layouts (JSON, or its base64): labels or documents described as an anchor barcode plus text / barcode
        /// fields around it. Empty (default): none. With a layout, every decoded anchor returns one result of type
        /// <see cref="DecoderType.Layout"/> instead of the barcode: its text a "name: value" line per field, its extra
        /// "formattedJSON" the fields. The fields are read by OCR Text (it must be licensed; it need not be enabled), the
        /// anchor's symbology must be enabled. BarkoderGlobal.CheckScanLayout says what is wrong with a layout; an
        /// unusable one makes every frame return a Layout result with extra "layout_error". In AR mode the view collects
        /// the label over the frames and hands it over on Accept (BarkoderView.AcceptScanLayout).
        /// </summary>
        public string ScanLayout { get; set; } = string.Empty;

        private readonly Dictionary<DecoderType, DecodingMethod> _decodingMethods = new();
        private readonly Dictionary<DecoderType, (int Min, int Max)> _lengthRanges = new();

        /// <summary>
        /// Set how the decoder of a barcode type reads it.
        /// </summary>
        public void SetDecodingMethod(DecoderType type, DecodingMethod method) => _decodingMethods[type] = method;

        /// <summary>
        /// The decoding methods set with SetDecodingMethod (types not listed keep the native default).
        /// </summary>
        public IReadOnlyDictionary<DecoderType, DecodingMethod> GetDecodingMethods() => _decodingMethods;

        /// <summary>
        /// Set the length range of a barcode type (1D types with a length, and the number of bars for Pharmacode).
        /// </summary>
        public void SetLengthRange(DecoderType type, int minimumLength, int maximumLength)
            => _lengthRanges[type] = (minimumLength, maximumLength);

        /// <summary>
        /// The length ranges set with SetLengthRange (types not listed keep the native default).
        /// </summary>
        public IReadOnlyDictionary<DecoderType, (int Min, int Max)> GetLengthRanges() => _lengthRanges;
    }
}
