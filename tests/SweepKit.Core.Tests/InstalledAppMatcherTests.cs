using SweepKit.Core.Probes;

namespace SweepKit.Core.Tests;

public sealed class InstalledAppMatcherTests
{
    [Fact]
    public void Matches_ignoring_case_spaces_and_punctuation()
    {
        Assert.True(InstalledAppMatcher.Matches(["4K Video Downloader+"], ["4kvideodownloader"]));
        Assert.True(InstalledAppMatcher.Matches(["Gamers Club Anti-Cheat"], ["gamers club"]));
    }

    [Fact]
    public void Does_not_match_unrelated_names()
    {
        Assert.False(InstalledAppMatcher.Matches(["Discord"], ["Steam"]));
        Assert.False(InstalledAppMatcher.Matches(["Discord"], []));
    }
}
