using UnityEngine;

namespace StudioNav
{
    /// <summary>
    /// The QR code printed in qr.pdf (33 x 33 modules, 150 mm wide without the white margin).
    /// The app tracks this exact picture with ARCore image tracking, so it must match the print.
    /// </summary>
    public static class StudioQr
    {
        public static readonly string[] Modules =
        {
            "111111100100011011111101001111111",
            "100000100111111111000110101000001",
            "101110101010010001101101101011101",
            "101110101111001110001010001011101",
            "101110101011100101100001001011101",
            "100000101100101110101110001000001",
            "111111101010101010101010101111111",
            "000000001100100100100100100000000",
            "101111100000111111001010101111100",
            "001000001011101010011001001101101",
            "000101101000100110101010011010110",
            "011010001101001010000110001011110",
            "000011101001000000110010110111001",
            "111001010001101110001111001001011",
            "100110110110000000010000011001010",
            "000101000110001010011101011010100",
            "001101101011000001010010010110001",
            "100101001100100001111111001101101",
            "100011100001000111001000000110110",
            "000011011111110011111101010111100",
            "101000111010010010001001110111010",
            "100100010100000100100101011101001",
            "101111111101110111101000000111110",
            "100111011011100100100110110101100",
            "100101111010110101100011111110000",
            "000000001001010010111010100010101",
            "111111100100010110100011101010110",
            "100000101111010100011111100011110",
            "101110101110011000110100111111010",
            "101110101110101111001101110010111",
            "101110101110100001010000011101100",
            "100000100100010010111100010011100",
            "111111101000110001010001101101010"
        };

        /// <summary>White margin added around the code, in modules (the paper is white there too).</summary>
        public const int Margin = 2;

        /// <summary>Picture width divided by the width of the black code.</summary>
        public static float WidthFactor => (Modules.Length + 2f * Margin) / Modules.Length;

        public static Texture2D CreateTexture(int pixelsPerModule = 12)
        {
            int n = Modules.Length + 2 * Margin;
            int size = n * pixelsPerModule;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "StudioQR";
            tex.filterMode = FilterMode.Point;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                // Texture rows go bottom-up, module rows top-down.
                int row = (size - 1 - y) / pixelsPerModule - Margin;
                for (int x = 0; x < size; x++)
                {
                    int col = x / pixelsPerModule - Margin;
                    bool black = row >= 0 && row < Modules.Length && col >= 0 && col < Modules.Length
                                 && Modules[row][col] == '1';
                    byte v = black ? (byte)0 : (byte)255;
                    px[y * size + x] = new Color32(v, v, v, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }
    }
}
