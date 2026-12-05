using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class ConfigurationTests
{
    private static IConfigurationSection Section(params (string Key, string? Value)[] values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>($"Ostrakon:{v.Key}", v.Value)))
            .Build()
            .GetSection(OstrakonConfiguration.SectionName);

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
    public async Task AddOstrakon_without_arguments_reads_the_section()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("configured");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ostrakon:File"] = folder })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment("Configured", "Test"))
            .AddLogging(b =>
            {
                b.AddOstrakon();
                b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
            });

        await using (var provider = services.BuildServiceProvider())
        {
            provider.GetRequiredService<ILogger<ConfigurationTests>>().LogWarning("From configuration");
        }

        var file = Assert.Single(Directory.GetFiles(folder, "Configured-*.jsonl"));
        Assert.Contains("From configuration", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task AddOstrakon_without_arguments_or_section_writes_files_in_logs()
    {
        using var temp = new TempDirectory();
        var application = "ZeroConfig" + Guid.NewGuid().ToString("N");
        var folder = Path.Combine(AppContext.BaseDirectory, "logs");

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<IHostEnvironment>(new FakeHostEnvironment(application, "Test"))
            .AddLogging(b =>
            {
                b.AddOstrakon();
                b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
            });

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
            foreach (var file in Directory.Exists(folder) ? Directory.GetFiles(folder, $"{application}-*") : [])
            {
                File.Delete(file);
            }
        }
    }
}
