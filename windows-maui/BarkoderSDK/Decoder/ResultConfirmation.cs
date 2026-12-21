using Barkoder.Windows.Models;

namespace Barkoder.Windows.Decoder
{
    /// <summary>
    /// Passes a barcode through only after it has been decoded BarkoderConfig.ResultConfirmationCount times and has
    /// stayed in view for BarkoderConfig.ResultConfirmationMinDurationMs, counting each barcode separately.
    /// A barcode not decoded for longer than ResultConfirmationTimeoutMs starts its confirmation again, and so does one
    /// not confirmed yet that has not been decoded for ResultConfirmationResetOnNewBarcodeMs while other barcodes are
    /// (the user moved on). State belongs to one scanning session and is cleared with Reset.
    /// A port of Android's BKDResultConfirmation.
    /// </summary>
    internal sealed class ResultConfirmation
    {
        private const string DocumentTypeName = "Document";
        private const string OcrTextTypeName = "OCR Text";

        private sealed class Entry
        {
            public long FirstSeenMs;
            public long LastSeenMs;
            public int Count;
            public bool IsConfirmed;
        }

        private readonly Dictionary<string, Entry> _entries = new();
        private readonly object _lock = new();

        public static bool IsEnabled(int confirmationCount, int minDurationMs)
            => confirmationCount > 1 || minDurationMs > 0;

        /// <summary>
        /// Filters one decoded frame's results. Returns the confirmed ones, in input order. Everything passes when
        /// both count is 1 or less and duration is 0 or less.
        /// </summary>
        public BarcodeResult[] ConfirmedResults(BarcodeResult[] results, int confirmationCount, int minDurationMs,
            int timeoutMs, int resetOnNewMs, long nowMs)
        {
            if (results == null || !IsEnabled(confirmationCount, minDurationMs))
                return results ?? Array.Empty<BarcodeResult>();

            lock (_lock)
            {
                if (timeoutMs > 0)
                {
                    foreach (var key in _entries.Where(e => nowMs - e.Value.LastSeenMs > timeoutMs)
                                 .Select(e => e.Key).ToList())
                        _entries.Remove(key);
                }

                var output = new List<BarcodeResult>(results.Length);
                var countedKeys = new HashSet<string>();

                foreach (var result in results)
                {
                    if (result == null)
                        continue;

                    if (IsExempt(result))
                    {
                        output.Add(result);
                        continue;
                    }

                    var key = Key(result);
                    _entries.TryGetValue(key, out var entry);

                    if (countedKeys.Add(key))
                    {
                        if (entry == null)
                        {
                            entry = new Entry { FirstSeenMs = nowMs };
                            _entries[key] = entry;
                        }
                        entry.LastSeenMs = nowMs;
                        entry.Count++;
                        if (entry.Count >= confirmationCount && nowMs - entry.FirstSeenMs >= minDurationMs)
                            entry.IsConfirmed = true;
                    }

                    if (entry != null && entry.IsConfirmed)
                        output.Add(result);
                }

                // The user moved on to other barcodes: one still being confirmed that they left starts over at its
                // next decode
                if (resetOnNewMs > 0 && countedKeys.Count > 0)
                {
                    foreach (var key in _entries
                                 .Where(e => !e.Value.IsConfirmed && !countedKeys.Contains(e.Key)
                                             && nowMs - e.Value.LastSeenMs >= resetOnNewMs)
                                 .Select(e => e.Key).ToList())
                        _entries.Remove(key);
                }

                return output.ToArray();
            }
        }

        /// <summary>
        /// Whether the barcode has been confirmed in this session. Only meaningful while confirmation is enabled.
        /// </summary>
        public bool IsConfirmed(BarcodeResult result)
        {
            if (result == null)
                return false;
            if (IsExempt(result))
                return true;

            lock (_lock)
                return _entries.TryGetValue(Key(result), out var entry) && entry.IsConfirmed;
        }

        public void Reset()
        {
            lock (_lock)
                _entries.Clear();
        }

        // Their text changes between frames, so they could never be confirmed
        private static bool IsExempt(BarcodeResult result)
            => result.BarcodeTypeName == DocumentTypeName || result.BarcodeTypeName == OcrTextTypeName;

        private static string Key(BarcodeResult result) => result.TextualData + "_" + result.BarcodeTypeName;
    }
}
