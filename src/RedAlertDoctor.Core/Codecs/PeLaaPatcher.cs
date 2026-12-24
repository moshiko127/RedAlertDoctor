namespace RedAlertDoctor.Core.Codecs;

public static class PeLaaPatcher
{
    private const ushort ImageFileLargeAddressAware = 0x0020;

    public static bool IsLargeAddressAware(string exePath)
    {
        using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var (ok, characteristicsOffset, characteristics) = ReadCharacteristics(fs);
        return ok && (characteristics & ImageFileLargeAddressAware) != 0;
    }

    public static bool SetLargeAddressAware(string exePath, bool enabled)
    {
        using var fs = new FileStream(exePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        var (ok, offset, characteristics) = ReadCharacteristics(fs);
        if (!ok) return false;

        ushort updated = enabled
            ? (ushort)(characteristics | ImageFileLargeAddressAware)
            : (ushort)(characteristics & ~ImageFileLargeAddressAware);

        if (updated == characteristics) return true;

        fs.Seek(offset, SeekOrigin.Begin);
        var bytes = BitConverter.GetBytes(updated);
        fs.Write(bytes, 0, 2);
        fs.Flush();
        return true;
    }

    private static (bool Ok, long CharacteristicsOffset, ushort Characteristics) ReadCharacteristics(Stream stream)
    {
        if (stream.Length < 0x40) return (false, 0, 0);

        Span<byte> dos = stackalloc byte[0x40];
        stream.Seek(0, SeekOrigin.Begin);
        if (stream.Read(dos) < 0x40) return (false, 0, 0);
        if (dos[0] != (byte)'M' || dos[1] != (byte)'Z') return (false, 0, 0);

        int peOffset = BitConverter.ToInt32(dos.Slice(0x3C, 4));
        if (peOffset < 0 || peOffset + 24 > stream.Length) return (false, 0, 0);

        Span<byte> peHeader = stackalloc byte[24];
        stream.Seek(peOffset, SeekOrigin.Begin);
        if (stream.Read(peHeader) < 24) return (false, 0, 0);

        if (peHeader[0] != (byte)'P' || peHeader[1] != (byte)'E' || peHeader[2] != 0 || peHeader[3] != 0)
            return (false, 0, 0);

        // COFF Characteristics is at PE signature (4) + 18 = offset 22
        ushort characteristics = BitConverter.ToUInt16(peHeader.Slice(22, 2));
        return (true, peOffset + 22, characteristics);
    }
}
