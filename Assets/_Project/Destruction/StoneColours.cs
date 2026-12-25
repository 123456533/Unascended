using Unity.Mathematics;

namespace Unascended.Destruction
{
    /// <summary>
    /// Where the colours of stone are in the tiny image Art/Textures/StoneColours.png (draw-call slice D2). Every corner of a
    /// drawn mesh points at one of them (a UV: a place in an image, 0 to 1 across and up), so one material draws both
    /// colours. The image is one row of squares. The places are the middles of the squares, so a colour can't pick up any of the next one.
    /// </summary>
    public static class StoneColours
    {
        /// <summary>Number of squares in the image, side by side.</summary>
        public const int Count = 2;

        /// <summary>The lighter colour of the surface the stone always had.</summary>
        public static readonly float2 Outside = Middle(0);

        /// <summary>The darker colour of faces made by breaking.</summary>
        public static readonly float2 Interior = Middle(1);

        private static float2 Middle(int square) => new float2((square + 0.5f) / Count, 0.5f);
    }
}
