using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ZhonTai.Admin.Tests.Acceptance;

public sealed partial class HostMySqlAcceptanceTests
{
    [HostMySqlAcceptanceFact]
    [Trait("P0Dependency", "MySql"), Trait("P0Gate", "Required"), Trait("Stocktake", "Isolation")]
    public async Task A05_OrdinaryHostExposesNeitherStocktakeActionsNorMenus()
    {
        Assert.True(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_A05_LAB")));
        var main = P0MySqlAcceptanceEnvironment.RequireConnection(MainConnectionVariable);
        var log = P0MySqlAcceptanceEnvironment.RequireConnection(LogConnectionVariable);
        using var cleanup = AcceptanceFixtureCleanup.ForMySql(main);
        WriteHostConfigs(main, log);
        using var factory = CreateHost();
        using var client = factory.CreateClient();
        await LoginAsync(client);
        using var scope = factory.Services.CreateScope();
        var actions = scope.ServiceProvider.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items;
        Assert.NotEmpty(actions);
        Assert.DoesNotContain(actions, action => action.DisplayName?.Contains("StocktakeService", StringComparison.Ordinal) == true);
        const string prefix = "/api/admin/stocktake/";
        using var scopeReply = await client.GetAsync(prefix + "scope");
        Assert.Equal(HttpStatusCode.NotFound, scopeReply.StatusCode);
        foreach (var name in new[] { "page", "detail", "create", "report", "review", "precheck" })
        {
            using var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var reply = await client.PostAsync(prefix + name, content);
            Assert.Equal(HttpStatusCode.NotFound, reply.StatusCode);
        }
        foreach (var name in new[] { "get-user-menus", "get-user-permissions" })
        {
            var body = await client.GetStringAsync("/api/admin/auth/" + name);
            Assert.True(IsSuccess(body));
            Assert.DoesNotContain("stocktake", body, StringComparison.OrdinalIgnoreCase);
        }
    }
}
