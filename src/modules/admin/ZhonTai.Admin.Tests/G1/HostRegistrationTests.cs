using System;
using System.Threading.Tasks;
using HWJY.Data.Contracts;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ZhonTai.Admin.Tests.Acceptance;

public sealed partial class HostMySqlAcceptanceTests
{
    [HostMySqlAcceptanceFact]
    [Trait("P0Dependency", "MySql"), Trait("P0Gate", "Required")]
    public async Task G1_T58_NoMockRoutesOrContractsOnOrdinaryHost()
    {
        Assert.True(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_G1_LOCAL")));
        var main = P0MySqlAcceptanceEnvironment.RequireConnection(MainConnectionVariable);
        var log = P0MySqlAcceptanceEnvironment.RequireConnection(LogConnectionVariable);
        using var cleanup = AcceptanceFixtureCleanup.ForMySql(main);
        WriteHostConfigs(main, log);
        using var factory = CreateHost();
        using var client = factory.CreateClient();
        await LoginAsync(client);
        using var scope = factory.Services.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<IProductTrace>());
        var actions = scope.ServiceProvider.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        Assert.NotEmpty(actions);
        Assert.DoesNotContain(actions, x => x.DisplayName?.Contains("NandaService", StringComparison.Ordinal) == true);
        Assert.Null(scope.ServiceProvider.GetService<ITestMapping>());
        foreach (var name in new[] { "runs", "run", "products", "product", "unified", "detail", "trace", "issues", "issue", "raw", "change", "resolve", "board", "browse", "configure", "dispatch", "replay", "export", "maintain", "approve", "handle", "review", "catalog", "backfill", "preview", "rebuild", "chain" })
        {
            var path = "/api/admin/nanda/" + name;
            using var reply = name is "change" or "resolve" or "trace" or "board" or "browse" or "configure" or "dispatch" or "replay" or "export" or "maintain" or "approve" or "handle" or "review" or "catalog" or "backfill" or "preview" or "rebuild" or "chain"
                ? await client.PostAsync(path, new System.Net.Http.StringContent("{}", System.Text.Encoding.UTF8, "application/json"))
                : await client.GetAsync(path);
            Assert.Equal(System.Net.HttpStatusCode.NotFound, reply.StatusCode);
        }
        foreach (var name in new[] { "get-user-menus", "get-user-permissions" })
        {
            var payload = await client.GetStringAsync("/api/admin/auth/" + name);
            Assert.True(IsSuccess(payload));
            Assert.DoesNotContain("nanda", payload, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("g1-", payload, StringComparison.OrdinalIgnoreCase);
        }
    }
}
