using System.Text;

namespace RedAlertDoctor.Core.Codecs;

public sealed record PpkData(int Key, bool[] Flags, int Allied, int Empire, int Soviet);

/// <summary>
/// Verified native Red Alert 3 ProfileData.ini PPK codec reverse-engineered from ra3_1.12.game
/// (encode @ 0x006FCBC0, decode @ 0x006FCD10).
/// </summary>
public static class PpkCodec
{
    public const int FlagCount = 6;
    public const int MaxMissionsPerCampaign = 9;

    public static PpkData Decode(string ppkValue)
    {
        if (string.IsNullOrWhiteSpace(ppkValue))
            throw new FormatException("PPK string is empty.");

        var s = ppkValue.Trim();
        if (s.Length < 10 || s[0] < '0' || s[0] > '9')
            throw new FormatException($"Invalid PPK header: '{s}'.");

        int key = s[0] - '0';
        if (s.Length < key + FlagCount + 3)
            throw new FormatException($"PPK too short for key {key}: length {s.Length}.");

        var flags = new bool[FlagCount];
        for (int i = 0; i < FlagCount; i++)
        {
            char c = s[key + i];
            flags[i] = c >= '5' && c <= '9';
        }

        int DecodeCampaign(char ch)
        {
            int raw = ch - '0' - key;
            if (raw < 0) return 0;
            return raw - 7 * (raw / 10);
        }

        int allied = DecodeCampaign(s[key + FlagCount]);
        int empire = DecodeCampaign(s[key + FlagCount + 1]);
        int soviet = DecodeCampaign(s[key + FlagCount + 2]);

        return new PpkData(key, flags, allied, empire, soviet);
    }

    public static string Encode(PpkData data, Random? rng = null)
    {
        rng ??= Random.Shared;
        int key = Math.Clamp(data.Key, 3, 9);
        var sb = new StringBuilder(19);

        // Header digit = key (3..9)
        sb.Append((char)('0' + key));

        // Leading random padding: key - 1 digits
        for (int i = 0; i < key - 1; i++)
            sb.Append((char)('0' + rng.Next(0, 10)));

        // 6 boolean flags: false -> '0'..'4', true -> '5'..'9'
        for (int i = 0; i < FlagCount; i++)
        {
            bool flag = data.Flags is not null && i < data.Flags.Length && data.Flags[i];
            int digit = flag ? rng.Next(5, 10) : rng.Next(0, 5);
            sb.Append((char)('0' + digit));
        }

        // 3 campaign progress counters: Allied, Empire, Soviet
        char EncodeCampaign(int val)
        {
            int clamped = Math.Clamp(val, 0, MaxMissionsPerCampaign);
            int q = clamped / 3;
            int r = clamped % 3;
            return (char)('0' + key + q * 10 + r);
        }

        sb.Append(EncodeCampaign(data.Allied));
        sb.Append(EncodeCampaign(data.Empire));
        sb.Append(EncodeCampaign(data.Soviet));

        // Trailing random padding: 10 - key digits -> total length always 19
        for (int i = 0; i < 10 - key; i++)
            sb.Append((char)('0' + rng.Next(0, 10)));

        return sb.ToString();
    }

    public static string UnlockAllCampaigns(string? existingPpk, Random? rng = null)
    {
        rng ??= Random.Shared;
        bool[] flags = new bool[FlagCount];
        if (!string.IsNullOrWhiteSpace(existingPpk))
        {
            try
            {
                var existing = Decode(existingPpk);
                flags = existing.Flags;
            }
            catch (FormatException)
            {
                // Fall back to default zero flags if existing PPK was malformed
            }
        }

        int key = rng.Next(3, 10);
        return Encode(new PpkData(key, flags, MaxMissionsPerCampaign, MaxMissionsPerCampaign, MaxMissionsPerCampaign), rng);
    }

    public static string? ExtractPpkValue(string profileDataIniContent)
    {
        if (string.IsNullOrWhiteSpace(profileDataIniContent))
            return null;

        foreach (var line in profileDataIniContent.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("PPK", StringComparison.OrdinalIgnoreCase))
            {
                int eq = trimmed.IndexOf('=');
                if (eq >= 0)
                    return trimmed[(eq + 1)..].Trim();
            }
        }
        return null;
    }

    public static string FormatProfileDataIni(string ppkValue) => $"PPK = {ppkValue}\r\n";
}
