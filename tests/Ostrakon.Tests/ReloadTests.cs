using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

/// <summary>
/// <c>reloadOnChange</c>: the targets of <c>Logging:Ostrakon</c> follow the configuration while the application runs.
/// The tests change the in-memory values and call <see cref="IConfigurationRoot.Reload"/>, which is what a JSON file
/// with <c>reloadOnChange</c> does when it changes.
/// </summary>
public class ReloadTests
{
    private const string KeyName = "ReloadTestKey";

    /// <summary>Every target created by the <c>ReloadTestKey</c> key, with the value it was created with.</summary>
    private static readonly List<(string Value, CollectingTarget Target)> s_created = [];

    // The target is created by its factory, when the pipeline needs it, as the official targets are: a reading of the
    // configuration whose key did not change creates nothing.
    static ReloadTests()
        => OstrakonConfiguration.RegisterSection(KeyName, static (builder, section) =>
        {
            var value = section.Value ?? section["Name"] ?? "";
            builder.To(_ =>
            {
                var target = new DisposableTarget();
                lock (s_created)
                {
                    s_created.Add((value, target));
                }

                return target;
            });
        });

    private sealed class DisposableTarget : CollectingTarget, IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return default;
        }
    }

    private sealed class Setup : IAsyncDisposable
    {
        public required IConfigurationRoot Configuration { get; init; }

        public required ServiceProvider Services { get; init; }

        public required string Marker { get; init; }

        public OstrakonLoggerProvider Provider => Services.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>().Single();

        public ILogger Logger => Services.GetRequiredService<ILoggerFactory>().CreateLogger("Reload");

        /// <summary>The targets of this test, created by the key with <paramref name="value"/>.</summary>
        public DisposableTarget[] Targets(string value)
        {
            lock (s_created)
            {
                return s_created.Where(c => c.Value == Marker + value).Select(c => (DisposableTarget)c.Target).ToArray();
            }
        }

        public void Set(string key, string? value)
        {
            Configuration[key] = value is null ? null : value.Replace("{marker}", Marker, StringComparison.Ordinal);
        }

        public async Task FlushAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await Provider.FlushAsync(timeout.Token);
        }

        public ValueTask DisposeAsync() => Services.DisposeAsync();
    }

    private static Setup Create(TempDirectory temp, Dictionary<string, string?> values, Action<OstrakonBuilder>? code = null)
    {
        var marker = Guid.NewGuid().ToString("N")[..8] + "-";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value?.Replace("{marker}", marker, StringComparison.Ordinal)))
            .Build();
        var services = new ServiceCollection().AddLogging(b =>
        {
            b.SetMinimumLevel(LogLevel.Trace);
            b.AddConfiguration(configuration.GetSection("Logging"));
            b.AddOstrakon();
            b.AddOstrakon(o =>
            {
                TestLogging.UseTestDefaults(o, temp);
                code?.Invoke(o);
            });
        });

        return new Setup { Configuration = configuration, Services = services.BuildServiceProvider(), Marker = marker };
    }

    [Fact]
    public async Task A_key_added_by_a_reload_turns_its_target_on()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new() { ["Logging:Ostrakon:Console"] = "false" });
        setup.Logger.LogInformation("No target yet");
        await setup.FlushAsync();

        setup.Set($"Logging:Ostrakon:{KeyName}", "{marker}a");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("After");
        await setup.FlushAsync();

        Assert.Equal(["After"], Assert.Single(setup.Targets("a")).Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task A_key_whose_settings_did_not_change_keeps_its_target()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new()
        {
            [$"Logging:Ostrakon:{KeyName}:Name"] = "{marker}a",
            ["Logging:Ostrakon:Console"] = "false",
        });
        setup.Logger.LogInformation("Before");

        setup.Set("Logging:Ostrakon:Unknown", "x");    // another key changes: unknown, ignored and reported
        setup.Configuration.Reload();
        setup.Logger.LogInformation("After");
        await setup.FlushAsync();

        var a = Assert.Single(setup.Targets("a"));
        Assert.Equal(["Before", "After"], a.Entries.Select(e => e.Message));
        Assert.False(a.Disposed);
    }

    [Fact]
    public async Task A_target_turned_off_writes_what_it_was_given_and_is_disposed_and_a_new_one_starts()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new() { [$"Logging:Ostrakon:{KeyName}"] = "{marker}a" });
        setup.Logger.LogInformation("One");
        setup.Logger.LogInformation("Two");

        // No flush before the reload: the entries still in the queue must reach the old target.
        setup.Set($"Logging:Ostrakon:{KeyName}", "{marker}b");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("Three");
        await setup.FlushAsync();

        var a = Assert.Single(setup.Targets("a"));
        var b = Assert.Single(setup.Targets("b"));
        await TestData.WaitUntil(() => a.Disposed);
        Assert.Equal(["One", "Two"], a.Entries.Select(e => e.Message));
        Assert.Equal(["Three"], b.Entries.Select(e => e.Message));
        Assert.False(b.Disposed);
    }

    [Fact]
    public async Task False_turns_a_target_off_and_true_turns_it_on_again()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new()
        {
            [$"Logging:Ostrakon:{KeyName}"] = "{marker}a",
            ["Logging:Ostrakon:Console"] = "false",
        });
        setup.Logger.LogInformation("On");
        await setup.FlushAsync();

        setup.Set($"Logging:Ostrakon:{KeyName}", "false");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("Off");
        await setup.FlushAsync();

        setup.Set($"Logging:Ostrakon:{KeyName}", "{marker}a");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("On again");
        await setup.FlushAsync();

        var targets = setup.Targets("a");
        Assert.Equal(2, targets.Length);
        Assert.Equal(["On"], targets[0].Entries.Select(e => e.Message));
        Assert.True(targets[0].Disposed);
        Assert.Equal(["On again"], targets[1].Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task The_targets_of_the_code_are_never_touched()
    {
        using var temp = new TempDirectory();
        var fromCode = new CollectingTarget();
        await using var setup = Create(temp, new() { [$"Logging:Ostrakon:{KeyName}"] = "{marker}a" }, o => o.To(fromCode));
        setup.Logger.LogInformation("One");

        setup.Set($"Logging:Ostrakon:{KeyName}", "{marker}b");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("Two");
        await setup.FlushAsync();

        Assert.Equal(["One", "Two"], fromCode.Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task A_change_of_a_setting_replaces_the_file_target_and_the_new_files_follow_it()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new()
        {
            ["Logging:Ostrakon:File:Path"] = temp.Combine("logs"),
            ["Logging:Ostrakon:File:FileName"] = "app",
        });
        setup.Logger.LogWarning("Before");

        setup.Set("Logging:Ostrakon:File:SplitByLevel", "true");
        setup.Configuration.Reload();
        setup.Logger.LogWarning("After");
        setup.Logger.LogError("Failed");
        await setup.FlushAsync();
        await setup.DisposeAsync();

        var today = DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal([$"app-{today}-error.jsonl", $"app-{today}-warning.jsonl", $"app-{today}.jsonl"], temp.Files(subfolder: "logs"));
        Assert.Contains("Before", File.ReadAllText(temp.Combine("logs", $"app-{today}.jsonl")));
        Assert.Contains("After", File.ReadAllText(temp.Combine("logs", $"app-{today}-warning.jsonl")));
    }

    [Fact]
    public async Task Removing_every_key_goes_back_to_the_default_files()
    {
        using var temp = new TempDirectory();
        var marker = Guid.NewGuid().ToString("N")[..8] + "-";
        var file = temp.Combine("appsettings.json");
        File.WriteAllText(file, $$"""{ "Logging": { "Ostrakon": { "{{KeyName}}": "{{marker}}a" } } }""");
        var configuration = new ConfigurationBuilder().AddJsonFile(file, optional: false, reloadOnChange: false).Build();
        var services = new ServiceCollection().AddLogging(b =>
        {
            b.AddConfiguration(configuration.GetSection("Logging"));
            b.AddOstrakon();
            b.AddOstrakon(o => TestLogging.UseTestDefaults(o, temp));
        });

        await using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ILogger<ReloadTests>>().LogWarning("One");
        var ostrakon = provider.GetServices<ILoggerProvider>().OfType<OstrakonLoggerProvider>().Single();
        Assert.StartsWith(KeyName.ToUpperInvariant(), Assert.Single(ostrakon.Pipeline.ConfiguredSignatures));

        File.WriteAllText(file, """{ "Logging": { "Ostrakon": { } } }""");
        configuration.Reload();

        Assert.Equal(["(default)"], ostrakon.Pipeline.ConfiguredSignatures);
        DisposableTarget a;
        lock (s_created)
        {
            a = (DisposableTarget)s_created.Single(c => c.Value == marker + "a").Target;
        }

        await TestData.WaitUntil(() => a.Disposed);
        Assert.Equal(["One"], a.Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task Before_the_first_entry_a_reload_only_swaps_what_will_be_created()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new() { [$"Logging:Ostrakon:{KeyName}"] = "{marker}a" });

        setup.Set($"Logging:Ostrakon:{KeyName}", "{marker}b");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("First");
        await setup.FlushAsync();

        // The target of "a" was never created: the first entry found "b" in its place.
        Assert.Empty(setup.Targets("a"));
        Assert.Equal(["First"], Assert.Single(setup.Targets("b")).Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task Shutdown_waits_for_the_targets_removed_by_a_reload()
    {
        using var temp = new TempDirectory();
        var setup = Create(temp, new() { [$"Logging:Ostrakon:{KeyName}"] = "{marker}a" });
        for (var i = 0; i < 500; i++)
        {
            setup.Logger.LogInformation("Entry {Index}", i);
        }

        setup.Set($"Logging:Ostrakon:{KeyName}", "false");
        setup.Configuration.Reload();
        await setup.DisposeAsync();

        var a = Assert.Single(setup.Targets("a"));
        Assert.Equal(500, a.Entries.Count);
        Assert.True(a.Disposed);
    }

    [Fact]
    public async Task The_level_filters_of_the_section_follow_a_reload_too()
    {
        using var temp = new TempDirectory();
        await using var setup = Create(temp, new()
        {
            [$"Logging:Ostrakon:{KeyName}"] = "{marker}a",
            ["Logging:Ostrakon:LogLevel:Default"] = "Warning",
        });
        setup.Logger.LogInformation("Filtered");
        setup.Logger.LogWarning("Kept");

        setup.Set("Logging:Ostrakon:LogLevel:Default", "Information");
        setup.Configuration.Reload();
        setup.Logger.LogInformation("Now kept");
        await setup.FlushAsync();

        // The level is not a target setting: the target stays the same.
        Assert.Equal(["Kept", "Now kept"], Assert.Single(setup.Targets("a")).Entries.Select(e => e.Message));
    }

    [Fact]
    public async Task After_the_provider_is_disposed_a_reload_does_nothing()
    {
        using var temp = new TempDirectory();
        var setup = Create(temp, new() { [$"Logging:Ostrakon:{KeyName}"] = "{marker}a" });
        setup.Logger.LogInformation("One");
        await setup.DisposeAsync();

        setup.Set($"Logging:Ostrakon:{KeyName}", "{marker}b");
        setup.Configuration.Reload();

        Assert.Empty(setup.Targets("b"));
    }
}
