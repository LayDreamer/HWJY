using System;
using System.Linq;
using HWJY.Data;
using HWJY.Data.UnitReview;
using HWJY.Marketing.CampaignDesign;
using HWJY.Marketing.CodeTrace;
using HWJY.Marketing.Stocktake;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Hosting;
using ZhonTai.Admin.Core.Startup;

// A single Host owns one database profile. Multiple independent Hosts can run together.
internal sealed record TrialModules(string Profile, string Enabled)
{
    internal bool Marketing => Enabled is "A03" or "A05" or "A06";

    internal static TrialModules Resolve(bool worker)
    {
        string Read(string key) => Environment.GetEnvironmentVariable(key);
        var profile = Read("HWJY_I01");
        string selected = null;
        foreach (var (id, flag, expected) in new[] {
            ("A03","HWJY_CT_LAB","isolated"), ("A04","HWJY_A04_LOCAL","lab"),
            ("A05","HWJY_A05_LAB","stocktake-v1"), ("A06","HWJY_M02_LAB","b72f91") })
        {
            if (string.IsNullOrEmpty(Read(flag))) continue;
            if (Read(flag) != expected || profile != id || selected != null)
                throw new InvalidOperationException("I01.InvalidCombination");
            selected = id;
        }
        if (profile != null && (profile is not ("A03" or "A04" or "A05" or "A06") || worker ||
            Read("HWJY_G1_LOCAL") != null || Read("HWJY_FORMAL_PROFILE") != null ||
            Read("HWJY_PUB01") != null || Read("ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES") != null ||
            Read("ASPNETCORE_ENVIRONMENT") != "Development" || Read("DOTNET_ENVIRONMENT") is not (null or "Development")))
            throw new InvalidOperationException("I01.IsolationRequired");
        return new(profile, selected);
    }

    internal void Validate(HostAppContext context)
    {
        if (Profile == null) return;
        var key = Profile switch { "A03" => "CT_LAB_UUID", "A04" => "HWJY_A04_UUID",
            "A05" => "HWJY_A05_UUID", _ => "HWJY_M02_UUID" };
        if (!context.Environment.IsDevelopment() ||
            !bool.TryParse(context.Configuration["P0SchemaGuard:Enabled"], out var guard) || !guard ||
            (Enabled != null && (!Guid.TryParse(Environment.GetEnvironmentVariable(key), out var uuid) ||
                uuid == Guid.Empty || !Guid.TryParse(context.Configuration["P0SchemaGuard:ServerUuid"], out var pinned) ||
                uuid != pinned)) || Enabled == "A05" && !StocktakeLab.Enabled(context.Environment) ||
            Enabled == "A06" && !DesignLab.Enabled(context.Environment) ||
            string.Equals(context.Configuration["ReliableMessaging:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("I01.ProfileMismatch");
    }
}

// DynamicApi discovers entire assemblies. Remove all non-selected controllers from
// the final application model, before endpoint descriptors or ApiExplorer are built.
internal sealed class TrialControllers(string selected, bool collection) : IApplicationModelConvention
{
    public void Apply(ApplicationModel model)
    {
        foreach (var controller in model.Controllers.ToArray())
        {
            var type = controller.ControllerType.AsType();
            if (type == typeof(CampaignOpsService) && selected == null && !collection && CampaignOpsService.Selected) continue;
            if (selected == "A05" && IntegrationService.Enabled && type == typeof(IntegrationService)) continue;
            if (selected == "A05" && ChannelService.Enabled && type == typeof(ChannelService)) continue;
            if (type.Assembly == typeof(CodeTraceService).Assembly && type != (selected switch
                { "A03" => typeof(CodeTraceService), "A05" => typeof(StocktakeService),
                  "A06" => typeof(CampaignDesignService), _ => null }))
                model.Controllers.Remove(controller);
            if (type.Assembly == typeof(NandaService).Assembly &&
                type != (collection ? typeof(NandaService) : selected == "A04" ? typeof(UnitReviewService) : null))
                model.Controllers.Remove(controller);
        }
    }
}
