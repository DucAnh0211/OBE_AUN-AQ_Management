using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Rules;
using ObeAunQa.SharedKernel;

namespace ObeAunQa.Modules.Accreditation.Infrastructure;

// Polls for SARs with background work (outline to read, confirmed outline to cut, sections queued for the AI) under a
// lease. Runs without an HTTP user (system context); every row it writes takes the school of its accreditation round.
public sealed class SarProcessingWorker(IServiceScopeFactory scopes, ILogger<SarProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var job = await scope.ServiceProvider.GetRequiredService<ISarRepository>().ClaimJobAsync(stoppingToken);
                if (job is not null)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    // A full SAR (≈60 sections, several LLM calls each) can take most of an hour; the lease is renewed per section.
                    timeout.CancelAfter(TimeSpan.FromMinutes(120));
                    try { await scope.ServiceProvider.GetRequiredService<SarProcessor>().ProcessAsync(job, timeout.Token); }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        var message = ex switch
                        {
                            AiServiceException ai => ai.Message,
                            DocumentException d => d.Message,
                            AccreditationNotFoundException n => n.Message,
                            AccreditationConflictException { Code: "sar_lease_lost" } => null,
                            OperationCanceledException => "Xử lý SAR vượt thời gian cho phép. Hãy chia nhỏ SAR hoặc bấm xử lý lại.",
                            _ => "Xử lý SAR thất bại. Kiểm tra AI service và thử lại.",
                        };
                        // SAR text and provider bodies never enter logs.
                        logger.LogWarning("SAR {SarId} processing failed ({ErrorType})", job.Id, ex.GetType().Name);
                        if (message != null)
                        {
                            using var failure = scopes.CreateScope();
                            await failure.ServiceProvider.GetRequiredService<ISarRepository>().UpdateJobAsync(job, EvidenceCodes.SarStatuses.Failed,
                                message, job.Warning, job.Model, job.PromptVersion, true, stoppingToken);
                        }
                    }
                    continue; // look for the next job at once
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("SAR worker unavailable ({ErrorType}); check migrations and database", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
