using HWJY.Collector.Core;
namespace HWJY.Collector.Local;

public static class RuntimeFactory
{
    public static ICollectionRuntime Create()=>Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE") is null ?
        new LocalTarget() : ConfiguredRuntime.Load();
}
