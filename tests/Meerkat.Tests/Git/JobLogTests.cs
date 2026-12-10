using Meerkat.Widgets.Git.Providers;

namespace Meerkat.Tests.Git;

public class JobLogTests
{
    [Fact]
    public void Tail_KeepsTheLastLinesAndSkipsEmptyOnes()
    {
        var log = string.Join('\n', Enumerable.Range(1, 100).Select(number => $"line {number}")) + "\n\n   \n";

        var tail = JobLog.Tail(log, lines: 3);

        Assert.Equal("line 98\nline 99\nline 100", tail);
    }

    [Fact]
    public void Tail_OfALogWithoutText_IsEmpty()
    {
        Assert.Equal(string.Empty, JobLog.Tail("\n\r\n  \n"));
    }

    [Fact]
    public void Tail_RemovesWhatIsMeantForATerminal()
    {
        var log = "section_start:1764683700:step_script\r\u001b[0K\u001b[32;1m$ npm test\u001b[0;m\r\n"
            + "Downloading 10 %\rDownloading 100 %\r\n"
            + "\u001b[31;1mERROR: Job failed: exit code 1\u001b[0;m\r\n"
            + "section_end:1764683760:step_script\r\u001b[0K\r\n";

        var tail = JobLog.Tail(log);

        Assert.Equal("$ npm test\nDownloading 100 %\nERROR: Job failed: exit code 1", tail);
    }

    [Fact]
    public void Tail_RemovesTheTimesAndMarkersOfGitHub()
    {
        var log = "﻿2026-12-02T13:55:01.1234567Z ##[group]Run npm test\n"
            + "2026-12-02T13:55:02.7654321Z npm ERR! ENOSPC: no space left on device, write\n"
            + "2026-12-02T13:55:03.0000000Z ##[error]Process completed with exit code 1.\n";

        var tail = JobLog.Tail(log);

        Assert.Equal("Run npm test\nnpm ERR! ENOSPC: no space left on device, write\nProcess completed with exit code 1.", tail);
    }

    [Theory]
    [InlineData("pushing with glpat-AbCdEfGhIjKlMnOpQrSt12", "pushing with [hidden]")]
    [InlineData("token ghp_0123456789abcdefghijklmnopqrstuvwxyzAB used", "token [hidden] used")]
    [InlineData("aws key AKIAIOSFODNN7EXAMPLE found", "aws key [hidden] found")]
    [InlineData("curl -H 'Authorization: Bearer abc.def.ghi' https://api.example.com", "curl -H 'Authorization: Bearer [hidden] https://api.example.com")]
    [InlineData("PRIVATE-TOKEN: s3cr3t", "PRIVATE-TOKEN: [hidden]")]
    [InlineData("export DB_PASSWORD=hunter2 && ./migrate", "export DB_PASSWORD=[hidden] && ./migrate")]
    [InlineData("api_key: \"k-123\"", "api_key: [hidden]")]
    [InlineData("git clone https://deploy:p4ss@git.example.com/shop.git", "git clone https://deploy:[hidden]@git.example.com/shop.git")]
    public void Tail_HidesWhatLooksLikeASecret(string line, string expected)
    {
        Assert.Equal(expected, JobLog.Tail(line));
    }

    [Theory]
    [InlineData("error: failed to push ghcr.io/acme/shop:8f3c1d2")]
    [InlineData("#12 ERROR: unexpected status: 503 Service Unavailable")]
    [InlineData("org.postgresql.util.PSQLException: Connection to db:5432 refused.")]
    [InlineData("Expected token ';' at line 12")]
    [InlineData("see https://docs.example.com/errors#token for details")]
    public void Tail_LeavesWhatSaysWhyTheJobFailed(string line)
    {
        Assert.Equal(line, JobLog.Tail(line));
    }

    [Fact]
    public void Tail_ShortensALineNobodyWouldRead()
    {
        var tail = JobLog.Tail(new string('x', 5000));

        Assert.Equal(302, tail.Length);
        Assert.EndsWith(" …", tail);
    }

    [Fact]
    public void Read_KeepsTheErrorsBeforeTheEnd_WithTheLinesAroundThem_AndMarksWhatWasLeftOut()
    {
        var log = string.Join('\n',
        [
            "$ gradle test",
            "compiling",
            "\u001b[31;1mOrderImportTests > imports an order FAILED\u001b[0;m",
            "  expected 3 but was 2",
            "  at OrderImportTests.java:41",
            "more tests",
            "more tests",
            "more tests",
            "BUILD FAILED in 12s",
            "password=hunter2",
            "uploading artifacts",
            "cleaning up",
        ]);

        var (tail, errors) = JobLog.Read(log, lines: 2);

        Assert.Equal("uploading artifacts\ncleaning up", tail);
        Assert.Equal(
            "compiling\nOrderImportTests > imports an order FAILED\n  expected 3 but was 2\n  at OrderImportTests.java:41\n…\nmore tests\nBUILD FAILED in 12s\npassword=[hidden]",
            errors);
    }

    [Fact]
    public void Read_DoesNotRepeatWhatTheEndOfTheLogShows()
    {
        var (tail, errors) = JobLog.Read("building\nerror: no space left on device\nERROR: Job failed: exit code 1");

        Assert.Equal("building\nerror: no space left on device\nERROR: Job failed: exit code 1", tail);
        Assert.Equal(string.Empty, errors);
    }

    [Theory]
    [InlineData("42 tests completed, 0 failed")]
    [InlineData("Build succeeded. 0 Warning(s) 0 Error(s)")]
    [InlineData("no errors found")]
    [InlineData("Tests run: 12, Failures: 0, Errors: 0")]
    [InlineData("Downloading terraform-provider")]
    public void Read_TakesNoLineForAnErrorThatSaysAllIsWell(string line)
    {
        var (_, errors) = JobLog.Read($"{line}\nlast line", lines: 1);

        Assert.Equal(string.Empty, errors);
    }

    [Fact]
    public void Read_KeepsOnlyTheFirstErrorsOfALogFullOfThem()
    {
        var log = string.Join('\n', Enumerable.Range(1, 500).Select(number => $"error {number}")) + "\nend";

        var (_, errors) = JobLog.Read(log, lines: 1);

        var lines = errors.Split('\n');
        Assert.Equal(JobLog.DefaultErrorLines, lines.Length);
        Assert.Equal("error 1", lines[0]);
    }
}
