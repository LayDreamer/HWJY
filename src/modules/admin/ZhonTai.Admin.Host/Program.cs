using HWJY.Marketing.CodeTrace;
using HWJY.Marketing.Stocktake;
using HWJY.Marketing.CampaignDesign;
using HWJY.Data.UnitReview;
using Autofac;
using HWJY.Collector.Local;
using HWJY.Data;
using FreeScheduler;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Reflection;
using System.Linq;
using Savorboard.CAP.InMemoryMessageQueue;
using ZhonTai.Admin.Core;
using ZhonTai.Admin.Core.Configs;
using ZhonTai.Admin.Core.Consts;
using ZhonTai.Admin.Core.Db;
using ZhonTai.Admin.Core.Startup;
using ZhonTai.Admin.Services.TaskScheduler;
using ZhonTai.Admin.Tools.TaskScheduler;
using ZhonTai.ApiUI;
using ZhonTai.Common.Helpers;
using ZhonTai.Admin.Repositories;
using ZhonTai.Admin.Core.Extensions;
using DotNetCore.CAP.Messages;
using System.Text.Encodings.Web;

var workerMode = args.Any(arg => string.Equals(arg, "--worker", StringComparison.OrdinalIgnoreCase));
var trialProfile = TrialModules.Resolve(workerMode);
var combined = Environment.GetEnvironmentVariable("HWJY_I02");
if(combined!=null && (combined!="split-v1" || trialProfile.Enabled!="A05" || !IntegrationService.Enabled ||
    Environment.GetEnvironmentVariable("HWJY_MKT03")!="trial-v1")) throw new InvalidOperationException("I02.Isolation");
