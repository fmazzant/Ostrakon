using Mafesoft.Logging.Ostrakon.Pipeline;
using Ostrakon.Tests.Helpers;

namespace Ostrakon.Tests;

public class QueueTests
{
    [Fact]
    public void Trace_and_Debug_are_dropped_from_80_percent_of_the_capacity()
    {
        var queue = new OstrakonQueue(capacity: 10);

        for (var i = 0; i < 8; i++)
        {
            Assert.True(queue.TryEnqueue(TestData.Entry(level: i % 2 == 0 ? LogLevel.Trace : LogLevel.Debug)));
        }

        Assert.False(queue.TryEnqueue(TestData.Entry(level: LogLevel.Debug)));
        Assert.False(queue.TryEnqueue(TestData.Entry(level: LogLevel.Trace)));
        Assert.True(queue.TryEnqueue(TestData.Entry(level: LogLevel.Information)));
        Assert.Equal(2, queue.TakeDropped());
    }

    [Fact]
    public void Information_is_dropped_at_full_capacity()
    {
        var queue = new OstrakonQueue(capacity: 10);

        for (var i = 0; i < 10; i++)
        {
            Assert.True(queue.TryEnqueue(TestData.Entry(level: LogLevel.Information)));
        }

        Assert.False(queue.TryEnqueue(TestData.Entry(level: LogLevel.Information)));
        Assert.Equal(1, queue.TakeDropped());
        Assert.Equal(0, queue.TakeDropped());
    }

    [Theory]
    [InlineData(LogLevel.Warning)]
    [InlineData(LogLevel.Error)]
    [InlineData(LogLevel.Critical)]
    public void Warning_and_above_are_never_dropped(LogLevel level)
    {
        var queue = new OstrakonQueue(capacity: 10);

        for (var i = 0; i < 50; i++)
        {
            Assert.True(queue.TryEnqueue(TestData.Entry(level: level)));
        }

        Assert.Equal(50, queue.Count);
        Assert.Equal(0, queue.TakeDropped());
    }

    [Fact]
    public void Reading_frees_capacity()
    {
        var queue = new OstrakonQueue(capacity: 2);
        queue.TryEnqueue(TestData.Entry("a"));
        queue.TryEnqueue(TestData.Entry("b"));
        Assert.False(queue.TryEnqueue(TestData.Entry("c")));

        Assert.True(queue.TryRead(out var first));
        Assert.Equal("a", first.Message);
        Assert.True(queue.TryEnqueue(TestData.Entry("d")));
    }

    [Fact]
    public void A_completed_queue_refuses_entries_and_reports_completion_once_empty()
    {
        var queue = new OstrakonQueue(capacity: 10);
        queue.TryEnqueue(TestData.Entry("pending"));

        queue.Complete();

        Assert.False(queue.TryEnqueue(TestData.Entry(level: LogLevel.Critical)));
        Assert.False(queue.IsCompleted);
        Assert.True(queue.TryRead(out _));
        Assert.True(queue.IsCompleted);
    }

    [Fact]
    public void The_change_marker_keeps_its_place_and_never_counts()
    {
        var queue = new OstrakonQueue(capacity: 10);
        queue.TryEnqueue(TestData.Entry("before"));
        Assert.True(queue.TryEnqueueChangeMarker());
        queue.TryEnqueue(TestData.Entry("after"));

        Assert.Equal(2, queue.Count);
        Assert.True(queue.TryRead(out var first));
        Assert.True(queue.TryRead(out var marker));
        Assert.True(queue.TryRead(out var last));
        Assert.Equal("before", first.Message);
        Assert.Same(OstrakonQueue.ChangeMarker, marker);
        Assert.Equal("after", last.Message);
        Assert.Equal(0, queue.Count);
    }
}
