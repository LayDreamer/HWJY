using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;
using ZhonTai.Admin.Core.Middlewares;

namespace ZhonTai.Admin.Tests.G1;

[Trait("P0Gate", "Required"), Trait("G1", "Unit")]
public sealed class AuditTests
{
    private sealed class Sink : ILogger<ExceptionMiddleware>
    {
        public string Line { get; private set; }
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception error,
            Func<TState, Exception, string> formatter) => Line = formatter(state, error) + error;
    }

    [Fact]
    public async Task R2_UnexpectedDoesNotWriteHeadersInnerMessageOrPayload()
    {
        var http = new DefaultHttpContext();
        const string marker = "R2PrivateUnexpectedMarker";
        http.Request.Headers.UserAgent = marker;
        http.Request.Headers[P0RequestContextMiddleware.TraceIdHeader] = "AuditServer500";
        using var response = new MemoryStream();
        http.Response.Body = response;
        var sink = new Sink();
        var middleware = new ExceptionMiddleware(_ => throw new InvalidOperationException(marker, new Exception(marker)), sink);
        await middleware.InvokeAsync(http);
        Assert.Equal(500, http.Response.StatusCode);
        Assert.Contains("AuditServer500", sink.Line);
        Assert.Contains("InvalidOperationException", sink.Line);
        Assert.DoesNotContain(marker, sink.Line);
        var text = System.Text.Encoding.UTF8.GetString(response.ToArray());
        Assert.Contains("P0.Unexpected", text);
        Assert.Contains("AuditServer500", text);
        Assert.DoesNotContain(marker, text);
    }
}
