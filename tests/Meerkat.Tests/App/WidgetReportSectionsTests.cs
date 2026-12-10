using Meerkat.Abstractions;

namespace Meerkat.Tests.App;

/// <summary>How a report that is made of sections is read, as a whole and in part.</summary>
public sealed class WidgetReportSectionsTests
{
    [Fact]
    public async Task AReportOfSections_IsAllOfThemWithAnEmptyLineBetween()
    {
        var report = Report(Section("summary", "Pipeline #11 failed.\n"), Section("stages", "Stages: build · test"), Section("log", "\nboom\n  at line 3\n\n"));

        var text = await report.Read(CancellationToken.None);

        Assert.Equal($"Pipeline #11 failed.{Environment.NewLine}{Environment.NewLine}Stages: build · test{Environment.NewLine}{Environment.NewLine}boom\n  at line 3", text);
    }

    [Fact]
    public async Task AReader_TakesOnlyTheSectionsItWants()
    {
        var read = new List<string>();
        var report = Report(Section("summary", "Pipeline #11 failed.", read), Section("log", "boom", read), Section("stages", "Stages: build · test", read));

        var text = await WidgetReport.ReadSectionsAsync(report.Sections.Where(section => section.Id != "log"), CancellationToken.None);

        Assert.Equal($"Pipeline #11 failed.{Environment.NewLine}{Environment.NewLine}Stages: build · test", text);

        // What was left out was not fetched either.
        Assert.Equal(["summary", "stages"], read);
    }

    [Fact]
    public async Task ASectionWithNothingToSay_IsLeftOut()
    {
        var report = Report(Section("summary", "Pipeline #11 failed."), Section("stages", "  \n"), Section("log", string.Empty));

        Assert.Equal("Pipeline #11 failed.", await report.Read(CancellationToken.None));
    }

    [Fact]
    public async Task ASectionThatFails_FailsTheReading()
    {
        var report = Report(
            Section("summary", "Pipeline #11 failed."),
            new WidgetReportSection { Id = "log", Title = "log", Read = _ => throw new InvalidOperationException("no log") });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => report.Read(CancellationToken.None));

        Assert.Equal("no log", exception.Message);
    }

    [Fact]
    public void AReportOfOnePiece_HasNoSections()
    {
        var report = new WidgetReport { Id = "1", Kind = "drive-low", Title = "Drive", Read = _ => Task.FromResult("full") };

        Assert.Empty(report.Sections);
    }

    private static WidgetReport Report(params WidgetReportSection[] sections) => new()
    {
        Id = "pipeline:11",
        Kind = "pipeline-failed",
        Title = "Failed pipeline",
        Sections = sections,
        Read = cancellationToken => WidgetReport.ReadSectionsAsync(sections, cancellationToken),
    };

    private static WidgetReportSection Section(string id, string text, List<string>? read = null) => new()
    {
        Id = id,
        Title = id,
        Read = _ =>
        {
            read?.Add(id);
            return Task.FromResult(text);
        },
    };
}
