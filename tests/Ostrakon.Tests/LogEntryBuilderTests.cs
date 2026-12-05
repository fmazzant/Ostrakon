namespace Ostrakon.Tests;

public class LogEntryBuilderTests
{
    private static LogEntryBuilder NewBuilder()
        => new(DateTimeOffset.UtcNow, LogLevel.Warning, "Cat", new EventId(3), "message", "exception text");

    [Fact]
    public void Add_keeps_the_first_value()
    {
        var builder = NewBuilder();

        Assert.True(builder.Add("Key", 1));
        Assert.False(builder.Add("Key", 2));
        Assert.Equal(1, builder.Properties["Key"]);
    }

    [Fact]
    public void Set_replaces_the_value()
    {
        var builder = NewBuilder();

        builder.Add("Key", 1);
        builder.Set("Key", 2);

        Assert.Equal(2, builder.Properties["Key"]);
    }

    [Fact]
    public void Property_names_are_required()
    {
        var builder = NewBuilder();

        Assert.Throws<ArgumentNullException>(() => builder.Add(null!, 1));
        Assert.Throws<ArgumentNullException>(() => builder.Set(null!, 1));
    }

    [Fact]
    public void Build_copies_every_field()
    {
        var builder = NewBuilder();
        builder.Template = "template";
        builder.TraceId = "trace";
        builder.SpanId = "span";
        builder.Add("Key", "value");

        var entry = builder.Build();

        Assert.Equal(builder.Timestamp, entry.Timestamp);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("Cat", entry.Category);
        Assert.Equal(3, entry.EventId.Id);
        Assert.Equal("message", entry.Message);
        Assert.Equal("template", entry.Template);
        Assert.Equal("exception text", entry.Exception);
        Assert.Equal("trace", entry.TraceId);
        Assert.Equal("span", entry.SpanId);
        Assert.Equal("value", entry.Properties["Key"]);
    }

    [Fact]
    public void Plain_scopes_are_collected_in_order_under_Scope()
    {
        var builder = NewBuilder();
        builder.AddScopeText("outer");
        builder.AddScopeText(null);
        builder.AddScopeText("inner");

        var entry = builder.Build();

        Assert.Equal(["outer", "inner"], Assert.IsType<string[]>(entry.Properties["Scope"]));
    }

    [Fact]
    public void No_Scope_property_without_plain_scopes()
        => Assert.False(NewBuilder().Build().Properties.ContainsKey("Scope"));
}
