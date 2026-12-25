using System.Globalization;

namespace Unascended.Destruction
{
    /// <summary>
    /// One number worked out from every byte of a text or file, so a change shows up: the published FNV-1a sum, 64 bits. It finds
    /// damage by accident or by hand. It is no lock: whoever knows the sum can work out a new one.
    /// Never change it: saves hold its results.
    /// </summary>
    public static class Checksum
    {
        /// <summary>Always this many characters, 0-9 and a-f.</summary>
        public const int Length = 16;

        public static string Of(byte[] bytes)
        {
            ulong sum = 14695981039346656037UL;
            unchecked
            {
                foreach (byte b in bytes) sum = (sum ^ b) * 1099511628211UL;
            }
            return sum.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
