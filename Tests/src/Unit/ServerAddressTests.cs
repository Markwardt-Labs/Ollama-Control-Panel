namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ServerAddress"/>.</summary>
public sealed class ServerAddressTests
{
    /// <summary>The forms <c>OLLAMA_HOST</c> accepts become connectable addresses.</summary>
    /// <param name="value">The configured value.</param>
    /// <param name="expected">The address to connect to.</param>
    [Theory]
    [InlineData("0.0.0.0", "http://127.0.0.1:11434/")]
    [InlineData("0.0.0.0:8080", "http://127.0.0.1:8080/")]
    [InlineData(":9000", "http://127.0.0.1:9000/")]
    [InlineData("::", "http://127.0.0.1:11434/")]
    [InlineData("[::]:9000", "http://127.0.0.1:9000/")]
    [InlineData("::1", "http://[::1]:11434/")]
    [InlineData("192.168.1.5", "http://192.168.1.5:11434/")]
    [InlineData("http://localhost", "http://localhost/")]
    [InlineData("https://box.lan", "https://box.lan/")]
    [InlineData("http://box.lan:1234/ollama", "http://box.lan:1234/ollama/")]
    public void ResolvesHostForms(string value, string expected)
    {
        ServerAddress address = new(null);

        address.Resolve(string.Empty, value);

        Assert.Equal(expected, address.Current.AbsoluteUri);
    }

    /// <summary>The preference beats the service, which beats this process's environment.</summary>
    [Fact]
    public void PrefersUserThenServiceThenEnvironment()
    {
        ServerAddress address = new("env:1");

        address.Resolve("user:3", "service:2");
        Assert.Equal("user", address.Current.Host);
        address.Resolve("", "service:2");
        Assert.Equal("service", address.Current.Host);
        address.Resolve("", null);
        Assert.Equal("env", address.Current.Host);
    }

    /// <summary>Values that are not addresses are rejected.</summary>
    /// <param name="value">The bad value.</param>
    [Theory]
    [InlineData("host:notaport")]
    [InlineData("ftp://host")]
    [InlineData("bad host")]
    public void RejectsInvalidValues(string value)
        => Assert.Throws<InvalidOperationException>(() => new ServerAddress(null).Resolve(value, null));
}