var verifiedPubWorker = false;
var traceLab = trialProfile.Enabled == "A03";
var reviewLab = trialProfile.Enabled == "A04";
var designLab = trialProfile.Enabled == "A06";
var tracePort = traceLab ? int.Parse(Environment.GetEnvironmentVariable("CT_API_PORT")) : 0;
HWJY.Collector.Core.ICollectionRuntime localCollection = null;
if (Environment.GetEnvironmentVariable("HWJY_FORMAL_PROFILE")!=null || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HWJY_G1_LOCAL")))
{
    if (workerMode || Environment.GetEnvironmentVariable("HWJY_PUB01") == "1")
    {
        Console.Error.WriteLine(workerMode ? "G1.NoScheduler" : "G1 and the PUB trial require separate database profiles.");
        Environment.ExitCode = 2;
        return;
    }
    localCollection = RuntimeFactory.Create();
    var cfg = localCollection.Settings;
    using var appCheck = localCollection.Open(cfg.Main, "g1_app");
    using var logCheck = localCollection.Open(cfg.Log, "g1_log");
    Environment.SetEnvironmentVariable("DbConfig__ConnectionString", localCollection.Connection(cfg.Main, "g1_app"));
    Environment.SetEnvironmentVariable("DbConfig__Dbs__0__ConnectionString", localCollection.Connection(cfg.Log, "g1_log"));
}
var hostArgs = args.Where(arg => !string.Equals(arg, "--worker", StringComparison.OrdinalIgnoreCase)).ToArray();
const string p0AcceptanceEnvironment = "P0DataPermissionAcceptance";
bool CatalogEnabled(HostAppContext context) => !workerMode && context.Environment.IsDevelopment()
    && Environment.GetEnvironmentVariable("HWJY_PUB01") == "1";

static bool IsP0AcceptanceFixtureEnabled(HostAppContext context) =>
    context.Environment.IsEnvironment(p0AcceptanceEnvironment)
    && string.Equals(
        Environment.GetEnvironmentVariable("ADMINCORE_ENABLE_P0_ACCEPTANCE_FIXTURES"),
        "true",
        StringComparison.OrdinalIgnoreCase);

// 宿主应用实例
var host = new HostApp(new HostAppOptions
{
    //前置配置FreeSql
    ConfigurePreFreeSql = (freeSql, dbConfig) =>
    {
        freeSql.UseJsonMap(); //启用JsonMap功能
        freeSql.UseLogDb(dbConfig); //使用日志数据库
    },
    //配置FreeSql构建器
    ConfigureFreeSqlBuilder = (freeSqlBuilder, dbConfig) =>
    {
        if (dbConfig.Type == FreeSql.DataType.QuestDb)
        {
            freeSqlBuilder.UseQuestDbRestAPI(Environment.GetEnvironmentVariable("HWJY_QUEST_URL") ?? throw new InvalidOperationException("HWJY_QUEST_URL"), Environment.GetEnvironmentVariable("HWJY_QUEST_USER") ?? throw new InvalidOperationException("HWJY_QUEST_USER"), Environment.GetEnvironmentVariable("HWJY_QUEST_PASSWORD") ?? throw new InvalidOperationException("HWJY_QUEST_PASSWORD"));
        }
    },
    //配置FreeSql
    ConfigureFreeSql = (freeSql, dbConfig) =>
    {
        if (dbConfig.Key == DbKeys.TaskDb)
        {
            freeSql.SyncSchedulerStructure(dbConfig, TaskSchedulerServiceExtensions.ConfigureScheduler);
        }
    },
    //配置前置服务
    ConfigurePreServices = context =>
    {
        DbKeys.LogDb = "logdb";
        trialProfile.Validate(context);
        if (traceLab) context.Services.AddTraceLab(context.Environment, AppInfo.GetRequiredService<DbConfig>(false), tracePort);
        if (reviewLab) context.Services.AddScoped<HWJY.Data.Contracts.IUnitReviewLookup, UnitReviewService>();
        if (designLab) DesignLab.AddOpenApi(context.Services);
        if (trialProfile.Enabled != null)
            context.Services.ConfigureSwaggerGen(o => o.OperationFilter<TrialOpenApi>());
        if (localCollection != null)
        {
            var db = AppInfo.GetRequiredService<DbConfig>(false);
            if (localCollection.Local && !context.Environment.IsDevelopment() || db.Dbs?.Length != 1 ||
                new[] { db, db.Dbs[0] }.Any(c => c.CreateDb || c.SyncData || c.SyncUpdateData || c.GenerateData || c.SyncStructure))
                throw new InvalidOperationException("G1.UnsafeConfiguration");
            context.Services.AddLocalCollection(localCollection);
        }
        // The optional PUB worker owns a separate cloud. Verify both databases before AddDb,
        // without registering catalog controllers or enabling any trial module on the worker.
        if (workerMode && context.Environment.IsDevelopment() &&
            Environment.GetEnvironmentVariable("HWJY_PUB01") == "1" &&
            Environment.GetEnvironmentVariable("DB_HOST") == "db" &&
            Environment.GetEnvironmentVariable("DB_PORT") == "33307")
        {
            CatalogStartup.Verify(context.Configuration);
            verifiedPubWorker = true;
        }
        if (CatalogEnabled(context))
        {
            CatalogStartup.Verify(context.Configuration);
            if (Environment.GetEnvironmentVariable("HWJY_PRODUCT_LOCAL") == "v1")
                context.Services.AddScoped<Hwjy.Public.Contracts.INdProducts, HWJY.Data.Governance.NdProducts>();
            context.Services.ConfigureSwaggerGen(options =>
            {
                options.OperationFilter<CatalogOpenApi>();
                options.SchemaFilter<CatalogOpenApi>();
            });
            context.Services.AddScoped<ZhonTai.Admin.Services.User.ICatalogScope, ZhonTai.Admin.Services.User.CatalogScope>();
        }

        context.Services.Configure<TaskSchedulerConfig>(context.Configuration.GetSection("TaskScheduler"));
    },
    //配置后置服务
    ConfigurePostServices = context =>
    {
        Hwjy.Messaging.Registration.AddReliableMessaging(context.Services, context.Configuration, workerMode);
        if (trialProfile.Enabled == "A05" && ChannelService.Enabled)
        {
            if(IntegrationService.Enabled)
            {
                context.Services.AddSingleton<HWJY.Data.Contracts.IGovernedProducts, HWJY.Data.Data01.GovernedProducts>();
                if(combined!=null)
                {
                    context.Services.AddSingleton<TrialFeedRuntime>();
                    context.Services.AddSingleton(p=>new LocalData(p.GetRequiredService<TrialFeedRuntime>()));
                    context.Services.AddScoped<HWJY.Data.Contracts.IBatchFeed>(p=>{
                        var ctx=p.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext;
                        if(ctx?.Items["I02.Scope"] is not HWJY.Data.Contracts.Data01.Scope s ||
                           !Equals(ctx.Items["P0.AuthorizedOrg"],ctx.Items["I02.Org"]))
                            throw new InvalidOperationException("I02.Denied");
                        return new HWJY.Data.Data01.BatchFeed(p.GetRequiredService<LocalData>(),s);
                    });
                }
                context.Services.AddSingleton<LinkRuntime>();
                context.Services.AddSingleton<ILinkDirectory>(p=>p.GetRequiredService<LinkRuntime>());
                context.Services.AddSingleton<Hwjy.Messaging.ILocalQueueScope>(_ => new PlatformQueue());
                context.Services.AddSingleton<ILinkRuntime>(p=>p.GetRequiredService<LinkRuntime>());
                context.Services.AddHostedService(p=>p.GetRequiredService<LinkRuntime>());
            }
            context.Services.AddScoped<Hwjy.Messaging.Contracts.IConsumer, StockProjection>();
            context.Services.AddHostedService<Hwjy.Messaging.MessageWorker>();
        }

        //添加cap事件总线
        var appConfig = AppInfo.GetRequiredService<AppConfig>(false);
        Assembly[] assemblies = AssemblyHelper.GetAssemblyList(appConfig.AssemblyNames);

        //var dbConfig = AppInfo.GetRequiredService<DbConfig>(false);
        //var rabbitMQ = context.Configuration.GetSection("CAP:RabbitMq").Get<RabbitMQOptions>();
        context.Services.AddCap(config =>
        {
            config.DefaultGroupName = "zhontai.admin";
            //开发阶段不同开发人员的消息区分，可以通过配置版本号实现
            config.Version = "v1";
            config.FailedRetryCount = 5;
            config.FailedRetryInterval = 15;
            config.EnablePublishParallelSend = true;
            config.UseStorageLock = true;
            config.JsonSerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

            config.UseInMemoryStorage();
            config.UseInMemoryMessageQueue();
            //config.UseMySql(dbConfig.ConnectionString);
            //config.UseRabbitMQ(mqConfig => {
            //    mqConfig.HostName = rabbitMQ.HostName;
            //    mqConfig.Port = rabbitMQ.Port;
            //    mqConfig.UserName = rabbitMQ.UserName;
            //    mqConfig.Password = rabbitMQ.Password;
            //    mqConfig.ExchangeName = rabbitMQ.ExchangeName;
            //});

            config.FailedThresholdCallback = failed =>
            {
                AppInfo.Log.Error($@"消息处理失败！类型: {failed.MessageType},
已重试 {config.FailedRetryCount} 次仍失败，需人工处理。消息名称: {failed.Message.GetName()}");
            };

            config.UseDashboard();
        }).AddSubscriberAssembly(assemblies);

        //添加任务调度
        context.Services.AddTaskScheduler(DbKeys.TaskDb, options =>
        {
            // API 进程仅管理任务；持久化任务只在显式 --worker 进程中执行。
            options.StartPersistentTasks = workerMode;
            options.ConfigureFreeSql = TaskSchedulerServiceExtensions.ConfigureScheduler;

            //配置任务调度
            options.ConfigureFreeSchedulerBuilder = freeSchedulerBuilder =>
            {
                static void OnExecuting(TaskInfo task)
                {
                    if (task.Topic?.StartsWith("[shell]") == true)
                    {
                        TaskSchedulerServiceExtensions.ExecuteGrpc(task);
                    }
                }

                freeSchedulerBuilder
                    .OnExecuting(task => OnExecuting(task))
                    .OnExecuted((task, taskLog) =>
                    {
                        try
                        {
                            if (!taskLog.Success)
                            {
                                var taskService = AppInfo.GetRequiredService<TaskService>();
                                var taskInfo = taskService.GetAsync(task.Id).Result;

                                //失败重试
                                TaskSchedulerServiceExtensions.FailedRetry(taskInfo, task, taskLog, OnExecuting);

                                //发送告警邮件
                                TaskSchedulerServiceExtensions.SendAlarmEmail(taskInfo, task, taskLog);
                            }
                        }
                        catch (Exception ex)
                        {
                            AppInfo.Log.Error(ex);
                        }
                    });
            };
        });

        //添加滑块验证
        context.Services.AddSlideCaptcha();
    },
    //配置Autofac容器
    ConfigureAutofacContainer = (builder, context) =>
    {
        builder.RegisterGeneric(typeof(AdminRepositoryBase<>)).InstancePerLifetimeScope().PropertiesAutowired();
        builder.RegisterGeneric(typeof(LogRepositoryBase<>)).InstancePerLifetimeScope().PropertiesAutowired();

        // 测试程序集不被生产 Host 引用或默认扫描；仅专用验收环境显式注册技术 API 服务。
        if (IsP0AcceptanceFixtureEnabled(context))
        {
            builder.RegisterAssemblyTypes(Assembly.Load("ZhonTai.Admin.Tests"))
                .Where(type => type.Name == "P0DataPermissionFixtureService")
                .AsSelf()
                .InstancePerLifetimeScope()
                .PropertiesAutowired();
        }
    },
    // Worker 复用同一宿主装配，但只绑定本机随机端口，避免对外暴露第二套 API。
    ConfigureWebApplicationBuilder = builder =>
    {
        if (localCollection != null)
        {
            var port = localCollection.ApiPort;
            // Only the explicit R1 parallel mock can override its legacy listener.
            if (Environment.GetEnvironmentVariable("HWJY_G1_ACCEPT_SLOT") == "parallel")
            {
                if (!localCollection.Local || Environment.GetEnvironmentVariable("HWJY_G1_LOCAL") != "lab" || port != 18502 ||
                    !int.TryParse(Environment.GetEnvironmentVariable("HWJY_G1_API_PORT"), out port) ||
                    port != 18522)
                    throw new InvalidOperationException("G1.ParallelEndpoint");
            }
            builder.Configuration["Kestrel:Endpoints:Default:Url"] = $"http://127.0.0.1:{port}";
            builder.Configuration["Kestrel:Endpoints:Grpc:Url"] = $"http://127.0.0.1:{port + 1}";
        }
        if (traceLab)
        {
            builder.Configuration["Kestrel:Endpoints:Default:Url"] = $"http://127.0.0.1:{tracePort}";
            builder.Configuration["Kestrel:Endpoints:Grpc:Url"] = $"http://127.0.0.1:{tracePort + 1}";
        }
        if (workerMode)
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
        }
    },
    //配置Mvc。技术验收 API 不是生产 Host 的编译时引用，须在受控环境显式作为 ApplicationPart 注册。
    ConfigureMvcBuilder = (builder, context) =>
    {
        // The Web SDK can discover referenced assemblies even without an explicit AddApplicationPart call.
        var localApi = typeof(NandaService).Assembly;
        builder.ConfigureApplicationPartManager(parts =>
        {
            foreach (var part in parts.ApplicationParts.OfType<Microsoft.AspNetCore.Mvc.ApplicationParts.AssemblyPart>()
                         .Where(part => part.Assembly == localApi || part.Assembly == typeof(CodeTraceService).Assembly).ToArray())
                parts.ApplicationParts.Remove(part);
        });
        if (localCollection != null || reviewLab) builder.AddApplicationPart(localApi);
        if (trialProfile.Marketing || (CatalogEnabled(context) && CampaignOpsService.Selected)) builder.AddApplicationPart(typeof(CodeTraceService).Assembly);
        builder.AddMvcOptions(o => o.Conventions.Add(new TrialControllers(trialProfile.Enabled, localCollection != null)));
        if (context.Environment.IsDevelopment()) builder.AddApplicationPart(typeof(Hwjy.G0.CategoryService).Assembly);
        // Exclude the SDK-generated application part unless the isolated package opted in.
        var catalogAssembly = typeof(Hwjy.Public.CatalogService).Assembly;
        var parts = builder.PartManager.ApplicationParts;
        foreach (var part in parts.Where(p => p.Name == catalogAssembly.GetName().Name).ToList())
            parts.Remove(part);
        if (CatalogEnabled(context)) builder.AddApplicationPart(catalogAssembly);
        if (IsP0AcceptanceFixtureEnabled(context))
        {
            builder.AddApplicationPart(Assembly.Load("ZhonTai.Admin.Tests"));
        }
    },
    ConfigureDynamicApiWithContext = (options, context) =>
    {
        if (trialProfile.Marketing || (CatalogEnabled(context) && CampaignOpsService.Selected)) options.AddAssemblyOptions(typeof(CodeTraceService).Assembly);
        if (localCollection != null || reviewLab) options.AddAssemblyOptions(typeof(NandaService).Assembly);
        if (context.Environment.IsDevelopment()) options.AddAssemblyOptions(typeof(Hwjy.G0.CategoryService).Assembly);
        if (CatalogEnabled(context)) options.AddAssemblyOptions(typeof(Hwjy.Public.CatalogService).Assembly);
        // 测试程序集没有被生产 Host 引用。只有专用验收环境和显式开关同时开启时才反射登记。
        if (IsP0AcceptanceFixtureEnabled(context))
        {
            options.AddAssemblyOptions(Assembly.Load("ZhonTai.Admin.Tests"));
        }
    },
    //配置后置中间件
    ConfigurePostMiddleware = context =>
    {
        var app = context.App;
        var env = app.Environment;
        var appConfig = app.Services.GetService<AppConfig>();

        // AddDb supplies an externally constructed singleton. Release it after all hosted services
        // stop in the local two-database stack, including its worker and the disabled catalog probe.
        var trial = !workerMode && Environment.GetEnvironmentVariable("HWJY_PUB01") is "1" or "0"
            && Environment.GetEnvironmentVariable("HWJY_PUB01_SERVER") != null;
        var developmentStack = localCollection == null && Environment.GetEnvironmentVariable("DB_HOST") == "mysql"
            && Environment.GetEnvironmentVariable("DB_PORT") == "3306";
        if ((env.IsDevelopment() && (trial || verifiedPubWorker || developmentStack || trialProfile.Profile != null)) || env.IsEnvironment("G2Isolated"))
        {
            var databases = app.Services.GetRequiredService<FreeSql.FreeSqlCloud>();
            app.Lifetime.ApplicationStopped.Register(((IDisposable)databases).Dispose);
        }

        #region 新版Api文档

        if (env.IsDevelopment() || appConfig.ApiUI.Enable)
        {
            app.UseApiUI(options =>
            {
                options.RoutePrefix = appConfig.ApiUI.RoutePrefix;
                appConfig.Swagger.Projects?.ForEach(project =>
                {
                    options.SwaggerEndpoint($"/{options.RoutePrefix}/swagger/{project.Code.ToLower()}/swagger.json",
                        project.Name);
                });
            });
        }

        #endregion
    },
    ConfigureSwaggerUI = options =>
    {
        //options.DocExpansion(Swashbuckle.AspNetCore.SwaggerUI.DocExpansion.Full);
    }
});

try { host.Run(hostArgs, typeof(Program).Assembly); }
catch (CatalogStartup.Rejected rejection)
{
    // Only a rejected candidate preflight is a controlled failure. Other Host failures still propagate.
    Console.Error.WriteLine($"CatalogStartup: {rejection.Message}");
    Environment.ExitCode = 1;
}

#if DEBUG
public partial class Program
{
}
#endif
