using System.Text;

namespace RedAlertDoctor.Core.Codecs;

public static class OptionsIniSanitizer
{
    private static readonly HashSet<string> LoginAndIdentityKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "AutomaticLogin",
        "FirewallPortOverride",
        "GameSpyIPAddress"
    };

    public static (string Content, List<string> Changes) Sanitize(string content, bool preserveLogin = true)
    {
        var changes = new List<string>();
        var lines = ParseLines(content);
        var result = new List<(string Key, string Value)>();
        bool sawGameSpyIp = false;

        foreach (var (key, value) in lines)
        {
            if (key.Equals("FirewallPortOverride", StringComparison.OrdinalIgnoreCase))
            {
                changes.Add($"Removed broken FirewallPortOverride ({value})");
                continue;
            }

            if (key.Equals("GameSpyIPAddress", StringComparison.OrdinalIgnoreCase))
            {
                sawGameSpyIp = true;
                if (!value.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase))
                {
                    changes.Add($"Reset stale GameSpyIPAddress ({value} -> 0.0.0.0)");
                    result.Add((key, "0.0.0.0"));
                    continue;
                }
            }

            if (!preserveLogin && key.Equals("AutomaticLogin", StringComparison.OrdinalIgnoreCase))
            {
                changes.Add("Reset AutomaticLogin to no");
                result.Add((key, "no"));
                continue;
            }

            result.Add((key, value));
        }

        if (!sawGameSpyIp && result.Count > 0)
        {
            result.Add(("GameSpyIPAddress", "0.0.0.0"));
        }

        return (SerializeLines(result), changes);
    }

    public static string MergeGraphicsAndControls(string sourceOptions, string targetOptions)
    {
        var sourceMap = ParseLines(sourceOptions);
        var targetMap = ParseLines(targetOptions);

        var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        void Set(string k, string v)
        {
            if (!merged.ContainsKey(k)) order.Add(k);
            merged[k] = v;
        }

        // Start with target's existing keys (preserving AutomaticLogin etc.)
        foreach (var (k, v) in targetMap)
            Set(k, v);

        // Overwrite with source's graphics, audio, and controls (excluding login/network-binding keys)
        foreach (var (k, v) in sourceMap)
        {
            if (LoginAndIdentityKeys.Contains(k)) continue;
            Set(k, v);
        }

        // Always sanitize network-binding keys on the merged result
        merged.Remove("FirewallPortOverride");
        order.RemoveAll(k => k.Equals("FirewallPortOverride", StringComparison.OrdinalIgnoreCase));
        Set("GameSpyIPAddress", "0.0.0.0");

        var finalLines = order.Select(k => (k, merged[k])).ToList();
        return SerializeLines(finalLines);
    }

    public static Dictionary<string, string> ParseDictionary(string content)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in ParseLines(content))
            dict[k] = v;
        return dict;
    }

    private static List<(string Key, string Value)> ParseLines(string content)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(content)) return list;

        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            list.Add((key, val));
        }
        return list;
    }

    private static string SerializeLines(List<(string Key, string Value)> lines)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in lines)
        {
            sb.Append(k).Append(" = ").Append(v).Append("\r\n");
        }
        return sb.ToString();
    }
}
