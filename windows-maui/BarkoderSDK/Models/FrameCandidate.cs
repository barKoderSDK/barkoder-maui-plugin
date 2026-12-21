namespace Barkoder.Windows.Models
{
    /// <summary>
    /// A region of the last decoded frame where the decoder's candidate detection found something that may be a
    /// barcode (BarkoderConfig.FrameCandidatesEnabled). Mirrors Barkoder.FrameCandidate on Android.
    /// </summary>
    public class FrameCandidate
    {
        /// <summary>The candidate's id, kept while the decoder follows it from frame to frame.</summary>
        public int Id { get; set; }

        /// <summary>The candidate's corners, in frame pixels.</summary>
        public PointF[] Points { get; set; } = Array.Empty<PointF>();

        /// <summary>The decoder's state of the candidate.</summary>
        public int State { get; set; }

        /// <summary>How long the decoder has followed the candidate, ms.</summary>
        public int AgeMs { get; set; }

        /// <summary>In how many frames the candidate was found.</summary>
        public int Frames { get; set; }

        /// <summary>How likely the candidate is a barcode.</summary>
        public float Score { get; set; }

        /// <summary>The symbology class the decoder thinks the candidate is.</summary>
        public int SymbologyClass { get; set; }

        /// <summary>The probability of each symbology class.</summary>
        public float[] ClassProb { get; set; } = Array.Empty<float>();

        /// <summary>The probability that the candidate is a direct part marking.</summary>
        public float DpmProb { get; set; }
    }
}
