using System.Text.RegularExpressions;
using Xunit;

namespace RedAlertDoctor.Tests;

public class XamlBindingGuardTests
{
    [Fact]
    public void AllXamlRunTextBindingsMustBeOneWay()
    {
        // WPF Run.Text defaults to BindingMode.TwoWay, which throws XamlParseException
        // at runtime whenever bound to a read-only ViewModel/display property.
        var appDir = FindAppDirectory();
        var xamlFiles = Directory.GetFiles(appDir, "*.xaml", SearchOption.AllDirectories);
        Assert.NotEmpty(xamlFiles);

        var violations = new List<string>();
        var runBindingRegex = new Regex(@"<Run\b[^>]*Text=""\{Binding\b([^""]*)\}""", RegexOptions.Compiled);

        foreach (var file in xamlFiles)
        {
            var text = File.ReadAllText(file);
            foreach (Match m in runBindingRegex.Matches(text))
            {
                var bindingArgs = m.Groups[1].Value;
                if (!bindingArgs.Contains("Mode=OneWay", StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{Path.GetFileName(file)}: {m.Value}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Found <Run Text=\"{Binding ...}\"> without Mode=OneWay (crashes WPF on read-only properties):\n" +
            string.Join("\n", violations));
    }

    private static string FindAppDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "RedAlertDoctor.App");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate src/RedAlertDoctor.App from test output directory.");
    }
}
