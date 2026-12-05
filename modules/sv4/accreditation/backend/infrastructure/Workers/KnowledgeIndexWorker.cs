using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

// Knowledge base ingestion worker (SV4): turns queued documents into chunks with embeddings under a lease, one at a time.
// Without an embedding key the queue simply waits; it starts as soon as the AI service reports one. System context: every
// row it writes takes the school of its source document.
public sealed class KnowledgeIndexWorker(IServiceScopeFactory scopes, ILogger<KnowledgeIndexWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(3);
            try
            {
                using var scope = scopes.CreateScope();
                var configuration = await scope.ServiceProvider.GetRequiredService<ISarPipeline>().ConfigurationAsync(stoppingToken);
                if (!configuration.EmbeddingConfigured || string.IsNullOrWhiteSpace(configuration.EmbeddingModel))
                    delay = TimeSpan.FromSeconds(30);
                else if (await scope.ServiceProvider.GetRequiredService<IKnowledgeIndexRepository>().ClaimAsync(stoppingToken) is { } job)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    timeout.CancelAfter(TimeSpan.FromMinutes(10));
                    try
                    {
                        await scope.ServiceProvider.GetRequiredService<KnowledgeIndexer>().ProcessAsync(job, configuration.EmbeddingModel!, timeout.Token);
                        continue;
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        var message = ex switch
                        {
                            AiServiceException ai => ai.Message,
                            DocumentException d => d.Message,
                            OperationCanceledException => "Index vượt 10 phút. Hãy chia nhỏ tài liệu và thử lại.",
                            InvalidOperationException { Message: { } m } when m.StartsWith("SAR vượt") => m,
                            _ => "Index thất bại. Kiểm tra dịch vụ lưu trữ/embedding và thử lại.",
                        };
                        // Provider bodies and document text never enter logs or errors.
                        logger.LogWarning("Knowledge index {DocumentId} failed ({ErrorType})", job.DocumentId, ex.GetType().Name);
                        using var failure = scopes.CreateScope();
                        await failure.ServiceProvider.GetRequiredService<IKnowledgeIndexRepository>().FailAsync(job, message, stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Knowledge index worker unavailable ({ErrorType}); check migrations and database", ex.GetType().Name); }
            try { await Task.Delay(delay, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
