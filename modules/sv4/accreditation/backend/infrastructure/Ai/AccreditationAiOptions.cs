namespace ObeAunQa.Modules.Accreditation.Infrastructure;

// Same AI_SERVICE_URL / AI_SERVICE_KEY as the Knowledge module: one Python host serves SV4 and SV5 routes.
public sealed class AccreditationAiOptions
{
    public string Url { get; set; } = "http://localhost:8000";
    public string SharedKey { get; set; } = "";
}
