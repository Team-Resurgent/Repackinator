using System.Text;

namespace Repackinator.Core.Helpers
{
    /// <summary>
    /// Puts the game's title image into an attach XBE. hermes.xbe holds a 128x128 BMP that is replaced with the
    /// converted image; hermes-menu.xbe (trainer attach) holds an XPR texture instead, so the game's own XPR is
    /// copied in when it fits.
    /// </summary>
    public static class AttachImageHelper
    {
        private const uint XprMagic = 0x30525058; // "XPR0"

        public static bool TryReplaceTitleImage(byte[] attach, byte[]? gameXpr, byte[]? image)
        {
            try
            {
                if (image != null && XboxToolkit.XbeUtility.TryReplaceXbeTitleImage(attach, image))
                {
                    return true;
                }
            }
            catch
            {
                // Fall through to the raw XPR copy.
            }
            return TryCopyXprTitleImage(attach, gameXpr);
        }

        public static bool TryCopyXprTitleImage(byte[] attach, byte[]? xpr)
        {
            if (xpr == null || xpr.Length < 4 || BitConverter.ToUInt32(xpr, 0) != XprMagic)
            {
                return false;
            }
            if (!TryFindSection(attach, "$$XTIMAGE", out var rawAddress, out var rawSize))
            {
                return false;
            }
            if (xpr.Length > rawSize || rawAddress + rawSize > attach.Length || BitConverter.ToUInt32(attach, rawAddress) != XprMagic)
            {
                return false;
            }
            Array.Copy(xpr, 0, attach, rawAddress, xpr.Length);
            Array.Clear(attach, rawAddress + xpr.Length, rawSize - xpr.Length);
            return true;
        }

        private static bool TryFindSection(byte[] xbe, string name, out int rawAddress, out int rawSize)
        {
            rawAddress = 0;
            rawSize = 0;
            if (xbe.Length < 0x178)
            {
                return false;
            }
            var baseAddress = BitConverter.ToUInt32(xbe, 0x104);
            var sections = BitConverter.ToUInt32(xbe, 0x11C);
            var table = (long)BitConverter.ToUInt32(xbe, 0x120) - baseAddress;
            for (var i = 0; i < sections; i++)
            {
                var offset = table + i * 56;
                if (offset < 0 || offset + 56 > xbe.Length)
                {
                    return false;
                }
                var nameOffset = (long)BitConverter.ToUInt32(xbe, (int)offset + 20) - baseAddress;
                if (nameOffset < 0 || nameOffset >= xbe.Length)
                {
                    continue;
                }
                var end = (int)nameOffset;
                while (end < xbe.Length && xbe[end] != 0)
                {
                    end++;
                }
                if (Encoding.ASCII.GetString(xbe, (int)nameOffset, end - (int)nameOffset) == name)
                {
                    rawAddress = (int)BitConverter.ToUInt32(xbe, (int)offset + 12);
                    rawSize = (int)BitConverter.ToUInt32(xbe, (int)offset + 16);
                    return true;
                }
            }
            return false;
        }
    }
}
