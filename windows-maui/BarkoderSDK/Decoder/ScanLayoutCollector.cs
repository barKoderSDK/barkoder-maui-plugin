using System.Globalization;
using System.Text.Json;
using Barkoder.Windows.Models;

namespace Barkoder.Windows.Decoder
{
    /// <summary>
    /// A field of a scan layout's label (formattedJSON "fields"), as Android's BarkoderView reads it.
    /// </summary>
    internal sealed class ScanLayoutField
    {
        public ScanLayoutField(string id, bool isBarcode, string status, string? display, float[]? corners, float[]? expected)
        {
            Id = id;
            IsBarcode = isBarcode;
            Status = status;
            Display = display;
            Corners = corners;
            Expected = expected;
        }

        public string Id { get; }

        /// <summary>The anchor (type "barcode"), not a text field.</summary>
        public bool IsBarcode { get; }

        /// <summary>"ok", "corrected", "unconfirmed", ... ("" when the JSON has none).</summary>
        public string Status { get; }

        /// <summary>Its "display", else its "value"; null when empty.</summary>
        public string? Display { get; }

        /// <summary>Where it was read: x0, y0 .. x3, y3 in frame pixels; null if it has no place.</summary>
        public float[]? Corners { get; }

        /// <summary>Where the layout expects it (formattedJSON "expected"), same form; null if not given.</summary>
        public float[]? Expected { get; }

        /// <summary>Its value is settled: "ok", or "corrected" to fit the layout's rules.</summary>
        public bool IsRead => Status == "ok" || Status == "corrected";

        /// <summary>A value is shown, not confirmed by enough frames yet.</summary>
        public bool IsUnconfirmedWithValue => Status == "unconfirmed" && !string.IsNullOrEmpty(Display);

        /// <summary>Anything read: settled, or shown and waiting for confirmation.</summary>
        public bool HasValue => IsRead || IsUnconfirmedWithValue;
    }

    /// <summary>
    /// A scan layout's label as one frame returned it (a result of type Layout), read the way Android's BarkoderView
    /// reads it: its extras "layout", "layout_error", "layout_closeup", "layout_complete" and the fields, missing ones
    /// and "complete" of its formattedJSON.
    /// </summary>
    internal sealed class ScanLayoutLabel
    {
        private ScanLayoutLabel(BarcodeResult result, string? layoutName, string? error, string? anchorText,
            float[]? anchorCorners, bool isCloseup, bool isComplete, IReadOnlyList<ScanLayoutField> fields,
            IReadOnlyList<string> missing)
        {
            Result = result;
            LayoutName = layoutName;
            Error = error;
            AnchorText = anchorText;
            AnchorCorners = anchorCorners;
            IsCloseup = isCloseup;
            IsComplete = isComplete;
            Fields = fields;
            Missing = missing;
        }

        public BarcodeResult Result { get; }

        /// <summary>The layout's name (extra "layout"), null without one.</summary>
        public string? LayoutName { get; }

        /// <summary>The layout can't be used (extra "layout_error"): the message; null otherwise.</summary>
        public string? Error { get; }

        /// <summary>The anchor barcode's text (its field's value, else raw); null without an anchor field.</summary>
        public string? AnchorText { get; }

        /// <summary>The anchor's corners, x0, y0 .. x3, y3 in frame pixels; null if unknown.</summary>
        public float[]? AnchorCorners { get; }

        public bool IsCloseup { get; }

        /// <summary>The decoder calls the label complete (extra layout_complete "1" or formattedJSON "complete").</summary>
        public bool IsComplete { get; }

        public IReadOnlyList<ScanLayoutField> Fields { get; }

        public IReadOnlyList<string> Missing { get; }

        /// <summary>Every field read (and there is at least one).</summary>
        public bool AllRead => Fields.Count > 0 && Fields.All(f => f.IsRead);

