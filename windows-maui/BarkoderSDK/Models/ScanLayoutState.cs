namespace Barkoder.Windows.Models
{
    /// <summary>
    /// Where the scan layout's label being collected stands (BarkoderView.ScanLayoutStateChanged), as Android's
    /// ScanLayoutState: how many of its fields are read, which are still missing, whether it can be accepted or reset.
    /// Only while a label is collected (a scan layout set, in AR mode, without close on result); <see cref="Empty"/>
    /// otherwise.
    /// </summary>
    public sealed class ScanLayoutState
    {
        /// <summary>No label: nothing to accept or reset.</summary>
        public static readonly ScanLayoutState Empty = new(ScanLayoutAcceptState.Waiting, false, 0, 0,
            Array.Empty<string>(), null);

        /// <summary>A state as the view reports it.</summary>
        public ScanLayoutState(ScanLayoutAcceptState acceptState, bool canReset, int fieldsRead, int fieldCount,
            IReadOnlyList<string> missing, BarcodeResult? label)
        {
            AcceptState = acceptState;
            CanReset = canReset;
            FieldsRead = fieldsRead;
            FieldCount = fieldCount;
            Missing = missing;
            Label = label;
        }

        /// <summary>Whether the label can be accepted yet (the Accept button's state).</summary>
        public ScanLayoutAcceptState AcceptState { get; }

        /// <summary>Whether there is anything to reset: a field read, or a layout error.</summary>
        public bool CanReset { get; }

        /// <summary>The fields read (status "ok" or "corrected").</summary>
        public int FieldsRead { get; }

        /// <summary>The label's fields.</summary>
        public int FieldCount { get; }

        /// <summary>The fields the decoder still waits for (formattedJSON "missing").</summary>
        public IReadOnlyList<string> Missing { get; }

        /// <summary>The label's result so far (type Layout); null before anything is read.</summary>
        public BarcodeResult? Label { get; }

        /// <summary>
        /// Whether the two states show the same, as Android compares them before one is reported: the label by its
        /// text (a new frame's result of the same label is no change).
        /// </summary>
        internal bool SameAs(ScanLayoutState other) =>
            AcceptState == other.AcceptState && CanReset == other.CanReset && FieldsRead == other.FieldsRead &&
            FieldCount == other.FieldCount && Missing.SequenceEqual(other.Missing) &&
            (Label == null) == (other.Label == null) &&
            (Label == null || string.Equals(Label.TextualData, other.Label!.TextualData, StringComparison.Ordinal));

        /// <summary>The state for logs.</summary>
        public override string ToString() =>
            $"ScanLayoutState({AcceptState}, canReset={CanReset}, {FieldsRead}/{FieldCount}, missing=[{string.Join(", ", Missing)}])";
    }
}
