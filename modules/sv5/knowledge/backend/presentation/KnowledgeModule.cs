using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Routing;
using ObeAunQa.Modules.Knowledge.Application;
using ObeAunQa.Modules.Knowledge.Infrastructure;
namespace ObeAunQa.Modules.Knowledge;

public static class KnowledgeModule
{
    public static IServiceCollection AddKnowledgeModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<KnowledgeDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("Postgres"), p => p.MigrationsHistoryTable("__EFMigrationsHistory", "knowledge")));
        services.Configure<KnowledgeAiOptions>(o => {
            o.Url = configuration["AI_SERVICE_URL"] ?? "http://localhost:8000";
            o.SharedKey = configuration["AI_SERVICE_KEY"] ?? "";
        });
        var perMinute = int.TryParse(configuration["CHAT_RATE_LIMIT_PER_MINUTE"], out var configured) && configured is > 0 and <= 600 ? configured : 10;
        var inFlight = int.TryParse(configuration["CHAT_MAX_IN_FLIGHT"], out var running) && running is > 0 and <= 20 ? running : 2;
        services.Configure<KnowledgeChatOptions>(o => { o.RequestsPerMinute = perMinute; o.MaxInFlight = inFlight; });
        AddChatRateLimit(services, perMinute);
        services.AddHttpClient<IKnowledgePipeline, PythonKnowledgePipeline>(http => http.Timeout = TimeSpan.FromMinutes(10));
        services.AddScoped<IKnowledgeRepository, EfKnowledgeRepository>();
        // Chatbot search reads the SV4 index (contract step 2); the KB page still uses the old pipeline until its adapter lands.
        services.AddScoped<IKnowledgeSearchRepository, IndexKnowledgeSearchRepository>();
        services.AddHttpClient<IKnowledgeChatPipeline, PythonKnowledgeChatPipeline>(http => http.Timeout = TimeSpan.FromSeconds(140));
        services.AddScoped<KnowledgeChatService>();
        services.AddScoped<ChatAcademicScope>();
        services.AddScoped<ICurriculumChatSource, CurriculumChatSource>();
        services.AddScoped<IChatThreadRepository, EfChatThreadRepository>();
        services.AddHttpClient<IChatAgent, PythonChatAgent>(http => http.Timeout = TimeSpan.FromMinutes(8));
        services.AddHostedService<ChatAgentWorker>();
        services.AddScoped<IngestionProcessor>();
        services.AddHostedService<IngestionWorker>();
        services.AddExceptionHandler<KnowledgeExceptionHandler>();
        return services;
    }

    /// <summary>
    /// Sliding window of <paramref name="perMinute"/> questions per account (falls back to the client IP), so one account
    /// cannot burn the LLM budget. In-memory per API instance; EfChatThreadRepository adds a durable check behind it.
    /// </summary>
    private static void AddChatRateLimit(IServiceCollection services, int perMinute) => services.AddRateLimiter(options =>
    {
        // Partitioned by account id (never by display name), so every conversation of one account shares one budget.
        static string Account(HttpContext http) =>
            http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "ip:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy(KnowledgeChatOptions.RateLimitPolicy, http => RateLimitPartition.GetSlidingWindowLimiter(
            "chat:" + Account(http),
            _ => new SlidingWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6, QueueLimit = 0 }));
        // Creating conversations spends no tokens but must not be a way to flood the database.
        options.AddPolicy(KnowledgeChatOptions.ThreadRateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
            "chat-threads:" + Account(http),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        options.OnRejected = async (context, ct) =>
        {
            int? seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? (int)Math.Ceiling(retry.TotalSeconds) : null;
            if (seconds is > 0) context.HttpContext.Response.Headers.RetryAfter = seconds.Value.ToString(CultureInfo.InvariantCulture);
            var chat = context.HttpContext.Request.Path.StartsWithSegments("/api/knowledge/chat");
            await Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many requests",
                detail: chat ? KnowledgeChatOptions.LimitMessage(perMinute, seconds) : "Bạn thao tác hơi nhanh. Vui lòng thử lại sau ít phút nhé.")
                .ExecuteAsync(context.HttpContext);
        };
    });

    public static IEndpointRouteBuilder MapKnowledgeModule(this IEndpointRouteBuilder endpoints)
    {
        KnowledgeEndpoints.Map(endpoints); KnowledgeChatEndpoints.Map(endpoints); ChatAgentInternalEndpoints.Map(endpoints); return endpoints;
    }
}
