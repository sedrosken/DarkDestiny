using System.Collections.Generic;

namespace ACE.Server.WorldObjects
{
    /// <summary>
    /// Custom dyes (2026-12-08, see claude/CUSTOM_DYE_GUIDE.md).
    /// A custom dye sets an item's PaletteTemplate (PropertyInt 3) to a number from 1000 up. Armor ClothingBases don't have
    /// those numbers, so Creature_Networking.CalculateObjDesc falls back to the armor's FIRST palette template ranges —
    /// and this swaps the PaletteSet of each of those ranges for ours: range 0 = base color, every later range = trim color.
    /// Works on every armor without touching any ClothingBase. Palettes/sets are new dat ids (CustomDyePalettes tool).
    /// To add a dye: add a line here + make its palettes/sets in the dat.
    /// </summary>
    partial class Player
    {
        private static readonly Dictionary<int, (uint baseSet, uint trimSet)> CustomDyes = new()
        {
            { 1001, (0x0F00FF00, 0x0F00FF01) },   // teal base #00D1D1 / purple trim #55277C
            { 1002, (0x0F00FF02, 0x0F00FF03) },   // pink base #DC3FC4 / navy trim #002544
            { 1003, (0x0F00FF04, 0x0F00FF05) },   // neon green #39FF14 / vivid violet #8F00FF
            { 1004, (0x0F00FF06, 0x0F00FF07) },   // electric magenta #FF00CC / bright white #FFFFFF
            { 1005, (0x0F00FF08, 0x0F00FF09) },   // blaze orange #FF6A00 / electric blue #00B3FF
            { 1006, (0x0F00FF0A, 0x0F00FF0B) },   // laser yellow #FFF200 / deep purple #5B00B5
            { 1007, (0x0F00FF0C, 0x0F00FF0D) },   // cyber cyan #00FFF0 / hot pink #FF1493
            { 1008, (0x0F00FF0E, 0x0F00FF0F) },   // crimson #FF1A1A / gold #FFC300
            { 1009, (0x0F00FF10, 0x0F00FF11) },   // toxic lime #B6FF00 / royal blue #1E3CFF
            { 1010, (0x0F00FF12, 0x0F00FF13) },   // ultraviolet #7A00FF / acid yellow #E5FF00
            { 1011, (0x0F00FF14, 0x0F00FF15) },   // ice white #EAF6FF / electric blue #0066FF
            { 1012, (0x0F00FF16, 0x0F00FF17) },   // lava orange #FF4500 / charcoal black #1A1A1A
            { 1013, (0x0F00001D, 0x0F00001D) },   // all purple, stock palette 0x04000475 at shade 0.925 (no dat)
            { 1014, (0x0F00FF18, 0x0F00FF19) },   // blue #059AF0 / burnt orange #C43A03
        };

        /// <summary>Our PaletteSet for color range 'rangeIndex' of a custom dye template, or null for a normal template.</summary>
        public static uint? CustomDyePaletteSet(int paletteTemplate, int rangeIndex)
        {
            if (!CustomDyes.TryGetValue(paletteTemplate, out var d))
                return null;
            return rangeIndex == 0 ? d.baseSet : d.trimSet;
        }
    }
}
