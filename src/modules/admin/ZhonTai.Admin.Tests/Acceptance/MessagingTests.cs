using System;
using System.Collections.Generic;
using System.Linq;
using Hwjy.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace ZhonTai.Admin.Tests.Acceptance;

[Trait("P0Gate", "Required")]
public class MessagingTests
{
    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, 0)]
    public void OnlyEnabledWorkersPoll(bool worker, bool enabled, int expected)
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            ["ReliableMessaging:Enabled"] = enabled.ToString()
        }).Build();
        Registration.AddReliableMessaging(services, config, worker);
        Assert.Equal(expected, services.Count(s => s.ServiceType == typeof(IHostedService)));
    }

    [Fact]
    public void BackoffIsBounded()
    {
        var settings = new MessagingOptions();
        Assert.Equal(1000, settings.Delay(1));
        Assert.Equal(2000, settings.Delay(2));
        Assert.Equal(60000, settings.Delay(100));
    }

    [Fact]
    public void RejectUnsafeHeartbeat() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new MessagingOptions { RenewMs = 20000 }.Validate());
}
