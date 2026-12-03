using System.Text.RegularExpressions;
using EnvKeeper.Core;

namespace EnvKeeper.Tests;

public class GeneratorTests
{
    [Theory]
    [InlineData(SecretFormat.Base64, 44, "^[A-Za-z0-9+/]{43}=$")]
    [InlineData(SecretFormat.Base64Url, 43, "^[A-Za-z0-9_-]{43}$")]
    [InlineData(SecretFormat.Hex, 64, "^[0-9a-f]{64}$")]
    public void A_secret_has_the_format_and_length_of_its_kind(SecretFormat format, int length, string pattern)
    {
        var secret = SecretGenerator.Generate(format);

        Assert.Equal(length, secret.Length);
        Assert.Equal(length, SecretGenerator.LengthOf(format));
        Assert.Matches(pattern, secret);
    }

    [Theory]
    [InlineData(SecretFormat.Base64)]
    [InlineData(SecretFormat.Base64Url)]
    [InlineData(SecretFormat.Hex)]
    public void The_announced_length_matches_for_other_sizes(SecretFormat format)
    {
        foreach (var bytes in new[] { 16, 24, 31, 33, 64 })
            Assert.Equal(SecretGenerator.LengthOf(format, bytes), SecretGenerator.Generate(format, bytes).Length);
    }

    [Fact]
    public void Secrets_do_not_repeat()
    {
        var secrets = Enumerable.Range(0, 200).Select(_ => SecretGenerator.Generate(SecretFormat.Base64)).ToHashSet();

        Assert.Equal(200, secrets.Count);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(1025)]
    public void Odd_sizes_are_refused(int bytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SecretGenerator.Generate(SecretFormat.Base64, bytes));
    }

    [Fact]
    public void A_passphrase_is_four_groups_of_four_easy_characters()
    {
        for (var i = 0; i < 50; i++)
            Assert.Matches("^[a-hjkmnp-z2-9]{4}(-[a-hjkmnp-z2-9]{4}){3}$", PassphraseGenerator.Generate());
    }

    [Fact]
    public void The_passphrase_alphabet_leaves_out_lookalikes()
    {
        Assert.Equal(31, PassphraseGenerator.Alphabet.Distinct().Count());
        foreach (var c in "ilo01")
            Assert.DoesNotContain(c, PassphraseGenerator.Alphabet);
    }

    [Fact]
    public void A_fingerprint_is_the_start_of_the_SHA256_of_the_trimmed_value()
    {
        // SHA-256("abc") = ba7816bf 8f01cfea ...
        Assert.Equal("BA7816BF", Fingerprint.Of("abc"));
        Assert.Equal("BA7816BF", Fingerprint.Of("  abc\r\n"));
        Assert.NotEqual(Fingerprint.Of("abc"), Fingerprint.Of("abd"));
        Assert.Matches("^[0-9A-F]{8}$", Fingerprint.Of(SecretGenerator.Generate(SecretFormat.Base64)));
    }

    [Theory]
    [InlineData("APP_TOKEN", true)]
    [InlineData("ProgramFiles(x86)", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("A=B", false)]
    [InlineData("A B", false)]
    [InlineData("A\tB", false)]
    public void Names_follow_the_rules(string name, bool valid)
    {
        Assert.Equal(valid, VariableName.Problem(name) is null);
    }

    [Fact]
    public void Overlong_names_are_refused()
    {
        Assert.Null(VariableName.Problem(new string('A', VariableName.MaxLength)));
        Assert.NotNull(VariableName.Problem(new string('A', VariableName.MaxLength + 1)));
    }

    [Theory]
    [InlineData("x", true)]
    [InlineData("", false)]
    [InlineData("a\0b", false)]
    public void Values_follow_the_rules(string value, bool valid)
    {
        Assert.Equal(valid, VariableValue.Problem(value) is null);
    }

    [Theory]
    [InlineData("Path", true)]
    [InlineData("TEMP", true)]
    [InlineData("tmp", true)]
    [InlineData("OneDriveConsumer", true)]
    [InlineData("APP_DEPLOY_TOKEN_DEMO", false)]
    public void Windows_own_variables_are_recognised(string name, bool windows)
    {
        Assert.Equal(windows, WindowsVariables.Contains(name));
    }
}
