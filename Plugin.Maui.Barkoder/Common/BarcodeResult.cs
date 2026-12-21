

namespace Plugin.Maui.Barkoder.Handlers
{
    public class BarcodeResult
    {
        public string TextualData { get; set; }
        public string BarcodeTypeName { get; set; }
        public Dictionary<string, object>? Extra { get; set; } // Updated to match React structure
        public string CharacterSet { get; set; }
        public List<ImageData> MrzImages { get; set; }
        public BarcodeLocation Location { get; set; }
        public string BinaryDataAsBase64 { get; set; }
        public string SadlImageAsBase64 { get; set; } = "";
        public bool IsMatched { get; set; }

        public BarcodeResult(string textualData, string barcodeTypeName, Dictionary<string, object>? extra, string characterSet, List<ImageData> mrzImages, BarcodeLocation location, string binaryDataAsBase64, string sadlImageAsBase64, bool isMatched = false)
        {
            TextualData = textualData;
            BarcodeTypeName = barcodeTypeName;
            Extra = extra;
            CharacterSet = characterSet;

            MrzImages = mrzImages;
            Location = location;
            BinaryDataAsBase64 = binaryDataAsBase64;
            SadlImageAsBase64 = sadlImageAsBase64;
            IsMatched = isMatched;
        }
    }

    public class ImageData
    {
        public string Name { get; set; }
        public ImageSource Image { get; set; }

        public ImageData(string name, ImageSource image)
        {
            Name = name;
            Image = image;
        }
    }
    public class BarcodeLocation
    {
        public List<BarcodePoint> Points { get; set; } = new();
        public string LocationName { get; set; }
    }

    public class BarcodePoint
    {
        public float X { get; set; }
        public float Y { get; set; }

        public BarcodePoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Where a scan layout stands (BarkoderView.ScanLayoutStateChanged): how many of its fields are read, which are
    /// still missing, and whether it can be accepted or reset.
    /// </summary>
    public class ScanLayoutState
    {
        public Plugin.Maui.Barkoder.Enums.ScanLayoutAcceptState AcceptState { get; set; }
        public bool CanReset { get; set; }
        public int FieldsRead { get; set; }
        public int FieldCount { get; set; }
        public List<string> Missing { get; set; } = new();
        /// <summary>The layout's result so far; null before anything is read.</summary>
        public BarcodeResult? Label { get; set; }
    }
}