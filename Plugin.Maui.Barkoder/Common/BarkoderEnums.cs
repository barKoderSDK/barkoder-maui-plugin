namespace Plugin.Maui.Barkoder.Enums;

public enum BarcodeType
{
    Aztec,
    AztecCompact,
    QR,
    QRMicro,
    Code128,
    Code93,
    Code39,
    Codabar,
    Code11,
    Msi,
    UpcA,
    UpcE,
    UpcE1,
    Ean13,
    Ean8,
    PDF417,
    PDF417Micro,
    Datamatrix,
    Code25,
    Interleaved25,
    Itf14,
    Uata25,
    Matrix25,
    Datalogic25,
    Coop25,
    Code32,
    Telepen,
    Dotcode,
    IDDocument,
    Databar14,
    DatabarLimited,
    DatabarExpanded,
    PostalIMB,
    Postnet,
    Planet,
    AustralianPost,
    RoyalMail,
    KIX,
    JapanesePost,
    Maxicode,
    OCRText,
    // Result type of a scan layout (BarkoderView.ScanLayout). It has no decoder of its own to enable: setting a
    // ScanLayout turns it on. Android, iOS and Windows.
    Layout,
    // Symbologies of native SDK 2.0.31 .. 2.0.35 (Android SDK 1.7.3). Android, iOS and Windows.
    RMQR,
    Pharmacode,
    PharmacodeTwoTrack,
    UPU4State,
    CanadaPost,
    HanXin,
    Mailmark,
    CEPNet
}

public enum BarkoderResolution
{
    HD,
    FHD,
    UHD
}


public enum BarkoderARMode
{
    OFF,
    InteractiveDisabled,
    InteractiveEnabled,
    NonInteractive,
    MatchFilter
}

public enum BarkoderARHeaderShowMode
{
    NEVER,
    ALWAYS,
    ONSELECTED
}

public enum BarkoderARLocationType
{
    NONE,
    TIGHT,
    BOUNDINGBOX
}

public enum BarkoderAROverlayRefresh
{
    SMOOTH,
    NORMAL
}

public enum Code11ChecksumType
{
    Disabled,
    Single,
    Double
}

public enum BarkoderCameraPosition
{
    BACK,
    FRONT
}

public enum Code39ChecksumType
{
    Disabled,
    Enabled
}

public enum DecoderType
{
    Aztec,
    AztecCompact,
    QR,
    QRMicro,
    Code128,
    Code93,
    Code39,
    Codabar,
    Code11,
    Msi,
    UpcA,
    UpcE,
    UpcE1,
    Ean13,
    Ean8,
    PDF417,
    PDF417Micro,
    Datamatrix,
    Code25,
    Interleaved25,
    Itf14,
    Uata25,
    Matrix25,
    Datalogic25,
    Coop25,
    Code32,
    Telepen,
    Dotcode,
    IDDocument,
    Databar14,
    DatabarLimited,
    DatabarExpanded,
    PostalIMB,
    Postnet,
    Planet,
    AustralianPost,
    RoyalMail,
    KIX,
    JapanesePost,
    Maxicode,
    OCRText,
    Layout,
    // Symbologies of native SDK 2.0.31 .. 2.0.35 (Android SDK 1.7.3). Android, iOS and Windows.
    RMQR,
    Pharmacode,
    PharmacodeTwoTrack,
    UPU4State,
    CanadaPost,
    HanXin,
    Mailmark,
    CEPNet
}

public enum DecodingSpeed
{
    Fast,
    Normal,
    Slow,
    Rigorous
}

/// <summary>
/// How a symbology's decoder reads a barcode (BarkoderView.SetBarcodeTypeDecodingMethod). Android, iOS and Windows.
/// </summary>
public enum DecodingMethod
{
    Default,
    Segmented,
    Line,
    LineAndSegmented
}

/// <summary>
/// The kind of ML model the BarkoderGlobal ML model methods work on (Barkoder.BKModelType). Android, iOS and Windows.
/// </summary>
public enum MLModelType
{
    Locator,
    MrzOcr
}

/// <summary>
/// The SDK's app-wide options (BarkoderGlobal.SetGlobalOption, Barkoder.Config.GlobalOption_* on Android). The values
/// are the SDK's own. Android, iOS and Windows.
/// </summary>
public enum GlobalOption
{
    SetMaximumThreads = 0,
    UseGPU = 1,
    MulticodeCachingEnabled = 2,
    MulticodeCachingDuration = 3,
    LazyInitEnable = 4,
    ResultLocationPreview = 5,
    DisableGPUCompletely = 6,
    /// <summary>The ML locator's input size at DecodingSpeed.Fast: its long side in pixels, 0 for the built-in one. Set it before the scanner starts.</summary>
    MLInputSizeFast = 7,
    /// <summary>The ML locator's input size at DecodingSpeed.Normal (as <see cref="MLInputSizeFast"/>).</summary>
    MLInputSizeNormal = 8,
    /// <summary>The ML locator's input size at DecodingSpeed.Slow (as <see cref="MLInputSizeFast"/>).</summary>
    MLInputSizeSlow = 9,
    /// <summary>The ML locator's input size at DecodingSpeed.Rigorous (as <see cref="MLInputSizeFast"/>).</summary>
    MLInputSizeRigorous = 10,
    /// <summary>The CPU threads for decoding in all (default 4, at most the cores; 0 for no limit).</summary>
    SetMaximumTotalThreads = 11
}

/// <summary>
/// Whether a scan layout can be accepted yet (ScanLayoutState.AcceptState). Android, iOS and Windows.
/// </summary>
public enum ScanLayoutAcceptState
{
    Waiting,
    Required,
    Complete
}

public enum FormattingType
{
    Disabled,
    Automatic,
    GS1,
    AAMVA,
    SADL,
    BCBP
}

public enum BarkoderRoiCenterMark
{
    NONE,
    POINT,
    CROSSHAIR
}

public enum MsiChecksumType
{
    Disabled,
    Mod10,
    Mod11,
    Mod1010,
    Mod1110,
    Mod11IBM,
    Mod1110IBM
}