        /// <summary>
        /// Whether the label is in a frame of this size: its anchor's centre inside it, or (without an anchor place)
        /// a field with a value and a place. Never for a layout error.
        /// </summary>
        public bool IsInFrame(int width, int height)
        {
            if (Error != null) return false;
            if (AnchorCorners is { } c)
            {
                float cx = (c[0] + c[2] + c[4] + c[6]) / 4f;
                float cy = (c[1] + c[3] + c[5] + c[7]) / 4f;
                return cx >= 0 && cy >= 0 && cx <= width && cy <= height;
            }
            return Fields.Any(f => f.HasValue && f.Corners != null);
        }

        /// <summary>The state the buttons and ScanLayoutStateChanged show for this label (Android ScanLayoutState).</summary>
        public ScanLayoutState ToState()
        {
            var acceptState = Error != null ? ScanLayoutAcceptState.Waiting
                : AllRead ? ScanLayoutAcceptState.Complete
                : IsComplete ? ScanLayoutAcceptState.Required
                : ScanLayoutAcceptState.Waiting;
            bool canReset = Error != null || Fields.Any(f => f.HasValue);
            return new ScanLayoutState(acceptState, canReset, Fields.Count(f => f.IsRead), Fields.Count,
                Missing.ToArray(), Result);
        }

