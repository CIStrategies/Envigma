using System.Text;
using System.Text.Json.Nodes;
using EnvKeeper.Core;

namespace EnvKeeper.Tests;

public class ExportFileTests
{
    // The lowest allowed round count keeps the tests fast; the format is the same.
    private const int FastIterations = ExportFile.MinimumIterations;
    private const string Passphrase = "k7mq-9xtr-4pbz-w2nd";

    private static readonly ExportContent Content = new(
        "chris on DEVBOX",
        new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-4)),
        [
            new ExportedVariable("APP_DEPLOY_TOKEN_DEMO", "q+/Zx3k9w2ndAbCdEfGhIjKlMnOpQrStUvWxYz012==", "Demo and Test servers", "Rotate after staff changes"),
            new ExportedVariable("SECOND", "value with % and = signs", "", ""),
        ]);

    [Fact]
    public void A_file_opens_with_its_passphrase_and_gives_back_everything()
    {
        var file = ExportFile.Write(Content, Passphrase, FastIterations);

        var read = ExportFile.Read(file, Passphrase);

        Assert.Equal(Content.From, read.From);
        Assert.Equal(Content.ExportedAt, read.ExportedAt);
        Assert.Equal(Content.Variables, read.Variables);
    }

    [Theory]
    [InlineData("K7MQ-9XTR-4PBZ-W2ND")]
    [InlineData("k7mq 9xtr 4pbz w2nd")]
    [InlineData("k7mq9xtr4pbzw2nd")]
    [InlineData("  k7mq-9xtr-4pbz-w2nd  ")]
    public void Case_spaces_and_dashes_of_the_passphrase_do_not_matter(string typed)
    {
        var file = ExportFile.Write(Content, Passphrase, FastIterations);

        Assert.Equal(Content.Variables, ExportFile.Read(file, typed).Variables);
    }

    [Fact]
    public void A_wrong_passphrase_is_refused()
    {
        var file = ExportFile.Write(Content, Passphrase, FastIterations);

        var error = Assert.Throws<ExportFileException>(() => ExportFile.Read(file, "k7mq-9xtr-4pbz-w2ne"));

        Assert.Equal(ExportProblem.WrongPassphrase, error.Problem);
    }

    [Fact]
    public void Neither_names_nor_values_appear_in_the_file()
    {
        var text = Encoding.UTF8.GetString(ExportFile.Write(Content, Passphrase, FastIterations));

        Assert.DoesNotContain("APP_DEPLOY_TOKEN_DEMO", text);
        Assert.DoesNotContain("q+/Zx3k9w2nd", text);
        Assert.DoesNotContain("Demo and Test", text);
    }

    [Fact]
    public void Two_exports_of_the_same_content_differ()
    {
        var first = ExportFile.Write(Content, Passphrase, FastIterations);
        var second = ExportFile.Write(Content, Passphrase, FastIterations);

        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData("data")]
    [InlineData("tag")]
    [InlineData("nonce")]
    [InlineData("salt")]
    public void A_changed_encrypted_part_is_refused(string field)
    {
        var file = ExportFile.Write(Content, Passphrase, FastIterations);

        var error = Assert.Throws<ExportFileException>(() => ExportFile.Read(FlipFirstByte(file, field), Passphrase));

        Assert.Equal(ExportProblem.WrongPassphrase, error.Problem);
    }

    [Fact]
    public void A_changed_round_count_is_refused()
    {
        var file = Edit(ExportFile.Write(Content, Passphrase, FastIterations), json => json["iterations"] = FastIterations + 1);

        var error = Assert.Throws<ExportFileException>(() => ExportFile.Read(file, Passphrase));

        Assert.Equal(ExportProblem.WrongPassphrase, error.Problem);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(ExportFile.MaximumIterations + 1)]
    public void A_round_count_out_of_range_is_damage(int iterations)
    {
        var file = Edit(ExportFile.Write(Content, Passphrase, FastIterations), json => json["iterations"] = iterations);

        Assert.Equal(ExportProblem.Damaged, Assert.Throws<ExportFileException>(() => ExportFile.Read(file, Passphrase)).Problem);
    }

    [Fact]
    public void A_file_from_a_newer_version_says_so()
    {
        var file = Edit(ExportFile.Write(Content, Passphrase, FastIterations), json => json["version"] = ExportFile.Version + 1);

        Assert.Equal(ExportProblem.NewerVersion, Assert.Throws<ExportFileException>(() => ExportFile.Read(file, Passphrase)).Problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("{}")]
    [InlineData("{\"format\":\"Something else\"}")]
    [InlineData("[1,2]")]
    public void Other_files_are_not_exports(string text)
    {
        var error = Assert.Throws<ExportFileException>(() => ExportFile.Read(Encoding.UTF8.GetBytes(text), Passphrase));

        Assert.Equal(ExportProblem.NotAnExport, error.Problem);
    }

    [Fact]
    public void Missing_parts_are_damage()
    {
        var file = Edit(ExportFile.Write(Content, Passphrase, FastIterations), json => json.AsObject().Remove("salt"));

        Assert.Equal(ExportProblem.Damaged, Assert.Throws<ExportFileException>(() => ExportFile.Read(file, Passphrase)).Problem);
    }

    [Fact]
    public void Broken_base64_is_damage()
    {
        var file = Edit(ExportFile.Write(Content, Passphrase, FastIterations), json => json["nonce"] = "not base64!");

        Assert.Equal(ExportProblem.Damaged, Assert.Throws<ExportFileException>(() => ExportFile.Read(file, Passphrase)).Problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short-one")]
    [InlineData("- - - - - - - - - - - - - -")]
    public void A_weak_passphrase_is_refused_on_export(string passphrase)
    {
        Assert.NotNull(ExportFile.PassphraseProblem(passphrase));
        Assert.Throws<ArgumentException>(() => ExportFile.Write(Content, passphrase, FastIterations));
    }

    [Fact]
    public void A_generated_passphrase_is_strong_enough()
    {
        Assert.Null(ExportFile.PassphraseProblem(PassphraseGenerator.Generate()));
    }

    [Fact]
    public void An_export_needs_a_variable()
    {
        Assert.Throws<ArgumentException>(() => ExportFile.Write(Content with { Variables = [] }, Passphrase, FastIterations));
    }

    [Fact]
    public void The_default_round_count_is_used_for_real_exports()
    {
        var json = JsonNode.Parse(ExportFile.Write(Content, Passphrase))!;

        Assert.Equal(600_000, (int)json["iterations"]!);
        Assert.Equal("EnvKeeper export", (string)json["format"]!);
        Assert.Equal("PBKDF2-HMAC-SHA256", (string)json["kdf"]!);
    }

    private static byte[] FlipFirstByte(byte[] file, string field) => Edit(file, json =>
    {
        var bytes = Convert.FromBase64String((string)json[field]!);
        bytes[0] ^= 0x01;
        json[field] = Convert.ToBase64String(bytes);
    });

    private static byte[] Edit(byte[] file, Action<JsonNode> change)
    {
        var json = JsonNode.Parse(file)!;
        change(json);
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }
}
