using Launcher.Core.Abstraction;
using Launcher.Web.Request.Builder;
using System.Net.Http;
using System.Text;
using Xunit;

namespace ky3launcher.Tests.Web.Request.Builder;

public class RequestBuilderTests
{
    private static HttpRequestMessageBuilder CreateBuilder() => new(null!, new TestSerializer());

    private sealed class TestSerializer : HttpContentSerializer
    {
        protected override HttpContent? SerializeOverride(object? content, Type contentType, Encoding encoding) => null;

        protected override ValueTask<object?> DeserializeOverrideAsync(HttpContent? httpContent, Type contentType, CancellationToken cancellationToken) => new(default(object));
    }

    [Fact]
    public void ChainBuildsGetRequestWithAbsoluteUriAndHeaders()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .Get()
            .SetRequestUri("https://api.example.com/hyp/hyp-connect/api/getGameBranches?launcher_id=VYTpXlbWo8")
            .SetHeader("x-rpc-language", "zh-cn");

        Assert.Equal(HttpMethod.Get, builder.Method);
        Assert.NotNull(builder.RequestUri);
        Assert.True(builder.RequestUri!.IsAbsoluteUri);
        Assert.Equal("api.example.com", builder.RequestUri.Host);
        Assert.Equal("/hyp/hyp-connect/api/getGameBranches", builder.RequestUri.AbsolutePath);
        Assert.Equal("zh-cn", builder.Headers.GetValues("x-rpc-language").Single());
    }

    [Fact]
    public void SetRequestUriEmptyOrNullClearsUri()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .SetRequestUri("https://api.example.com/");

        Assert.NotNull(builder.RequestUri);

        builder = builder.SetRequestUri((string?)null);
        Assert.Null(builder.RequestUri);

        builder = builder.SetRequestUri(string.Empty);
        Assert.Null(builder.RequestUri);
    }

    [Theory]
    [InlineData("CUSTOM")]
    [InlineData("PROPFIND")]
    public void SetMethodAcceptsCustomVerb(string verb)
    {
        HttpRequestMessageBuilder builder = CreateBuilder().SetMethod(verb);

        Assert.Equal(verb, builder.Method.ToString());
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("PATCH")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    [InlineData("TRACE")]
    public void ShortcutMethodsSetExpectedVerb(string expected)
    {
        HttpRequestMessageBuilder builder = expected switch
        {
            "GET" => CreateBuilder().Get(),
            "POST" => CreateBuilder().Post(),
            "PUT" => CreateBuilder().Put(),
            "DELETE" => CreateBuilder().Delete(),
            "PATCH" => CreateBuilder().Patch(),
            "HEAD" => CreateBuilder().Head(),
            "OPTIONS" => CreateBuilder().Options(),
            _ => CreateBuilder().Trace(),
        };

        Assert.Equal(expected, builder.Method.ToString());
    }

    [Fact]
    public void SetHeaderReplacesExistingValue()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .AddHeader("x-rpc-client-type", "1")
            .AddHeader("x-rpc-client-type", "2");

        Assert.Equal(["1", "2"], builder.Headers.GetValues("x-rpc-client-type").ToArray());

        builder = builder.SetHeader("x-rpc-client-type", "5");

        Assert.Equal(["5"], builder.Headers.GetValues("x-rpc-client-type").ToArray());
    }

    [Fact]
    public void SetRefererWritesRefererHeader()
    {
        HttpRequestMessageBuilder builder = CreateBuilder().SetReferer("https://webstatic.mihoyo.com/");

        Assert.Equal(["https://webstatic.mihoyo.com/"], builder.Headers.GetValues("Referer").ToArray());
    }

    [Fact]
    public void AddHeaderNullNameThrows()
    {
        HttpRequestMessageBuilder builder = CreateBuilder();

        Assert.Throws<ArgumentNullException>(() => builder.AddHeader(null!, "value"));
        Assert.Throws<ArgumentNullException>(() => builder.SetHeader(null!, "value"));
    }

    [Fact]
    public void RemoveHeaderDeletesAllMatchingValues()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .AddHeader("x-rpc-device_id", "abc")
            .AddHeader("x-rpc-device_id", "def");

        builder = builder.RemoveHeader("x-rpc-device_id");

        Assert.False(builder.Headers.Contains("x-rpc-device_id"));

        builder = builder.RemoveHeader(null);
        builder = builder.RemoveHeader([]);
        Assert.NotNull(builder);
    }

    [Fact]
    public void ClearHeadersEmptiesEverything()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .AddHeader("a", "1")
            .AddHeader("b", "2")
            .ClearHeaders();

        Assert.Empty(builder.Headers);
    }

    [Fact]
    public void ConfigureHeadersRunsCustomAction()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .ConfigureHeaders(headers => headers.Add("Authorization", "Bearer token"));

        Assert.Equal(["Bearer token"], builder.Headers.GetValues("Authorization").ToArray());
    }

    [Fact]
    public void IfConditionallyAppliesAction()
    {
        HttpRequestMessageBuilder builder = CreateBuilder()
            .If(true, b => b.Get())
            .If(false, b => b.Post());

        Assert.Equal(HttpMethod.Get, builder.Method);
    }

    [Fact]
    public void BuilderRejectsNullMessageAndNullMethod()
    {
        Assert.Throws<ArgumentNullException>(() => new HttpRequestMessageBuilder(null!, new TestSerializer()) { HttpRequestMessage = null! });
        Assert.Throws<ArgumentNullException>(() => CreateBuilder().SetMethod((HttpMethod)null!));
    }

    [Fact]
    public void RelativeUriIsAccepted()
    {
        HttpRequestMessageBuilder builder = CreateBuilder().SetRequestUri("api/getGachaLog", UriKind.Relative);

        Assert.NotNull(builder.RequestUri);
        Assert.False(builder.RequestUri!.IsAbsoluteUri);
    }
}
