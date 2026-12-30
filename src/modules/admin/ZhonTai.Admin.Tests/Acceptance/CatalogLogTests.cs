using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Hwjy.Public;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProtoBuf.Grpc;
using Xunit;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Dto;
using ZhonTai.Admin.Core.GrpcServices;
using ZhonTai.Admin.Core.GrpcServices.Dtos;
using ZhonTai.Admin.Core.Handlers;
using ZhonTai.Admin.Core.Helpers;
using ZhonTai.Admin.Core.Protos;
using ZhonTai.Admin.Tools.Cache;

namespace ZhonTai.Admin.Tests.Acceptance;

[Trait("P0Gate", "Required")]
public class CatalogLogTests
{
    private sealed class Sink : IOprationLogGrpcService, ILogger<LogHandler>
    {
        public List<OperationLogAddGrpcInput> Records { get; } = [];
        public int Errors { get; private set; }
        public Task<ProtoLong> AddAsync(OperationLogAddGrpcInput input, CallContext context = default)
        {
            Records.Add(input);
            return Task.FromResult(new ProtoLong(1));
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception ex, Func<TState, Exception, string> format)
        {
            if (level >= LogLevel.Error) Errors++;
        }
    }

    private static async Task<List<OperationLogAddGrpcInput>> Capture(
        bool catalog, Exception error = null, bool logParams = true, bool logResult = true, string missing = "")
    {
        const string path = "api/admin/catalog/create";
        var template = catalog ? path : "api/admin/ordinary";
        var http = new DefaultHttpContext();
        if (missing != "peer") http.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
        http.Request.Method = "POST";
        http.Request.Path = "/" + template;
        var accessor = new HttpContextAccessor { HttpContext = http };
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var settings = Options.Create(new AppConfig { Log = new LogConfig { Method = LogMethod.Grpc } });
        var apis = new List<ApiModel>();
        if (missing != "api")
            apis.Add(new ApiModel { Path = template, Label = "test", EnabledLog = missing != "off",
                EnabledParams = logParams, EnabledResult = logResult });
        cache.Set(CacheKeys.ApiList, apis);
        var sink = new Sink();
        var helper = new ApiHelper(new MemoryCacheTool(cache), settings, null);
        var handler = new LogHandler(accessor, sink, settings, sink, MutableUser.System, helper);
        var descriptor = new ControllerActionDescriptor
        {
            AttributeRouteInfo = missing == "route" ? null : new AttributeRouteInfo { Template = template },
            EndpointMetadata = catalog && missing != "marker" ? [new OperationMetadataOnlyAttribute()] : [],
            ControllerTypeInfo = (catalog ? typeof(CatalogService) : typeof(CatalogLogTests)).GetTypeInfo(),
            MethodInfo = catalog ? typeof(CatalogService).GetMethod(nameof(CatalogService.CreateAsync)) : null
        };
        var action = new ActionContext(http, new RouteData(), descriptor);
        var executing = new ActionExecutingContext(action, [], new Dictionary<string, object> { ["input"] = "fixture-request" }, null);
        var executed = new ActionExecutedContext(action, [], null)
        {
            Result = new JsonResult("fixture-response"),
            Exception = error
        };
        var calls = 0;
        await handler.LogAsync(executing, () => { calls++; return Task.FromResult(executed); });
        Assert.Equal(1, calls);
        Assert.Same(error, executed.Exception);
        Assert.False(executed.ExceptionHandled);
        Assert.Equal(0, sink.Errors);
        return sink.Records;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OrdinarySuccessHonorsIndependentFlags(bool request, bool response)
    {
        var entry = Assert.Single(await Capture(false, logParams: request, logResult: response));
        Assert.True(entry.Status);
        Assert.Equal(request, entry.Params?.Contains("fixture-request") == true);
        Assert.Equal(response, entry.Result?.Contains("fixture-response") == true);
    }

    [Fact]
    public async Task MissingPeerAddressDoesNotLoseTheLog()
    {
        var entry = Assert.Single(await Capture(false, missing: "peer"));
        Assert.True(entry.Status);
    }

    [Fact]
    // Preserve status, actor and trace. The old request/message assertions documented a leak.
    public async Task OrdinaryExceptionKeepsExistingBehavior()
    {
        var entry = Assert.Single(await Capture(false, ResultOutput.Exception("fixture-error", "Test.Denied", 403), false, false));
        Assert.False(entry.Status);
        Assert.Equal(403, entry.StatusCode);
        Assert.True(string.IsNullOrEmpty(entry.Params));
        Assert.True(string.IsNullOrEmpty(entry.Result));
        Assert.Contains("code=Test.Denied", entry.Msg);
        Assert.Contains("trace=", entry.Msg);
        Assert.DoesNotContain("fixture-", entry.Msg);
    }

    [Fact]
    public async Task OrdinaryFailureWithPayloadFlagsStillKeepsOnlyMetadata()
    {
        foreach (var error in new Exception[] { ResultOutput.Exception("fixture-error", "Test.Denied", 403),
                     new InvalidOperationException("fixture-system") })
        {
            var item = Assert.Single(await Capture(false, error));
            Assert.False(item.Status);
            Assert.True(string.IsNullOrEmpty(item.Params) && string.IsNullOrEmpty(item.Result));
            Assert.DoesNotContain("fixture-", item.Msg);
        }
    }

    [Theory]
    [InlineData(false, "api")]
    [InlineData(true, "api")]
    [InlineData(false, "route")]
    [InlineData(true, "route")]
    [InlineData(true, "off")]
    [InlineData(false, "off")]
    public async Task NoConfiguredRouteDoesNotLogOrRaise(bool catalog, string missing)
    {
        Assert.Empty(await Capture(catalog, new InvalidOperationException("fixture-error"), missing: missing));
    }

    [Theory]
    [InlineData(200, "")]
    [InlineData(403, "")]
    [InlineData(500, "")]
    [InlineData(200, "marker")]
    [InlineData(403, "marker")]
    [InlineData(500, "marker")]
    public async Task CatalogNeverIncludesPayloadEvenWithBothFlagsOn(int status, string missing)
    {
        Exception error = status switch
        {
            403 => ResultOutput.Exception("fixture-revoked", "Pub.Scope", status),
            500 => new InvalidOperationException("fixture-error"),
            _ => null
        };
        var entry = Assert.Single(await Capture(true, error, missing: missing));
        Assert.Equal(status == 200, entry.Status);
        Assert.Equal(status, entry.StatusCode);
        Assert.Equal("api/admin/catalog/create", entry.ApiPath);
        Assert.Equal(MutableUser.System.Id, entry.CreatedUserId);
        Assert.True(string.IsNullOrEmpty(entry.Params));
        Assert.True(string.IsNullOrEmpty(entry.Result));
    }
}
