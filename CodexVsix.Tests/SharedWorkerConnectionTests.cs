using System.Collections;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class SharedWorkerConnectionTests
{
    [Theory]
    [InlineData("HTTPS_PROXY")]
    [InlineData("https_proxy")]
    [InlineData("OPENAI_BASE_URL")]
    [InlineData("CODEX_HOME")]
    [InlineData("AWS_PROFILE")]
    public void DifferentProviderOrProxySettingsUseDifferentWorkers(string name)
    {
        var first = SharedWorkerConnection.DescribeEnvironment(new Hashtable { ["PATH"] = "x", [name] = "one" });

        Assert.NotEqual(first, SharedWorkerConnection.DescribeEnvironment(new Hashtable { ["PATH"] = "x", [name] = "two" }));
        Assert.NotEqual(first, SharedWorkerConnection.DescribeEnvironment(new Hashtable { ["PATH"] = "x" }));
        Assert.Equal(first, SharedWorkerConnection.DescribeEnvironment(new Hashtable { [name] = "one", ["PATH"] = "x" }));
    }

    [Fact]
    public void UnrelatedVariablesKeepTheSameWorker()
    {
        Assert.Equal(
            SharedWorkerConnection.DescribeEnvironment(new Hashtable { ["PATH"] = "x", ["TEMP"] = "one" }),
            SharedWorkerConnection.DescribeEnvironment(new Hashtable { ["PATH"] = "x", ["TEMP"] = "two" }));
    }
}
