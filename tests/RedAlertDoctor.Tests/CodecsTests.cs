using RedAlertDoctor.Core.Codecs;
using Xunit;

namespace RedAlertDoctor.Tests;

public class CodecsTests
{
    private const string RealDirectoryIni =
        "P_00r_00o_00f_00i_00l_00e_00s_00_3D_001_002_003_004_00_2C_00B_00r_00o_00_2C_00N_00v_00e_00c_00h_00k_00o_00_2C_00R_00E_00V_00E_00R_00S_00E_00_2C_00b_00e_00g_00v_00i_00r_00\n" +
        "C_00u_00r_00r_00e_00n_00t_00P_00r_00o_00f_00i_00l_00e_00_3D_00B_00r_00o_00\n\n";

    [Fact]
    public void DirectoryIni_ParsesRealRa3FileExactRoundTrip()
    {
        var parsed = DirectoryIniCodec.Parse(RealDirectoryIni);

        Assert.Equal(["1234", "Bro", "Nvechko", "REVERSE", "begvir"], parsed.Profiles);
        Assert.Equal("Bro", parsed.CurrentProfile);

        var serialized = DirectoryIniCodec.Serialize(parsed);
        Assert.Equal(RealDirectoryIni, serialized);
    }

    [Fact]
    public void DirectoryIni_HandlesEmptyOrMissingAndPreservesNonAsciiProfiles()
    {
        var empty = DirectoryIniCodec.Parse("");
        Assert.Empty(empty.Profiles);
        Assert.Equal("", empty.CurrentProfile);

        var unicode = new DirectoryIniData(["Bro", "שלום", "BroCCO"], "BroCCO");
        var encoded = DirectoryIniCodec.Serialize(unicode);
        var roundTrip = DirectoryIniCodec.Parse(encoded);
        Assert.Equal(unicode.Profiles, roundTrip.Profiles);
        Assert.Equal("BroCCO", roundTrip.CurrentProfile);
    }

    [Fact]
    public void PpkCodec_DecodesRealVerifiedRa3Profiles()
    {
        var bro = PpkCodec.Decode("974094882400121WO;1");
        Assert.Equal(9, bro.Key);
        Assert.Equal([false, false, false, false, false, false], bro.Flags);
        Assert.Equal(9, bro.Allied);
        Assert.Equal(8, bro.Empire);
        Assert.Equal(2, bro.Soviet);

        var fresh = PpkCodec.Decode("8171152711423288821");
        Assert.Equal(8, fresh.Key);
        Assert.Equal(0, fresh.Allied);
        Assert.Equal(0, fresh.Empire);
        Assert.Equal(0, fresh.Soviet);
    }

    [Fact]
    public void PpkCodec_UnlockAllCampaignsRoundTripsAcrossAllKeys()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            var unlocked = PpkCodec.UnlockAllCampaigns("974094882400121WO;1", new Random(seed));
            Assert.Equal(19, unlocked.Length);
            var decoded = PpkCodec.Decode(unlocked);
            Assert.InRange(decoded.Key, 3, 9);
            Assert.Equal(9, decoded.Allied);
            Assert.Equal(9, decoded.Empire);
            Assert.Equal(9, decoded.Soviet);
            Assert.Equal([false, false, false, false, false, false], decoded.Flags);
        }

        // Also works when no existing PPK exists (fresh profile)
        var brandNew = PpkCodec.UnlockAllCampaigns(null, new Random(42));
        var brandNewDecoded = PpkCodec.Decode(brandNew);
        Assert.Equal((9, 9, 9), (brandNewDecoded.Allied, brandNewDecoded.Empire, brandNewDecoded.Soviet));
    }

    [Fact]
    public void OptionsSanitizer_RemovesBadNetworkKeysAndPreservesGraphics()
    {
        const string input =
            "Resolution = 1920 1080\r\n" +
            "TextureQualityLOD = High\r\n" +
            "FirewallPortOverride = 27900\r\n" +
            "GameSpyIPAddress = 192.168.1.55\r\n" +
            "AutomaticLogin = yes\r\n";

        var (sanitized, changes) = OptionsIniSanitizer.Sanitize(input);

        Assert.DoesNotContain("FirewallPortOverride", sanitized);
        Assert.Contains("GameSpyIPAddress = 0.0.0.0", sanitized);
        Assert.Contains("Resolution = 1920 1080", sanitized);
        Assert.Contains("TextureQualityLOD = High", sanitized);
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void OptionsSanitizer_MergesGraphicsWithoutOverwritingAutomaticLogin()
    {
        const string source =
            "Resolution = 2560 1440\r\n" +
            "EnableVSync = 1\r\n" +
            "AutomaticLogin = yes\r\n" +
            "GameSpyIPAddress = 10.0.0.5\r\n";
        const string target =
            "Resolution = 1024 768\r\n" +
            "EnableVSync = 0\r\n" +
            "AutomaticLogin = no\r\n";

        var merged = OptionsIniSanitizer.MergeGraphicsAndControls(source, target);

        Assert.Contains("Resolution = 2560 1440", merged);
        Assert.Contains("EnableVSync = 1", merged);
        Assert.Contains("AutomaticLogin = no", merged);
        Assert.Contains("GameSpyIPAddress = 0.0.0.0", merged);
    }

    [Fact]
    public void PeLaaPatcher_DetectsEnablesAndDisablesLargeAddressAware()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            // Minimal valid PE header with Characteristics = 0x0103 (no LAA bit 0x0020)
            var pe = new byte[0x200];
            pe[0] = (byte)'M'; pe[1] = (byte)'Z';
            BitConverter.GetBytes(0x80).CopyTo(pe, 0x3C); // e_lfanew = 0x80
            pe[0x80] = (byte)'P'; pe[0x81] = (byte)'E'; pe[0x82] = 0; pe[0x83] = 0;
            // COFF Characteristics at e_lfanew + 4 + 18 = 0x96
            BitConverter.GetBytes((ushort)0x0103).CopyTo(pe, 0x96);
            File.WriteAllBytes(tmp, pe);

            Assert.False(PeLaaPatcher.IsLargeAddressAware(tmp));

            Assert.True(PeLaaPatcher.SetLargeAddressAware(tmp, true));
            Assert.True(PeLaaPatcher.IsLargeAddressAware(tmp));

            Assert.True(PeLaaPatcher.SetLargeAddressAware(tmp, false));
            Assert.False(PeLaaPatcher.IsLargeAddressAware(tmp));
        }
        finally
        {
            File.Delete(tmp);
        }
    }
}
