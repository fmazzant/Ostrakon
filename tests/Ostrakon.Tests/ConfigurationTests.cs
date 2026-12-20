using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class ConfigurationTests
{
    private static IConfigurationSection Section(params (string Key, string? Value)[] values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>($"Logging:Ostrakon:{v.Key}", v.Value)))
            .Build()
            .GetSection(OstrakonConfiguration.SectionPath);

    /// <summary>A host-like setup: the Logging section is given to the logging builder.</summary>
    private static ServiceCollection Services(IConfiguration configuration, string application, TempDirectory temp)
    {
        var services = new ServiceCollection();
        services
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment(application, "Test"))
            .AddLogging(b =>
            {
                b.AddConfiguration(configuration.GetSection("Logging"));
                b.AddOstrakon();
                b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
            });
        return services;
    }

    private static OstrakonBuilder Apply(IConfigurationSection section)
    {
        var builder = new OstrakonBuilder(new ServiceCollection());
        OstrakonConfiguration.Apply(builder, section);
        return builder;
    }

    [Fact]
    public void Each_key_turns_on_a_target()
        => Assert.Equal(2, Apply(Section(("File", "true"), ("Console", "true"))).Targets.Count);

    [Fact]
    public void False_turns_a_target_off()
        => Assert.Empty(Apply(Section(("File", "false"), ("Console", "False"))).Targets);

    [Fact]
    public void Unknown_keys_and_sections_without_value_are_ignored()
        => Assert.Single(Apply(Section(("Unknown", "x"), ("Nested:Child", "y"), ("Console", "true"))).Targets);

    [Fact]
    public void LogLevel_is_left_to_the_level_filters()
    {
        var section = Section(("LogLevel:Default", "Warning"), ("Console", "true"));

        Assert.Single(Apply(section).Targets);
        Assert.False(OstrakonConfiguration.HasKeys(Section(("LogLevel:Default", "Warning"))));
    }

    [Fact]
    public void Keys_are_case_insensitive()
        => Assert.Single(Apply(Section(("console", "true"))).Targets);

    [Fact]
    public void Registered_keys_receive_their_value()
    {
        string? received = null;
        OstrakonConfiguration.RegisterKey("UnitTestKey", (builder, value) =>
        {
            received = value;
            builder.To(new CollectingTarget());
        });

        var builder = Apply(Section(("unittestkey", "the-connection-string")));

        Assert.Equal("the-connection-string", received);
        Assert.Single(builder.Targets);
    }

    [Fact]
    public void A_key_that_fails_does_not_stop_the_others()
    {
        OstrakonConfiguration.RegisterKey("UnitTestFailingKey", (_, _) => throw new InvalidOperationException("bad value"));

        Assert.Single(Apply(Section(("UnitTestFailingKey", "x"), ("Console", "true"))).Targets);
    }

    [Fact]
    public void RegisterKey_validates_its_arguments()
    {
        Assert.Throws<ArgumentException>(() => OstrakonConfiguration.RegisterKey(" ", (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => OstrakonConfiguration.RegisterKey("Key", null!));
    }

    [Fact]
    public void Registered_keys_ignore_an_object_value()
    {
        var called = false;
        OstrakonConfiguration.RegisterKey("UnitTestScalarKey", (_, _) => called = true);

        Assert.Empty(Apply(Section(("UnitTestScalarKey:Child", "x"))).Targets);
        Assert.False(called);
    }

    [Fact]
    public void RegisterSection_receives_a_value_or_an_object_and_never_false()
    {
        var received = new List<string>();
        OstrakonConfiguration.RegisterSection("UnitTestSectionKey", (builder, section) =>
        {
            received.Add(section.Value ?? $"Url={section["Url"]}");
            builder.To(new CollectingTarget());
        });

        Assert.Single(Apply(Section(("UnitTestSectionKey", "http://a"))).Targets);
        Assert.Single(Apply(Section(("UnitTestSectionKey:Url", "http://b"))).Targets);
        Assert.Empty(Apply(Section(("UnitTestSectionKey", "false"))).Targets);
        Assert.Equal(["http://a", "Url=http://b"], received);
    }

    [Fact]
    public void RegisterSection_validates_its_arguments()
    {
        Assert.Throws<ArgumentException>(() => OstrakonConfiguration.RegisterSection(" ", (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => OstrakonConfiguration.RegisterSection("Key", null!));
    }

    [Fact]
    public void File_and_Console_accept_an_object_with_their_settings()
        => Assert.Equal(2, Apply(Section(("File:Formatter", "PlainText"), ("Console:Formatter", "JsonLines"))).Targets.Count);

    [Theory]
    [InlineData("PlainText", "[WRN]", ".log")]
    [InlineData("plaintext", "[WRN]", ".log")]
    [InlineData("JsonLines", "\"level\":\"Warning\"", ".jsonl")]
    [InlineData("JsonIndented", "\n  \"level\": \"Warning\",\n", ".json")]
    public async Task The_file_formatter_is_read_from_configuration(string formatter, string expected, string extension)
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("formatted");
        var application = "Formatted" + Guid.NewGuid().ToString("N");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Ostrakon:File:Path"] = folder,
                ["Logging:Ostrakon:File:Formatter"] = formatter,
            })
            .Build();

        await using (var provider = Services(configuration, application, temp).BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("Formatted from configuration");
        }

        var file = Assert.Single(Directory.GetFiles(folder, $"{application}-*{extension}"));
        var text = await File.ReadAllTextAsync(file);
        Assert.Contains(expected, text);
        Assert.Contains("Formatted from configuration", text);
    }

    [Fact]
    public async Task The_other_file_settings_are_read_from_configuration()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("settings");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Ostrakon:File:Path"] = folder,
                ["Logging:Ostrakon:File:FileName"] = "custom",
                ["Logging:Ostrakon:File:FileExtension"] = ".txt",
                ["Logging:Ostrakon:File:RetainDays"] = "30",
                ["Logging:Ostrakon:File:MaxFileSizeBytes"] = "1048576",
            })
            .Build();

        await using (var provider = Services(configuration, "Settings", temp).BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("With settings");
        }

        var file = Assert.Single(Directory.GetFiles(folder));
        Assert.Matches(@"custom-\d{8}\.txt$", file);
        Assert.Contains("\"level\":\"Warning\"", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task SplitByLevel_is_read_from_configuration()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("split");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Ostrakon:File:Path"] = folder,
                ["Logging:Ostrakon:File:FileName"] = "split",
                ["Logging:Ostrakon:File:SplitByLevel"] = "true",
            })
            .Build();

        await using (var provider = Services(configuration, "Split", temp).BuildServiceProvider())
        {
            var logger = provider.GetRequiredService<ILogger<ConfigurationTests>>();
            logger.LogError("An error");
            logger.LogWarning("A warning");
        }

        Assert.Equal(
            ["error", "warning"],
            Directory.GetFiles(folder).Select(f => Path.GetFileNameWithoutExtension(f).Split('-')[^1]).Order());
    }

    [Fact]
    public async Task Invalid_settings_keep_their_default()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("invalid");
        var application = "Invalid" + Guid.NewGuid().ToString("N");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Ostrakon:File:Path"] = folder,
                ["Logging:Ostrakon:File:Formatter"] = "Xml",
                ["Logging:Ostrakon:File:RetainDays"] = "many",
                ["Logging:Ostrakon:File:Unknown"] = "x",
            })
            .Build();

        await using (var provider = Services(configuration, application, temp).BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("Still written");
        }

        var file = Assert.Single(Directory.GetFiles(folder, $"{application}-*.jsonl"));
        Assert.Contains("Still written", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task Configuration_mistakes_are_written_to_the_self_log_file()
    {
        using var temp = new TempDirectory();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:Ostrakon:File:Path"] = temp.Combine("logs"),
                ["Logging:Ostrakon:File:RetainDays"] = "many",
                ["Logging:Ostrakon:NotATarget"] = "x",
            })
            .Build();

        await using (var provider = Services(configuration, "SelfLogged", temp).BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("Still written");
        }

        var selfLog = string.Join('\n', temp.Files("ostrakon-selflog-*.txt", "fallback")
            .SelectMany(f => TempDirectory.ReadSharedLines(Path.Combine(temp.Fallback, f))));
        Assert.Contains("'Logging:Ostrakon:File:RetainDays' has an unknown name or an invalid value 'many'", selfLog);
        Assert.Contains("'Logging:Ostrakon:NotATarget' is unknown and was ignored", selfLog);
    }

    [Fact]
    public async Task AddOstrakon_without_arguments_reads_the_section_inside_Logging()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("configured");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Logging:Ostrakon:File"] = folder })
            .Build();

        await using (var provider = Services(configuration, "Configured", temp).BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("From configuration");
        }

        var file = Assert.Single(Directory.GetFiles(folder, "Configured-*.jsonl"));
        Assert.Contains("From configuration", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task LogLevel_inside_the_section_filters_Ostrakon_only()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("filtered");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:LogLevel:Default"] = "Information",
                ["Logging:Ostrakon:LogLevel:Default"] = "Warning",
                ["Logging:Ostrakon:File"] = folder,
            })
            .Build();

        await using (var provider = Services(configuration, "Filtered", temp).BuildServiceProvider())
        {
            var logger = provider.GetRequiredService<ILogger<ConfigurationTests>>();
            logger.LogInformation("Below the Ostrakon level");
            logger.LogWarning("At the Ostrakon level");
        }

        var text = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(folder, "Filtered-*.jsonl")));
        Assert.Contains("At the Ostrakon level", text);
        Assert.DoesNotContain("Below the Ostrakon level", text);
    }

    [Fact]
    public async Task A_top_level_Ostrakon_section_is_not_read()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("top-level");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ostrakon:File"] = folder })
            .Build();

        var application = "TopLevel" + Guid.NewGuid().ToString("N");
        await using (var provider = Services(configuration, application, temp).BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("Not from the top-level section");
        }

        Assert.False(Directory.Exists(folder));
        DeleteDefaultFiles(application);
    }

    [Fact]
    public async Task AddOstrakon_without_arguments_or_section_writes_files_in_logs()
    {
        using var temp = new TempDirectory();
        var application = "ZeroConfig" + Guid.NewGuid().ToString("N");
        var folder = Path.Combine(AppContext.BaseDirectory, "logs");

        var services = Services(new ConfigurationBuilder().Build(), application, temp);

        try
        {
            await using (var provider = services.BuildServiceProvider())
            {
                provider.GetRequiredService<ILogger<ConfigurationTests>>().LogInformation("Zero configuration");
            }

            var file = Assert.Single(Directory.GetFiles(folder, $"{application}-*.jsonl"));
            Assert.Contains("Zero configuration", await File.ReadAllTextAsync(file));
        }
        finally
        {
            DeleteDefaultFiles(application);
        }
    }

    /// <summary>Removes the files written to the default folder, <c>./logs</c>.</summary>
    private static void DeleteDefaultFiles(string application)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "logs");
        foreach (var file in Directory.Exists(folder) ? Directory.GetFiles(folder, $"{application}-*") : [])
        {
            File.Delete(file);
        }
    }
}
