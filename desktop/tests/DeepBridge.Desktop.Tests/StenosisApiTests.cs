using DeepBridge.Desktop.Infrastructure.Api;

namespace DeepBridge.Desktop.Tests;

// Automatic analysis is conditioned on this rule:
// sending slices without a user action is only acceptable while nothing leaves the
// machine (docs/COMPLIANCE.md §4).
public class StenosisApiTests
{
    [Theory]
    [InlineData("http://localhost:8000")]
    [InlineData("http://127.0.0.1:8000")]
    [InlineData("https://127.0.0.1")]
    [InlineData("http://[::1]:8000")]
    public void IsLoopbackUrl_AcceptsAServiceOnThisMachine(string url)
    {
        Assert.True(StenosisApi.IsLoopbackUrl(url));
    }

    [Theory]
    [InlineData("http://192.168.1.10:8000")]
    [InlineData("http://ai-api.chu-nice.fr")]
    [InlineData("https://example.com:8000")]
    public void IsLoopbackUrl_RejectsARemoteService(string url)
    {
        Assert.False(StenosisApi.IsLoopbackUrl(url));
    }

    [Theory]
    [InlineData("")]
    [InlineData("pas-une-url")]
    [InlineData("localhost:8000")]
    public void IsLoopbackUrl_OnAnUnparsableUrl_RefusesRatherThanAssumes(string url)
    {
        Assert.False(StenosisApi.IsLoopbackUrl(url));
    }

    [Fact]
    public void DefaultBaseUrl_IsLoopback()
    {
        // Sans configuration, l'analyse automatique doit pouvoir partir.
        Assert.True(StenosisApi.IsLoopbackUrl(StenosisApi.DefaultBaseUrl));
    }
}
