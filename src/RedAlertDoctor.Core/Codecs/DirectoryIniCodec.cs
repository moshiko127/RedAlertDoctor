using System.Globalization;
using System.Text;

namespace RedAlertDoctor.Core.Codecs;

public sealed record DirectoryIniData(List<string> Profiles, string CurrentProfile);

public static class DirectoryIniCodec
{
    public static string EncodeLine(string plain)
    {
        var sb = new StringBuilder(plain.Length * 4);
        foreach (char ch in plain)
        {
            if (IsAsciiAlphaNumeric(ch))
            {
                sb.Append(ch);
                sb.Append("_00");
            }
            else
            {
                ushort u = ch;
                byte lo = (byte)(u & 0xFF);
                byte hi = (byte)((u >> 8) & 0xFF);
                sb.Append('_');
                sb.Append(lo.ToString("X2", CultureInfo.InvariantCulture));
                sb.Append('_');
                sb.Append(hi.ToString("X2", CultureInfo.InvariantCulture));
            }
        }
        return sb.ToString();
    }

    public static string DecodeLine(string encoded)
    {
        if (string.IsNullOrEmpty(encoded))
            return string.Empty;

        var sb = new StringBuilder(encoded.Length / 4);
        int i = 0;
        while (i < encoded.Length)
        {
            if (encoded[i] == '_' && i + 5 < encoded.Length && encoded[i + 3] == '_' &&
                TryParseHexByte(encoded, i + 1, out byte lo) &&
                TryParseHexByte(encoded, i + 4, out byte hi))
            {
                sb.Append((char)(lo | (hi << 8)));
                i += 6;
            }
            else if (i + 3 < encoded.Length && encoded[i + 1] == '_' &&
                     TryParseHexByte(encoded, i + 2, out byte hi2))
            {
                sb.Append((char)(encoded[i] | (hi2 << 8)));
                i += 4;
            }
            else
            {
                sb.Append(encoded[i]);
                i++;
            }
        }
        return sb.ToString();
    }

    public static DirectoryIniData Parse(string content)
    {
        var profiles = new List<string>();
        string current = string.Empty;

        if (string.IsNullOrWhiteSpace(content))
            return new DirectoryIniData(profiles, current);

        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim('\r', '\n', ' ');
            if (trimmed.Length == 0) continue;

            var decoded = DecodeLine(trimmed);
            if (decoded.StartsWith("Profiles=", StringComparison.OrdinalIgnoreCase))
            {
                var listPart = decoded["Profiles=".Length..];
                foreach (var item in listPart.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var name = item.Trim();
                    if (name.Length > 0 && !profiles.Contains(name, StringComparer.OrdinalIgnoreCase))
                        profiles.Add(name);
                }
            }
            else if (decoded.StartsWith("CurrentProfile=", StringComparison.OrdinalIgnoreCase))
            {
                current = decoded["CurrentProfile=".Length..].Trim();
            }
        }

        return new DirectoryIniData(profiles, current);
    }

    public static string Serialize(DirectoryIniData data)
    {
        var profilesLine = "Profiles=" + string.Join(",", data.Profiles);
        var currentLine = "CurrentProfile=" + data.CurrentProfile;
        return EncodeLine(profilesLine) + "\n" + EncodeLine(currentLine) + "\n\n";
    }

    private static bool IsAsciiAlphaNumeric(char ch) =>
        (ch >= '0' && ch <= '9') ||
        (ch >= 'A' && ch <= 'Z') ||
        (ch >= 'a' && ch <= 'z');

    private static bool TryParseHexByte(string s, int offset, out byte value) =>
        byte.TryParse(s.AsSpan(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
}