        /// <summary>The label of a result of type Layout; null for any other result.</summary>
        public static ScanLayoutLabel? FromResult(BarcodeResult? result)
        {
            if (result == null || result.BarcodeType != DecoderType.Layout)
                return null;

            var extra = result.Extra ?? new Dictionary<string, string>();
            var error = Extra(extra, "layout_error");
            var layoutName = Extra(extra, "layout");
            var isCloseup = Extra(extra, "layout_closeup") == "1";
            var isComplete = Extra(extra, "layout_complete") == "1";

            string? anchorText = null;
            float[]? anchorCorners = null;
            var fields = new List<ScanLayoutField>();
            var missing = new List<string>();

            if (Extra(extra, "formattedJSON") is { } json)
            {
                // As Android: what was read before a malformed part stays
                try
                {
                    using var document = JsonDocument.Parse(json);
                    var root = document.RootElement;
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        if (root.TryGetProperty("complete", out var complete) && IsTrue(complete))
                            isComplete = true;

                        if (root.TryGetProperty("missing", out var missingArray) && missingArray.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var item in missingArray.EnumerateArray())
                            {
                                if (item.ValueKind != JsonValueKind.Null)
                                    missing.Add(item.ValueKind == JsonValueKind.String ? item.GetString() ?? "" : item.GetRawText());
                            }
                        }

                        if (root.TryGetProperty("fields", out var fieldsObject) && fieldsObject.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var property in fieldsObject.EnumerateObject())
                            {
                                var field = property.Value;
                                if (field.ValueKind != JsonValueKind.Object)
                                    continue;

                                var id = property.Name;
                                bool isBarcode = Text(field, "type") == "barcode";
                                var display = NonEmpty(field, "display") ?? NonEmpty(field, "value");
                                var corners = Floats(field, "location") ?? LocationFromExtras(result, id);
                                var status = Text(field, "status") ?? "";
                                var expected = Floats(field, "expected");
                                fields.Add(new ScanLayoutField(id, isBarcode, status, display, corners, expected));

                                // The first barcode field is the anchor
                                if (isBarcode && anchorText == null)
                                {
                                    anchorText = NonEmpty(field, "value") ?? NonEmpty(field, "raw");
                                    anchorCorners = corners;
                                }
                            }
                        }
                    }
                }
                catch (JsonException)
                {
                }
            }

            return new ScanLayoutLabel(result, layoutName, error, anchorText, anchorCorners, isCloseup, isComplete,
                fields, missing);
        }

        private static string? Extra(Dictionary<string, string> extra, string key) =>
            extra.TryGetValue(key, out var value) ? value : null;

        private static bool IsTrue(JsonElement value) => value.ValueKind == JsonValueKind.True ||
            (value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), "true", StringComparison.OrdinalIgnoreCase));

        // A member as text, as org.json's optString: strings as they are, numbers and booleans written out
        private static string? Text(JsonElement obj, string name)
        {
            if (!obj.TryGetProperty(name, out var value))
                return null;
            return value.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                JsonValueKind.String => value.GetString(),
                _ => value.GetRawText()
            };
        }

        private static string? NonEmpty(JsonElement obj, string name) => Text(obj, name) is { Length: > 0 } s ? s : null;

        // The first 8 numbers of an array (x0, y0 .. x3, y3); null if fewer or one is not a number
        private static float[]? Floats(JsonElement obj, string name)
        {
            if (!obj.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array || array.GetArrayLength() < 8)
                return null;
            var values = new float[8];
            int i = 0;
            foreach (var item in array.EnumerateArray())
            {
                if (i == 8) break;
                if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var d))
                    values[i++] = (float)d;
                else if (item.ValueKind == JsonValueKind.String &&
                         double.TryParse(item.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    values[i++] = (float)d;
                else
                    return null;
            }
            return values;
        }

        // A field's corners from the result's locations (extra "location_<field id>")
        private static float[]? LocationFromExtras(BarcodeResult result, string fieldId)
        {
            if (result.MrzLocations == null)
                return null;
            foreach (var (name, location) in result.MrzLocations)
            {
                if (name != fieldId && name != "location_" + fieldId)
                    continue;
                return new[]
                {
                    location.TopLeft.X, location.TopLeft.Y, location.TopRight.X, location.TopRight.Y,
                    location.BottomRight.X, location.BottomRight.Y, location.BottomLeft.X, location.BottomLeft.Y
                };
            }
            return null;
        }
    }

    /// <summary>
    /// The label a scan layout collects over the frames in AR mode, a port of Android's BarkoderView scan layout
    /// collector: it follows one label at a time (its layout and anchor text), takes the one nearest the frame's centre
    /// when none is followed yet, remembers the frame it was last seen in, and says when it may be accepted by itself
    /// (BarkoderARConfig.ScanLayoutAutoAccept: every field read, or complete and collected for 10 s). Layout errors
    /// are passed on once each. Not thread-safe: the caller locks.
    /// </summary>
    internal sealed class ScanLayoutCollector
    {
        /// <summary>Another label may be taken this long after the followed one was last seen.</summary>
        private const long SwitchLabelAfterMs = 150;

        /// <summary>A label away this long may be accepted by itself again.</summary>
        private const long RearmAutoAcceptAfterMs = 300;

        /// <summary>A complete label with fields still missing is accepted by itself after this long.</summary>
        private const long AutoAcceptRequiredAfterMs = 10000;

        private string? _layoutName;
        private string? _anchorText;
        private long _lastSeenMs;
        private bool _active;
        private ScanLayoutLabel? _label;
        private (byte[] Data, int Width, int Height)? _frame;
        private long _firstSeenMs;
        private bool _autoAccepted;
        private readonly HashSet<string> _reportedErrors = new();

        /// <summary>What one frame's labels did.</summary>
        internal sealed class Outcome
        {
            /// <summary>A new label is followed from this frame on.</summary>
            public bool NewLabel;
            /// <summary>The label followed now (null: none).</summary>
            public ScanLayoutLabel? Label;
            /// <summary>This frame had the label followed.</summary>
            public bool Picked;
            /// <summary>This frame had it in view.</summary>
            public bool InFrame;
            /// <summary>It may be accepted now by itself (BarkoderARConfig.ScanLayoutAutoAccept).</summary>
            public bool AutoAccept;
            /// <summary>Layout errors not passed on before (results with extra "layout_error").</summary>
            public readonly List<BarcodeResult> Errors = new();
        }

        /// <summary>The label followed now; null when none.</summary>
        public ScanLayoutLabel? Label => _label;

        /// <summary>One frame's labels (its results of type Layout).</summary>
        public Outcome Update(IReadOnlyList<ScanLayoutLabel> labels, long nowMs, int width, int height,
            (byte[] Data, int Width, int Height)? frame, bool autoAccept)
        {
            var outcome = new Outcome();
            ScanLayoutLabel? picked = null;
            var candidates = new List<ScanLayoutLabel>();

            foreach (var label in labels)
            {
                if (label == null) continue;
                if (label.Error != null)
                {
                    if (_reportedErrors.Add(label.Error))
                        outcome.Errors.Add(label.Result);
                    continue;
                }
                if (Continues(label))
                {
                    // The one with an anchor place, if the frame has both
                    if (picked == null || (picked.AnchorCorners == null && label.AnchorCorners != null))
                        picked = label;
                }
                else if (label.AnchorText != null && label.AnchorCorners != null && label.IsInFrame(width, height))
                {
                    candidates.Add(label);
                }
            }

            if (picked == null && candidates.Count > 0 && (!_active || nowMs - _lastSeenMs > SwitchLabelAfterMs))
            {
                picked = NearestToCentre(candidates, width, height);
                _layoutName = picked.LayoutName;
                _anchorText = picked.AnchorText;
                _active = true;
                _lastSeenMs = nowMs;
                _frame = null;
                _firstSeenMs = 0;
                _autoAccepted = false;
                outcome.NewLabel = true;
            }

            if (picked != null)
            {
                _label = picked;
                outcome.Picked = true;
                outcome.InFrame = picked.IsInFrame(width, height);
                if (outcome.InFrame)
                {
                    if (nowMs - _lastSeenMs > RearmAutoAcceptAfterMs)
                        _autoAccepted = false;
                    _lastSeenMs = nowMs;
                    if (frame != null)
                        _frame = frame;
                    if (_firstSeenMs == 0)
                        _firstSeenMs = nowMs;
                    outcome.AutoAccept = autoAccept && !_autoAccepted &&
                        (picked.AllRead || (picked.IsComplete && nowMs - _firstSeenMs >= AutoAcceptRequiredAfterMs));
                }
            }

            outcome.Label = _label;
            return outcome;
        }

        /// <summary>
        /// Takes the label to hand over (Accept): only one without an error that is complete or has every field read.
        /// The label is forgotten (its anchor stays followed); <paramref name="auto"/>: it was accepted by itself, so
        /// not again until it leaves the view.
        /// </summary>
        public (ScanLayoutLabel Label, (byte[] Data, int Width, int Height)? Frame)? TryAccept(bool auto)
        {
            var label = _label;
            if (label == null || label.Error != null || !(label.IsComplete || label.AllRead))
                return null;
            var frame = _frame;
            ClearLabel();
            if (auto)
                _autoAccepted = true;
            return (label, frame);
        }

        /// <summary>Forgets the label collected (Reset, Accept); the anchor followed stays.</summary>
        public void ClearLabel()
        {
            _label = null;
            _frame = null;
            _firstSeenMs = 0;
        }

        /// <summary>Forgets everything: no label followed, errors may be passed on again.</summary>
        public void Reset()
        {
            ClearLabel();
            _active = false;
            _layoutName = null;
            _anchorText = null;
            _lastSeenMs = 0;
            _autoAccepted = false;
            _reportedErrors.Clear();
        }

        // The label followed: same layout, and the same anchor text (a label without one: without an anchor place)
        private bool Continues(ScanLayoutLabel label)
        {
            if (!_active || label.LayoutName != _layoutName)
                return false;
            return label.AnchorText != null ? label.AnchorText == _anchorText : label.AnchorCorners == null;
        }

        private static ScanLayoutLabel NearestToCentre(List<ScanLayoutLabel> labels, int width, int height)
        {
            var nearest = labels[0];
            double best = double.MaxValue;
            foreach (var label in labels)
            {
                var c = label.AnchorCorners!;
                double dx = (c[0] + c[2] + c[4] + c[6]) / 4.0 - width / 2.0;
                double dy = (c[1] + c[3] + c[5] + c[7]) / 4.0 - height / 2.0;
                double distance = dx * dx + dy * dy;
                if (distance < best)
                {
                    best = distance;
                    nearest = label;
                }
            }
            return nearest;
        }
    }
}
