using UnityEngine;

namespace RageRoom
{
    /// <summary>Works out the biggest text size that fits a box, so a long setting name shrinks instead of spilling out.</summary>
    public static class UiLabel
    {
        const float LineHeight = 1.2f; // a line is this many times the font size tall
        const float FallbackAdvance = 0.55f; // with no font, a character is this many times the size wide

        /// <summary>The width of one line of 'text' at 'size', from the font's own glyph widths (or an estimate with no font).</summary>
        public static float Measure(string text, Font font, int size)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float width = 0f;
            if (font != null) font.RequestCharactersInTexture(text, size);
            for (int i = 0; i < text.Length; i++)
            {
                if (font != null && font.GetCharacterInfo(text[i], out CharacterInfo info, size)) width += info.advance;
                else width += size * FallbackAdvance;
            }
            return width;
        }

        /// <summary>The largest size from 'maxSize' down to 'minSize' at which one line fits the box's width and height. 'minSize' if none does.</summary>
        public static int Fit(string text, Rect box, Font font, int maxSize, int minSize)
        {
            if (minSize > maxSize) minSize = maxSize;
            for (int size = maxSize; size > minSize; size--)
                if (size * LineHeight <= box.height && Measure(text, font, size) <= box.width) return size;
            return minSize;
        }
    }
}
