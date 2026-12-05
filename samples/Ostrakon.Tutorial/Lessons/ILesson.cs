namespace Mafesoft.Logging.Ostrakon.Tutorial.Lessons;

/// <summary>One runnable chapter of the tutorial in docs/tutorial.</summary>
public interface ILesson
{
    /// <summary>The chapter number, as in the file name docs/tutorial/NN-*.md.</summary>
    int Number { get; }

    /// <summary>The chapter title.</summary>
    string Title { get; }

    /// <summary>Runs the lesson, writing what happens to <paramref name="output"/>.</summary>
    Task RunAsync(TextWriter output, CancellationToken cancellationToken);
}
